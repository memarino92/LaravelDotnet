using System.Text;
using LaravelDotnet.Queue;

namespace LaravelDotnet.ConsoleSupport;

public enum ConsoleProcessOutputStream { StandardOutput, StandardError }
public sealed record ConsoleProcessOutput(ConsoleProcessOutputStream Stream, string Data);

/// <summary>A process capability whose output callbacks complete before its run returns.</summary>
public interface IConsoleProcess
{
    string CommandLine { get; }
    Task<int> RunAsync(Action<ConsoleProcessOutput>? output = null, CancellationToken cancellationToken = default);
}

/// <summary>A reusable argv command using the framework's owned child-process runner.</summary>
public sealed class ConsoleProcess : IConsoleProcess
{
    private readonly QueueListenerProcess process;
    public ConsoleProcess(string fileName, IEnumerable<string> arguments, string? workingDirectory = null, TimeSpan? timeout = null, Encoding? outputEncoding = null)
    {
        process = new QueueListenerProcess(fileName, arguments, workingDirectory ?? Environment.CurrentDirectory, timeout, outputEncoding)
        { TimeoutMessage = "The console process exceeded its process timeout." };
        CommandLine = string.Join(" ", process.Arguments.Prepend(process.FileName).Select(Quote));
    }
    public string CommandLine { get; }
    public string FileName => process.FileName;
    public IReadOnlyList<string> Arguments => process.Arguments;
    public string WorkingDirectory => process.WorkingDirectory;
    public TimeSpan? Timeout => process.Timeout;
    public async Task<int> RunAsync(Action<ConsoleProcessOutput>? output = null, CancellationToken cancellationToken = default)
    {
        return await process.RunAsync(output is null ? null : chunk => output(new(chunk.Stream == QueueListenerOutputStream.StandardOutput ? ConsoleProcessOutputStream.StandardOutput : ConsoleProcessOutputStream.StandardError, chunk.Data)), cancellationToken).ConfigureAwait(false);
    }
    private static string Quote(string value) => value.Length > 0 && !value.Any(character => char.IsWhiteSpace(character) || character is '"' or '\\') ? value : "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
}

public sealed record ConsoleProcessResult(IConsoleProcess Command, int ExitCode, string StandardOutput, string StandardError)
{
    public bool IsSuccessful => ExitCode == 0;
}

public sealed class ConsoleProcessFailedException(ConsoleProcessResult result)
    : InvalidOperationException($"The command \"{result.Command.CommandLine}\" failed with exit code {result.ExitCode}.")
{
    public ConsoleProcessResult Result { get; } = result;
}
