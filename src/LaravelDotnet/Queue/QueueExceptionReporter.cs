using Microsoft.Extensions.Logging;

namespace LaravelDotnet.Queue;

public interface IQueueExceptionReporter { void Report(Exception error); }
internal sealed class LoggerQueueExceptionReporter(ILogger<LoggerQueueExceptionReporter> logger) : IQueueExceptionReporter
{
    public void Report(Exception error) => logger.LogError(error, "Queued job exception.");
}
