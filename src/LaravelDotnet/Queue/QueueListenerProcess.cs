using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text;

namespace LaravelDotnet.Queue;

/// <summary>A reusable command definition that owns a fresh child process on every run.</summary>
public sealed class QueueListenerProcess : IQueueListenerProcess
{
    public string FileName { get; }
    public IReadOnlyList<string> Arguments { get; }
    public string WorkingDirectory { get; }
    public TimeSpan? Timeout { get; }
    public Encoding OutputEncoding { get; }
    internal string TimeoutMessage { get; init; } = "The queue listener worker exceeded its process timeout.";
    public QueueListenerProcess(string fileName, IEnumerable<string> arguments, string workingDirectory, TimeSpan? timeout = null, Encoding? outputEncoding = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName); ArgumentNullException.ThrowIfNull(arguments); ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);
        if (timeout < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout));
        FileName = fileName; Arguments = Array.AsReadOnly(arguments.ToArray()); WorkingDirectory = Path.GetFullPath(workingDirectory);
        Timeout = timeout == TimeSpan.Zero ? null : timeout;
        OutputEncoding = outputEncoding ?? Encoding.UTF8;
    }
    public async Task<int> RunAsync(Action<QueueListenerOutput>? output = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(FileName) { WorkingDirectory = WorkingDirectory, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = OutputEncoding, StandardErrorEncoding = OutputEncoding };
        foreach (var argument in Arguments) start.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = start };
        using var deadline = new CancellationTokenSource(); if (Timeout is { } timeout) deadline.CancelAfter(timeout);
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        var outputGate = new Lock(); Exception? outputFailure = null;
        async Task PumpAsync(StreamReader reader, QueueListenerOutputStream type)
        {
            try
            {
                var buffer = new char[4096]; int count;
                while ((count = await reader.ReadAsync(buffer, operation.Token).ConfigureAwait(false)) != 0)
                    if (output is not null) { lock (outputGate) output(new(type, new string(buffer, 0, count))); }
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { throw; }
            catch (Exception error) { Interlocked.CompareExchange(ref outputFailure, error, null); operation.Cancel(); throw; }
        }
        process.Start(); var stdout = PumpAsync(process.StandardOutput, QueueListenerOutputStream.StandardOutput); var stderr = PumpAsync(process.StandardError, QueueListenerOutputStream.StandardError);
        try
        {
            await process.WaitForExitAsync(operation.Token).ConfigureAwait(false);
            await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
            return process.ExitCode;
        }
        catch (OperationCanceledException) when (outputFailure is not null)
        { ExceptionDispatchInfo.Capture(outputFailure).Throw(); throw; }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && deadline.IsCancellationRequested)
        { throw new TimeoutException(TimeoutMessage); }
        finally
        {
            operation.Cancel();
            try
            {
                if (!process.HasExited) { try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) when (process.HasExited) { } }
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            }
            finally { try { await Task.WhenAll(stdout, stderr).ConfigureAwait(false); } catch (Exception) when (operation.IsCancellationRequested) { } }
        }
    }
}
