using System.Globalization;
using LaravelDotnet.Support;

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
    public object Delay { get; set; } = 0;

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
                case "backoff": options.Backoff = value ?? 0; break;
                case "delay": options.Delay = value ?? 0; break;
                case "memory": options.Memory = value ?? 128; break;
                case "timeout": options.Timeout = Convert.ToInt32(value, CultureInfo.InvariantCulture); break;
                case "sleep": options.Sleep = Convert.ToDouble(value, CultureInfo.InvariantCulture); break;
                case "tries": options.MaxTries = Convert.ToInt32(value, CultureInfo.InvariantCulture); break;
                case "force": options.Force = Arr.Truthy(value); break;
                case "stop-when-empty": options.StopWhenEmpty = Arr.Truthy(value); break;
                case "max-jobs": options.MaxJobs = Convert.ToInt32(value, CultureInfo.InvariantCulture); break;
                case "max-time": options.MaxTime = Convert.ToDouble(value, CultureInfo.InvariantCulture); break;
                case "rest": options.Rest = Convert.ToDouble(value, CultureInfo.InvariantCulture); break;
                case "stop-when-empty-for": options.StopWhenEmptyFor = Convert.ToDouble(value, CultureInfo.InvariantCulture); break;
                default: throw new ArgumentException($"Unknown queue:work option [{raw}].", nameof(input));
            }
        }
        return options;
    }
}
