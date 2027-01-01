using LaravelDotnet.Queue.Events;

namespace LaravelDotnet.Queue;

public sealed partial class QueueManager
{
    public void Before(Action<JobProcessing> callback) => Listen(callback);
    public void Before(Func<JobProcessing, object?> callback) => Listen(callback);
    public void After(Action<JobProcessed> callback) => Listen(callback);
    public void After(Func<JobProcessed, object?> callback) => Listen(callback);
    public void ExceptionOccurred(Action<JobExceptionOccurred> callback) => Listen(callback);
    public void ExceptionOccurred(Func<JobExceptionOccurred, object?> callback) => Listen(callback);
    public void Looping(Action<Looping> callback) => Listen(callback);
    public void Looping(Func<Looping, object?> callback) => Listen(callback);
    public void Failing(Action<JobFailed> callback) => Listen(callback);
    public void Failing(Func<JobFailed, object?> callback) => Listen(callback);
    public void Starting(Action<WorkerStarting> callback) => Listen(callback);
    public void Starting(Func<WorkerStarting, object?> callback) => Listen(callback);
    public void Stopping(Action<WorkerStopping> callback) => Listen(callback);
    public void Stopping(Func<WorkerStopping, object?> callback) => Listen(callback);

    private void Listen<TEvent>(Action<TEvent> callback) where TEvent : class
    {
        ArgumentNullException.ThrowIfNull(callback);
        (events ?? throw new InvalidOperationException("Queue lifecycle hooks require an EventDispatcher.")).Listen(callback);
    }
    private void Listen<TEvent>(Func<TEvent, object?> callback) where TEvent : class
    {
        ArgumentNullException.ThrowIfNull(callback);
        (events ?? throw new InvalidOperationException("Queue lifecycle hooks require an EventDispatcher.")).Listen(callback);
    }
}
