using LaravelDotnet.Support;

namespace LaravelDotnet.Queue;

public interface IClearableQueue { long Clear(string? queue = null); }

public sealed class QueueClearOptions
{
    public string? Connection { get; set; }
    public string? Queues { get; set; }
    public bool Prohibited { get; set; }
    public bool IsProduction { get; set; }
    public bool Force { get; set; }
}

/// <summary>Clears selected queues in order after applying command-level guards.</summary>
public sealed class QueueClearer(QueueManager manager)
{
    public int Clear(QueueClearOptions options, TextWriter? output = null, Func<bool>? confirm = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options); cancellationToken.ThrowIfCancellationRequested(); output ??= TextWriter.Null;
        if (options.Prohibited) { output.WriteLine("This command is prohibited from running in this environment."); return 1; }
        if (options.IsProduction && !options.Force)
        {
            output.WriteLine("Application In Production");
            if (!(confirm?.Invoke() ?? false)) { output.WriteLine("Command cancelled."); return 1; }
        }
        cancellationToken.ThrowIfCancellationRequested();
        var connection = Arr.Truthy(options.Connection) ? options.Connection! : manager.GetDefaultDriver();
        var names = Arr.Truthy(options.Queues) ? options.Queues! : manager.DefaultQueue(connection);
        var queue = manager.Connection(connection);
        if (queue is not IClearableQueue clearable)
        {
            output.WriteLine($"Clearing queues is not supported on [{queue.GetType().Name}]."); return 1;
        }
        var selected = new List<string>();
        foreach (var value in names.Split(','))
        {
            var name = value.Trim(' ', '\t', '\n', '\r', '\0', '\v');
            if (Arr.Truthy(name) && !selected.Any(previous => Arr.ValuesEqual(previous, name, strict: false))) selected.Add(name);
        }
        long count = 0;
        foreach (var name in selected)
        {
            cancellationToken.ThrowIfCancellationRequested(); count += clearable.Clear(name);
        }
        output.WriteLine($"Cleared {count} {(count == 1 ? "job" : "jobs")} from the [{string.Join(", ", selected)}] {(selected.Count == 1 ? "queue" : "queues")}.");
        return 0;
    }
}
