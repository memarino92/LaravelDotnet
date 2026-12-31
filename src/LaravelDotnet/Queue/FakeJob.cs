namespace LaravelDotnet.Queue;

/// <summary>Records interactions without running handlers or emitting lifecycle events.</summary>
public class FakeJob : QueueJob
{
    private readonly string id = Guid.NewGuid().ToString();
    public override string Id => id;
    public override string? Queue => null;
    public int AttemptCount { get; set; } = 1;
    public override int Attempts => AttemptCount;
    public object? BackoffSchedule { get; set; }
    public override object? Backoff => BackoffSchedule;
    public object? ReleaseDelay { get; private set; }
    public Exception? FailedWith { get; private set; }
    public override void Release(object? delay) { IsReleased = true; ReleaseDelay = delay; }
    public override void Fail(Exception? error = null) { HasFailed = true; FailedWith = error; }
}
