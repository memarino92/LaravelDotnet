using System.Globalization;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleApplication
{
    private TextWriter? lastOutput;
    private StringWriter? ownedOutput;
    private int invoking;

    public ValueTask<int> CallAsync(string commandLine, IReadOnlyDictionary<string, object?>? parameters = null, TextWriter? output = null, TextReader? input = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        if (parameters is { Count: > 0 }) return CallValuesAsync(commandLine, parameters, output, input, cancellationToken);
        var tokens = ConsoleCommandLine.Tokenize(commandLine);
        var name = tokens.FirstOrDefault(token => token.Length == 0 || token[0] != '-') ?? "";
        return InvokeAsync(name, command => BindTokens(command, tokens), output, input, cancellationToken, DispatchOptions.FromTokens(tokens), rawTokens: tokens);
    }
    public ValueTask<int> CallTokensAsync(string name, IEnumerable<string> tokens, TextWriter? output = null, TextReader? input = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var values = new[] { name }.Concat(tokens).ToArray();
        return InvokeAsync(name, command => BindTokens(command, values), output, input, cancellationToken, DispatchOptions.FromTokens(values), rawTokens: values);
    }
    public ValueTask<int> CallValuesAsync(string name, IReadOnlyDictionary<string, object?> parameters, TextWriter? output = null, TextReader? input = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var values = parameters.ToDictionary();
        return InvokeAsync(name, command => BindValues(command, name, values), output, input, cancellationToken, DispatchOptions.FromValues(name, values), parameters: values);
    }
    public ValueTask<int> CallAsync(IConsoleCommand command, IReadOnlyDictionary<string, object?>? parameters = null, TextWriter? output = null, TextReader? input = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return CallValuesAsync(command.Definition.Name, parameters ?? new Dictionary<string, object?>(), output, input, cancellationToken);
    }
    public ValueTask<int> CallAsync<T>(IReadOnlyDictionary<string, object?>? parameters = null, TextWriter? output = null, TextReader? input = null, CancellationToken cancellationToken = default) where T : class, IConsoleCommand
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!typeNames.TryGetValue(typeof(T), out var name)) name = Create(typeof(T)).Definition.Name;
        return CallValuesAsync(name, parameters ?? new Dictionary<string, object?>(), output, input, cancellationToken);
    }

    /// <summary>Fetches and clears buffered output; an unbuffered caller-owned writer returns no text.</summary>
    public string Output()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (lastOutput is IConsoleOutputBuffer capture) return capture.Fetch();
        if (lastOutput is not StringWriter buffer) return "";
        var value = buffer.ToString(); var builder = buffer.GetStringBuilder(); builder.Clear(); builder.Capacity = 0; return value;
    }

    private async ValueTask<int> InvokeAsync(string name, Func<IConsoleCommand, CommandInput> bind, TextWriter? output, TextReader? input, CancellationToken cancellationToken, DispatchOptions options,
        IReadOnlyList<string>? rawTokens = null, IReadOnlyDictionary<string, object?>? parameters = null)
    {
        lock (lifetimeGate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (Interlocked.CompareExchange(ref invoking, 1, 0) != 0) throw new InvalidOperationException("This console application is already running a command.");
        }
        var previousChain = commandChain;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var command = Get(name);
            ReleaseOwnedOutput(); lastOutput = output ?? (ownedOutput = new StringWriter(CultureInfo.InvariantCulture));
            var writer = lastOutput as OutputStyle ?? new OutputStyle(lastOutput);
            if (options.Decorated is { } decorated) writer.Decorated = decorated;
            var shellVerbosity = ReadShellVerbosity();
            writer.Verbosity = options.Verbosity ?? shellVerbosity switch
            {
                -2 => ConsoleVerbosity.Silent, -1 => ConsoleVerbosity.Quiet,
                1 => ConsoleVerbosity.Verbose, 2 => ConsoleVerbosity.VeryVerbose, 3 => ConsoleVerbosity.Debug,
                _ => writer.Verbosity,
            };
            if (options.Version)
            {
                writer.WriteLine(PlainMarkdown(Version == "UNKNOWN" ? Name : Name + " " + Version));
                return 0;
            }
            var interactive = !options.NoInteraction && !(options.Verbosity is ConsoleVerbosity.Silent or ConsoleVerbosity.Quiet || options.Verbosity is null && shellVerbosity is -2 or -1);
            var tree = ResolveTree(command, name, rawTokens, parameters, interactive);
            if (tree is not null) command = tree.Command;
            if (options.Help)
            {
                var help = Get("help");
                if (help is DefaultCommand builtin) builtin.SetHelpTarget(command);
                command = help;
            }
            var values = CommandInputBinder.NormalizeCommand(tree is null ? bind(command) : BindTokens(command, tree.Tokens), command.Definition.Name);
            values.IsInteractive = interactive;
            commandChain = new CommandChain((tree?.Ancestors ?? []).Append(new CommandChainLevel(tree?.Command ?? command, values)));
            return await ExecuteAsync(command, values, writer, input ?? TextReader.Null, cancellationToken).ConfigureAwait(false);
        }
        finally { commandChain = previousChain; Volatile.Write(ref invoking, 0); }
    }
    private void ReleaseOwnedOutput()
    {
        if (ownedOutput is null) return;
        var builder = ownedOutput.GetStringBuilder(); builder.Clear(); builder.Capacity = 0; ownedOutput.Dispose(); ownedOutput = null;
    }

    internal ValueTask<int> RunResolvedAsync(Command command, IEnumerable<string> tokens, TextWriter output, TextReader input, CancellationToken cancellationToken, CommandInput? caller) =>
        ExecuteAsync(command, Inherit(BindTokens(command, new[] { command.Definition.Name }.Concat(tokens)), caller), output, input, cancellationToken);
    internal ValueTask<int> RunResolvedValuesAsync(Command command, IReadOnlyDictionary<string, object?> values, TextWriter output, TextReader input, CancellationToken cancellationToken, CommandInput? caller) =>
        ExecuteAsync(command, Inherit(BindValues(command, command.Definition.Name, values), caller), output, input, cancellationToken);
    internal ValueTask<int> CallNestedAsync(string name, IReadOnlyDictionary<string, object?> values, TextWriter output, TextReader input, CancellationToken cancellationToken, CommandInput caller)
    {
        var command = Get(name);
        return ExecuteAsync(command, Inherit(BindValues(command, name, values), caller), output, input, cancellationToken);
    }

    private ValueTask<int> ExecuteAsync(IConsoleCommand command, CommandInput values, TextWriter output, TextReader input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Attach(command);
        values = CommandInputBinder.NormalizeCommand(values, command.Definition.Name);
        if (command is not Command) CommandInputBinder.Validate(values, command.Definition);
        return command.ExecuteAsync(values, new CommandRunner(services, this, values), output, input, cancellationToken);
    }
    private CommandInput BindTokens(IConsoleCommand command, IEnumerable<string> tokens) => CommandInputBinder.Bind(CombinedDefinition(command), tokens, false,
        ignoreErrors: command is DefaultCommand { IsHelp: true }, ignoreExtraArguments: command is DefaultCommand { IsHelp: true }, stopOnError: command is DefaultCommand { IsHelp: true });
    private CommandInput BindValues(IConsoleCommand command, string name, IReadOnlyDictionary<string, object?> parameters)
    {
        return CommandInputBinder.BindValues(CombinedDefinition(command), PrepareValues(name, parameters), false, ignoreErrors: command is DefaultCommand { IsHelp: true }, ignoreExtraArguments: command is DefaultCommand { IsHelp: true });
    }
    private static Dictionary<string, object?> PrepareValues(string name, IReadOnlyDictionary<string, object?> parameters)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal) { ["0"] = name }; var next = 1;
        foreach (var (key, value) in parameters) values[Arr.TryNumericKey(key, out _) ? (next++).ToString(CultureInfo.InvariantCulture) : key] = value;
        return values;
    }
    private CommandSignatureDefinition CombinedDefinition(IConsoleCommand command) =>
        new(command.Definition.Name, Definition.Arguments.Concat(command.Definition.Arguments), command.Definition.Options.Concat(Definition.Options));

    private static CommandInput Inherit(CommandInput input, CommandInput? caller)
    {
        if (caller is null) return input;
        var definition = input.BoundDefinition!;
        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var argument in definition.Arguments)
            if (input.SuppliedArguments!.Contains(argument.Name) && input.TryArgument(argument.Name, out var value)) parameters[argument.Name] = value;
        foreach (var option in definition.Options)
            if (input.SuppliedOptions!.Contains(option.Name) && input.TryOption(option.Name, out var value)) parameters["--" + option.Name] = value;
        var context = caller.Options();
        foreach (var name in new[] { "ansi", "no-ansi", "no-interaction", "quiet", "verbose" })
            if (!input.SuppliedOptions!.Contains(name) && context.TryGetValue(name, out var value) && Arr.Truthy(value)) parameters["--" + name] = value;
        var inherited = CommandInputBinder.BindValues(definition, parameters, false);
        inherited.IsInteractive = !(inherited.TryOption("no-interaction", out var noInteraction) && Arr.Truthy(noInteraction));
        return inherited;
    }
}
