using LaravelDotnet.Support;
using LaravelDotnet.ConsoleSupport;

namespace LaravelDotnet.Queue;

public sealed class QueueWorkCommandOptions : WorkerOptions
{
    public string? Connection { get; set; }
    public string? Queue { get; set; }
    public string? Name { get; set; } = "default";
    public bool Once { get; set; }
    public bool Json { get; set; }
    public bool Quiet { get; set; }
    public bool Verbose { get; set; }
    public bool ListenForSignals { get; set; }
    public int TerminalWidth { get; set; } = 80;
    public object? Delay { get; set; } = 0;

    public static QueueWorkCommandOptions FromInput(CommandInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return FromOptions(input.All());
    }

    public static QueueWorkCommandOptions FromOptions(IReadOnlyDictionary<string, object?> input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var options = new QueueWorkCommandOptions();
        foreach (var (raw, value) in input)
        {
            var key = raw.StartsWith("--", StringComparison.Ordinal) ? raw[2..] : raw;
            switch (key)
            {
                case "connection": options.Connection = QueueOption.Optional(value); break;
                case "queue": options.Queue = QueueOption.Optional(value); break;
                case "name": options.Name = QueueOption.Optional(value); break;
                case "once": options.Once = Arr.Truthy(value); break;
                case "daemon": break; // Daemon mode is the default, including this deprecated flag.
                case "json": options.Json = Arr.Truthy(value); break;
                case "quiet" or "silent": options.Quiet = Arr.Truthy(value); break;
                case "verbose": options.Verbose = Arr.Truthy(value); break;
                case "backoff": options.Backoff = value; break;
                case "delay": options.Delay = value; break;
                case "memory": options.Memory = value; break;
                case "timeout": options.Timeout = Integer(value); break;
                case "sleep": options.Sleep = Number(value); break;
                case "tries": options.MaxTries = Integer(value); break;
                case "force": options.Force = Arr.Truthy(value); break;
                case "stop-when-empty": options.StopWhenEmpty = Arr.Truthy(value); break;
                case "max-jobs": options.MaxJobs = Integer(value); break;
                case "max-time": options.MaxTime = Number(value); break;
                case "rest": options.Rest = Number(value); break;
                case "stop-when-empty-for": options.StopWhenEmptyFor = Number(value); break;
                default: throw new ArgumentException($"Unknown queue:work option [{raw}].", nameof(input));
            }
        }
        return options;
    }
    private static int Integer(object? value) => checked((int)(DataNumber.Integer(value, 0, false) ?? 0));
    private static double Number(object? value) => DataNumber.Float(value, 0, false) ?? 0;
}
