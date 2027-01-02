using System.Reflection;
using LaravelDotnet.ConsoleSupport.Attributes;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>A command with Laravel metadata and input helpers, using constructor injection for dependencies.</summary>
public partial class Command : IConsoleCommand
{
    private readonly Lazy<Metadata> metadata;
    private readonly string? suppliedSignature;
    private CommandInput input = new();
    private OutputStyle output = new(TextWriter.Null);
    private TextReader reader = TextReader.Null;
    private CommandRunner? runner;
    private CancellationToken invocationToken;
    private int running;
    private bool? hidden;

    public Command(string? signature = null)
    {
        suppliedSignature = signature;
        metadata = new Lazy<Metadata>(BuildMetadata);
    }

    protected virtual string? Signature => null;
    protected virtual string? CommandName => null;
    protected virtual string CommandDescription => "";
    protected virtual string CommandHelp => "";
    protected virtual bool CommandHidden => false;
    protected virtual IEnumerable<string> CommandAliases => [];
    protected virtual IEnumerable<CommandArgumentDefinition> GetArguments() => [];
    protected virtual IEnumerable<CommandOptionDefinition> GetOptions() => [];

    public string? Name => Definition.Name.Length == 0 ? null : Definition.Name;
    public CommandSignatureDefinition Definition => metadata.Value.Definition;
    public IReadOnlyList<string> Aliases => metadata.Value.Aliases;
    public string Description => metadata.Value.Description;
    public string Help => metadata.Value.Help;
    public IReadOnlyList<string> Usages => metadata.Value.Usages;
    public bool IsHidden => hidden ?? metadata.Value.Hidden;
    public IServiceProvider? Services { get; private set; }
    public ConsoleApplication? Application { get; private set; }
    internal void Attach(ConsoleApplication application, IServiceProvider services) { Application = application; Services = services; }
    public Command SetHidden(bool value = true) { hidden = value; return this; }

    protected TextWriter Output => output;
    protected TextReader Reader => reader;
    public CommandInput Input() => input;
    public object? Input(string key, object? fallback = null) => input.Input(key, fallback);
    public Dictionary<string, object?> Arguments() => input.Arguments();
    public Dictionary<string, object?> Options() => input.Options();
    public bool HasArgument(string key) => input.TryArgument(key, out _);
    public bool HasOption(string key) => input.TryOption(key, out _);
    public object? Argument(string key) => input.TryArgument(key, out var value) ? value : throw new ArgumentException($"The \"{key}\" argument does not exist.");
    public object? Option(string key) => input.TryOption(key, out var value) ? value : throw new ArgumentException($"The \"{key}\" option does not exist.");
    public void SetInput(CommandInput value) { ArgumentNullException.ThrowIfNull(value); input = value; }
    public void SetOutput(TextWriter value) { ArgumentNullException.ThrowIfNull(value); output = value as OutputStyle ?? new OutputStyle(value); viewComponents = null; }
    public OutputStyle GetOutput() => output;
    public void SetReader(TextReader value) { ArgumentNullException.ThrowIfNull(value); reader = value; viewComponents = null; }
    public void Line(string message) => Line(message, ParseVerbosity());
    public void Line(string message, ConsoleVerbosity minimum) => output.WriteLine(message, minimum);
    public void Info(string message) => Info(message, ParseVerbosity());
    public void Info(string message, ConsoleVerbosity minimum) => Line("<info>" + message + "</info>", minimum);
    public virtual void Complete(CompletionInput input, CompletionSuggestions suggestions) => CommandCompletion.Complete(input.Input.BoundDefinition ?? Definition, input, suggestions);

    protected virtual ValueTask<int> HandleAsync(CancellationToken cancellationToken) => throw new InvalidOperationException("The command does not define a handler.");
    protected virtual ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    public ValueTask<int> CallAsync<T>(IEnumerable<string>? tokens = null, CancellationToken cancellationToken = default) where T : Command =>
        ActiveRunner().ForCaller(input).RunAsync<T>(tokens ?? [], output, reader, cancellationToken.CanBeCanceled ? cancellationToken : invocationToken);
    public ValueTask<int> CallSilentAsync<T>(IEnumerable<string>? tokens = null, CancellationToken cancellationToken = default) where T : Command =>
        ActiveRunner().ForCaller(input).RunAsync<T>(tokens ?? [], TextWriter.Null, reader, cancellationToken.CanBeCanceled ? cancellationToken : invocationToken);
    public ValueTask<int> CallValuesAsync<T>(IReadOnlyDictionary<string, object?> values, bool silent = false, CancellationToken cancellationToken = default) where T : Command =>
        ActiveRunner().ForCaller(input).RunValuesAsync<T>(values, silent ? TextWriter.Null : output, reader, cancellationToken.CanBeCanceled ? cancellationToken : invocationToken);
    private CommandRunner ActiveRunner() => runner ?? throw new InvalidOperationException("Calling another command requires an active command runner.");

    public ValueTask<int> CallAsync(string name, IReadOnlyDictionary<string, object?>? values = null, bool silent = false, CancellationToken cancellationToken = default)
    {
        ActiveRunner();
        var application = Application ?? throw new InvalidOperationException("Named command calls require a console application.");
        return application.CallNestedAsync(name, values ?? new Dictionary<string, object?>(), silent ? TextWriter.Null : output, reader, cancellationToken.CanBeCanceled ? cancellationToken : invocationToken, input);
    }

    internal async ValueTask<int> ExecuteAsync(CommandInput values, CommandRunner commandRunner, TextWriter writer, TextReader inputReader, CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref running, 1, 0) != 0) throw new InvalidOperationException("This command is already running.");
        try
        {
            SetInput(values); SetOutput(writer); SetReader(inputReader); runner = commandRunner; invocationToken = cancellationToken;
            Application = commandRunner.Application; Services = commandRunner.Services;
            cancellationToken.ThrowIfCancellationRequested();
            await InitializeAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            await CompleteMissingArgumentsAsync(cancellationToken).ConfigureAwait(false);
            CommandInputBinder.Validate(input, Definition);
            return await ExecuteIsolatedAsync(cancellationToken).ConfigureAwait(false);
        }
        finally { runner = null; invocationToken = default; Volatile.Write(ref running, 0); }
    }

    ValueTask<int> IConsoleCommand.ExecuteAsync(CommandInput values, CommandRunner commandRunner, TextWriter writer, TextReader inputReader, CancellationToken cancellationToken) =>
        ExecuteAsync(values, commandRunner, writer, inputReader, cancellationToken);

    private Metadata BuildMetadata()
    {
        var type = GetType();
        var signature = type.GetCustomAttribute<SignatureAttribute>(false);
        var expression = signature?.Signature ?? suppliedSignature ?? Signature;
        var definition = expression is null ? new CommandSignatureDefinition(CommandName ?? "", GetArguments(), GetOptions()) : CommandSignatureParser.Parse(expression);
        if(this is IIsolatable)
        {
            definition=new CommandSignatureDefinition(definition.Name,definition.Arguments,definition.Options.Append(new CommandOptionDefinition("isolated",acceptsValue:true,description:"Do not run the command if another instance of the command is already running",value:Isolated)));
            CommandInputBinder.Bind(definition,[],false);
            definition=new CommandSignatureDefinition(definition.Name,definition.Arguments,definition.Options.GroupBy(option=>option.Name,StringComparer.Ordinal).Select(group=>group.Last()));
        }
        var aliases = type.GetCustomAttribute<AliasesAttribute>(false)?.Aliases ?? signature?.Aliases ?? CommandAliases;
        return new Metadata(definition, Array.AsReadOnly(aliases.ToArray()),
            type.GetCustomAttribute<DescriptionAttribute>(false)?.Description ?? CommandDescription,
            type.GetCustomAttribute<HelpAttribute>(false)?.Help ?? CommandHelp,
            type.IsDefined(typeof(HiddenAttribute), false) || CommandHidden,
            Array.AsReadOnly(type.GetCustomAttributes<UsageAttribute>(false).Select(attribute => attribute.Usage).ToArray()));
    }

    private sealed record Metadata(CommandSignatureDefinition Definition, IReadOnlyList<string> Aliases, string Description, string Help, bool Hidden, IReadOnlyList<string> Usages);
}
