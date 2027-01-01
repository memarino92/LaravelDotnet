using LaravelDotnet.Support;

namespace LaravelDotnet.Queue;

public sealed class QueueListenerOptions : WorkerOptions
{
    public string Name { get; set; } = "default";
    public string? Environment { get; set; }
}

public enum QueueListenerOutputStream { StandardOutput, StandardError }
public sealed record QueueListenerOutput(QueueListenerOutputStream Stream, string Data);
public interface IQueueListenerProcess
{
    Task<int> RunAsync(Action<QueueListenerOutput>? output = null, CancellationToken cancellationToken = default);
}

/// <summary>Runs an application-provided one-job worker entry point in a fresh process for each iteration.</summary>
public class QueueListener
{
    private readonly string commandPath;
    private readonly string executable;
    private readonly string[] hostArguments;
    private readonly Func<double> memoryUsage;
    private readonly TimeProvider time;
    private int stopped;
    public bool IsStopped => Volatile.Read(ref stopped) != 0;
    public Action<QueueListenerOutput>? OutputHandler { get; set; }
    public QueueListener(string commandPath, string executable, IEnumerable<string>? hostArguments = null,
        Func<double>? memoryUsageMiB = null, TimeProvider? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(commandPath); ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        this.commandPath = Path.GetFullPath(commandPath); this.executable = executable; this.hostArguments = hostArguments?.ToArray() ?? [];
        memoryUsage = memoryUsageMiB ?? (() => Math.Max(GC.GetTotalMemory(false), GC.GetGCMemoryInfo().TotalCommittedBytes) / 1024d / 1024d);
        time = clock ?? TimeProvider.System;
    }
    public virtual QueueListenerProcess MakeProcess(string? connection, string queue, QueueListenerOptions? options = null)
    {
        options ??= new(); var arguments = new List<string>(hostArguments) { "queue:work" };
        if (connection is not null) arguments.Add(connection);
        arguments.AddRange(["--once", "--name=" + options.Name, "--queue=" + queue, "--backoff=" + Text(options.Backoff),
            "--memory=" + Text(options.Memory), "--sleep=" + Text(options.Sleep), "--tries=" + Text(options.MaxTries)]);
        if (options.Force) arguments.Add("--force");
        if (options.Environment is not null) arguments.Add("--env=" + options.Environment);
        return new(executable, arguments, commandPath, TimeSpan.FromSeconds(options.Timeout));
    }
    private static string Text(object? value) => DataString.Read(value, false) ?? "";
    public virtual bool MemoryExceeded(object? memoryLimit) => memoryUsage() >= Convert.ToDouble(memoryLimit, System.Globalization.CultureInfo.InvariantCulture);
    public virtual void Stop() => Interlocked.Exchange(ref stopped, 1);
    public virtual async Task RunProcessAsync(IQueueListenerProcess process, object? memoryLimit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(process);
        await process.RunAsync(value => OutputHandler?.Invoke(value), cancellationToken).ConfigureAwait(false);
        if (MemoryExceeded(memoryLimit)) Stop();
    }
    public async Task ListenAsync(string? connection, string queue, QueueListenerOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new(); var process = MakeProcess(connection, queue, options);
        while (!IsStopped)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await RunProcessAsync(process, options.Memory, cancellationToken).ConfigureAwait(false);
            if (IsStopped) break;
            if (Arr.Truthy(options.Rest)) await Task.Delay(TimeSpan.FromSeconds(options.Rest), time, cancellationToken).ConfigureAwait(false);
        }
    }
}
