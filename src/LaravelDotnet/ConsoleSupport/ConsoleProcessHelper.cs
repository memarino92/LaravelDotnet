using System.Text;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Executes a process capability with native verbosity, diagnostics and callback semantics.</summary>
public sealed class ConsoleProcessHelper
{
    public const string Name = "process";
    private readonly ConsoleDebugFormatter formatter = new();
    private readonly Lock gate = new();
    public async Task<ConsoleProcessResult> RunAsync(TextWriter output, IConsoleProcess command, string? error = null,
        Action<ConsoleProcessOutput>? callback = null, ConsoleVerbosity verbosity = ConsoleVerbosity.VeryVerbose, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output); ArgumentNullException.ThrowIfNull(command); cancellationToken.ThrowIfCancellationRequested();
        var target = output is ConsoleOutput channel ? channel.ErrorOutput : output as OutputStyle ?? new OutputStyle(output);
        var id = Guid.NewGuid().ToString("N"); var stdout = new StringBuilder(); var stderr = new StringBuilder(); bool debug;
        try
        {
            lock (gate)
            {
                if (verbosity <= target.Verbosity) target.Write(formatter.Start(id, Escape(command.CommandLine)));
                debug = target.IsDebug;
            }
            var exit = await command.RunAsync(chunk =>
            {
                lock (gate)
                {
                    (chunk.Stream == ConsoleProcessOutputStream.StandardError ? stderr : stdout).Append(chunk.Data);
                    if (debug) target.Write(formatter.Progress(id, Escape(chunk.Data), chunk.Stream == ConsoleProcessOutputStream.StandardError));
                    callback?.Invoke(chunk);
                }
            }, cancellationToken).ConfigureAwait(false);
            var result = new ConsoleProcessResult(command, exit, stdout.ToString(), stderr.ToString());
            lock (gate)
            {
                if (verbosity <= target.Verbosity) target.Write(formatter.Stop(id, result.IsSuccessful ? "Command ran successfully" : exit.ToString(System.Globalization.CultureInfo.InvariantCulture) + " Command did not run successfully", result.IsSuccessful));
                if (!result.IsSuccessful && error is not null) target.WriteLine($"<error>{Escape(error)}</error>");
            }
            return result;
        }
        finally { lock (gate) formatter.Forget(id); }
    }
    public async Task<ConsoleProcessResult> MustRunAsync(TextWriter output, IConsoleProcess command, string? error = null,
        Action<ConsoleProcessOutput>? callback = null, ConsoleVerbosity verbosity = ConsoleVerbosity.VeryVerbose, CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(output, command, error, callback, verbosity, cancellationToken).ConfigureAwait(false);
        return result.IsSuccessful ? result : throw new ConsoleProcessFailedException(result);
    }
    private static string Escape(string value) => ConsoleFormatter.EscapeTrailingBackslash(value.Replace("<", "\\<", StringComparison.Ordinal));
}
