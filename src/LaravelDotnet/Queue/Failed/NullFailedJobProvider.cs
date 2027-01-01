namespace LaravelDotnet.Queue.Failed;

/// <summary>Disables failure persistence while keeping the queue failure lifecycle intact.</summary>
public sealed class NullFailedJobProvider : IFailedJobProvider, ICountableFailedJobProvider
{
    public object? Log(string connection, string queue, string payload, Exception exception) => null;
    public IReadOnlyList<object?> Ids(string? queue = null) => [];
    public IReadOnlyList<FailedJob> All() => [];
    public FailedJob? Find(object? id) => null;
    public bool Forget(object? id) => true;
    public void Flush(double? hours = null, string? queue = null) { }
    public long Count(string? connection = null, string? queue = null) => 0;
    public long Prune(DateTimeOffset before) => throw new NotSupportedException("Null failed job storage does not support pruning.");
}
