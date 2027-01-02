using System.Reflection;
using LaravelDotnet.ConsoleSupport.Attributes;
using LaravelDotnet.Events;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.ConsoleSupport;

public sealed record ConsoleApplicationStarting(ConsoleApplication Application);
public class CommandNotFoundException : ArgumentException
{
    public CommandNotFoundException(string name) : this($"The command \"{name}\" does not exist.", []) { }
    internal CommandNotFoundException(string message, IReadOnlyList<string> alternatives) : base(message) { Alternatives = Array.AsReadOnly(alternatives.ToArray()); }
    public IReadOnlyList<string> Alternatives { get; }
}
public sealed class NamespaceNotFoundException(string message, IReadOnlyList<string>? alternatives = null) : CommandNotFoundException(message, alternatives ?? []);

/// <summary>A scoped registry and execution host for console commands.</summary>
public sealed partial class ConsoleApplication : IAsyncDisposable, IDisposable
{
    private readonly IServiceProvider services;
    private readonly Dictionary<string, Registration> registrations = new(StringComparer.Ordinal);
    private readonly List<object> owned = [];
    private readonly Dictionary<Type, string> typeNames = [];
    private readonly Lock lifetimeGate = new();
    private bool disposed;

    public ConsoleApplication(IServiceProvider services, EventDispatcher? events = null, string version = "1.0.0")
    {
        ArgumentNullException.ThrowIfNull(services);
        this.services = services; Version = version;
        foreach (var name in new[] { "help", "list", "_complete", "completion" }) Register(name, [], new Registration(() => new DefaultCommand(this, name)));
        try { events?.DispatchEvent(new ConsoleApplicationStarting(this)); }
        catch (Exception startupFailure)
        {
            try { Dispose(); }
            catch (Exception cleanupFailure) { throw new AggregateException("Console application startup and cleanup failed.", startupFailure, cleanupFailure); }
            throw;
        }
    }

    public string Name => "Laravel Framework";
    public string Version { get; }
    public CommandSignatureDefinition Definition { get; } = new("", [new("command", required: true, description: "The command to execute")],
    [
        new("help", "h", description: "Display help for the given command. When no command is given display help for the <info>list</info> command"),
        new("silent", description: "Do not output any message"),
        new("quiet", "q", description: "Only errors are displayed. All other output is suppressed"),
        new("verbose", "v|vv|vvv", description: "Increase the verbosity of messages: 1 for normal output, 2 for more verbose output and 3 for debug"),
        new("version", "V", description: "Display this application version"),
        new("ansi", description: "Force (or disable --no-ansi) ANSI output", negatable: true),
        new("no-interaction", "n", description: "Do not ask any interactive question"),
        new("env", acceptsValue: true, description: "The environment the command should run under")
    ]);

    public IConsoleCommand Add(IConsoleCommand command)
    {
        ObjectDisposedException.ThrowIf(disposed, this); ArgumentNullException.ThrowIfNull(command);
        Register(command.Definition.Name, command.Aliases, new Registration(() => command));
        typeNames[command.GetType()] = command.Definition.Name;
        Attach(command); return command;
    }

    public IConsoleCommand? Resolve<T>() where T : class, IConsoleCommand => Resolve(typeof(T));
    public IConsoleCommand? Resolve(Type type)
    {
        ObjectDisposedException.ThrowIf(disposed, this); ArgumentNullException.ThrowIfNull(type);
        if (!typeof(IConsoleCommand).IsAssignableFrom(type) || type.IsAbstract || type.ContainsGenericParameters)
            throw new ArgumentException("The type must be a concrete console command.", nameof(type));
        var attribute = typeof(Command).IsAssignableFrom(type) ? type.GetCustomAttribute<SignatureAttribute>(false) : null;
        if (attribute is not null)
        {
            var name = CommandSignatureParser.Parse(attribute.Signature).Name;
            var aliases = type.GetCustomAttribute<AliasesAttribute>(false)?.Aliases ?? attribute.Aliases ?? [];
            Register(name, aliases, new Registration(() => Create(type))); typeNames[type] = name; return null;
        }
        return Add(Create(type));
    }
    public IConsoleCommand Resolve(string serviceKey) => Add(services.GetRequiredKeyedService<IConsoleCommand>(serviceKey));
    public IConsoleCommand Resolve(IConsoleCommand command) => Add(command);

    public bool Has(string name)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (string.IsNullOrEmpty(name) || !registrations.ContainsKey(name)) return false;
        Get(name); return true;
    }
    public IConsoleCommand Get(string name)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!registrations.TryGetValue(name, out var registration)) throw new CommandNotFoundException(name);
        var command = registration.Get();
        Attach(command); return command;
    }
    public Dictionary<string, IConsoleCommand> All() { ObjectDisposedException.ThrowIf(disposed, this); return registrations.Keys.ToArray().ToDictionary(name => name, Get, StringComparer.Ordinal); }

    public ConsoleApplication Discover(IEnumerable<Type> types)
    {
        ObjectDisposedException.ThrowIf(disposed, this); ArgumentNullException.ThrowIfNull(types);
        foreach (var type in types.Where(type => typeof(Command).IsAssignableFrom(type) && type != typeof(Command) && !type.IsAbstract && !type.ContainsGenericParameters)) Resolve(type);
        return this;
    }
    public ConsoleApplication Discover(Assembly assembly, string? namespacePrefix = null) => Discover(assembly.GetTypes().Where(type => namespacePrefix is null || type.Namespace == namespacePrefix || (type.Namespace?.StartsWith(namespacePrefix + ".", StringComparison.Ordinal) ?? false)));

    private void Register(string name, IEnumerable<string> aliases, Registration registration)
    {
        if (string.IsNullOrEmpty(name)) throw new ArgumentException("A console command must have a name.");
        registrations[name] = registration;
        foreach (var alias in aliases) registrations[alias] = registration;
    }
    private IConsoleCommand Create(Type type)
    {
        var registered = services.GetService(type);
        var command = (IConsoleCommand)(registered ?? ActivatorUtilities.CreateInstance(services, type));
        if (registered is null) owned.Add(command);
        return command;
    }
    private void Attach(IConsoleCommand command) { if (command is Command framework) framework.Attach(this, services); }
    public void Dispose()
    {
        List<Exception> failures = [];
        foreach (var value in TakeOwned())
        {
            try
            {
                if (value is IDisposable disposable) disposable.Dispose();
                else if (value is IAsyncDisposable asynchronous) Task.Run(async () => await asynchronous.DisposeAsync().ConfigureAwait(false)).GetAwaiter().GetResult();
            }
            catch (Exception failure) { failures.Add(failure); }
        }
        ThrowDisposalFailures(failures);
    }
    public async ValueTask DisposeAsync()
    {
        List<Exception> failures = [];
        foreach (var value in TakeOwned())
        {
            try
            {
                if (value is IAsyncDisposable asynchronous) await asynchronous.DisposeAsync().ConfigureAwait(false);
                else if (value is IDisposable disposable) disposable.Dispose();
            }
            catch (Exception failure) { failures.Add(failure); }
        }
        ThrowDisposalFailures(failures);
    }
    private object[] TakeOwned()
    {
        lock (lifetimeGate)
        {
            if (disposed) return [];
            if (Volatile.Read(ref invoking) != 0) throw new InvalidOperationException("Cannot dispose a console application while a command is running. Cancel and await the invocation first.");
            disposed = true;
            var values = owned.AsEnumerable().Reverse().ToArray(); owned.Clear(); registrations.Clear(); typeNames.Clear();
            ReleaseOwnedOutput(); lastOutput = null; commandChain = null;
            return values;
        }
    }
    private static void ThrowDisposalFailures(List<Exception> failures)
    {
        if (failures.Count == 1) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failures[0]).Throw();
        if (failures.Count > 1) throw new AggregateException("Console command disposal failed.", failures);
    }
    private sealed class Registration(Func<IConsoleCommand> factory)
    {
        private readonly Lock gate = new();
        private IConsoleCommand? value;
        public IConsoleCommand? Existing { get { lock (gate) return value; } }
        public IConsoleCommand Get() { lock (gate) return value ??= factory(); }
    }
}
