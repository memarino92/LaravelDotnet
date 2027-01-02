namespace LaravelDotnet.ConsoleSupport;

public sealed record CommandChainLevel(IConsoleCommand Command, CommandInput Input);

/// <summary>The registered ancestors and running leaf, with input bound at each level.</summary>
public sealed class CommandChain
{
    public CommandChain(IEnumerable<CommandChainLevel> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        var snapshot = levels.ToArray();
        foreach (var level in snapshot) { ArgumentNullException.ThrowIfNull(level); ArgumentNullException.ThrowIfNull(level.Command); ArgumentNullException.ThrowIfNull(level.Input); }
        Levels = Array.AsReadOnly(snapshot);
        Commands = Array.AsReadOnly(snapshot.Select(level => level.Command).ToArray());
        Inputs = Array.AsReadOnly(snapshot.Select(level => level.Input).ToArray());
    }
    public IReadOnlyList<CommandChainLevel> Levels { get; }
    public IReadOnlyList<IConsoleCommand> Commands { get; }
    public IReadOnlyList<CommandInput> Inputs { get; }
    public IConsoleCommand? GetCommand(string name) => Find(name)?.Command;
    public CommandInput? GetInput(string name) => Find(name)?.Input;
    public IConsoleCommand? GetCommand(Type type) => Find(type)?.Command;
    public CommandInput? GetInput(Type type) => Find(type)?.Input;
    public T? GetCommand<T>() where T : class, IConsoleCommand => GetCommand(typeof(T)) as T;
    public CommandInput? GetInput<T>() where T : class, IConsoleCommand => GetInput(typeof(T));
    private CommandChainLevel? Find(string name) { ArgumentNullException.ThrowIfNull(name); return Levels.LastOrDefault(level => level.Command.Definition.Name == name); }
    private CommandChainLevel? Find(Type type) { ArgumentNullException.ThrowIfNull(type); return Levels.LastOrDefault(level => type.IsInstanceOfType(level.Command)); }
}
