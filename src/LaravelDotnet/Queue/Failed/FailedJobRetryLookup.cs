namespace LaravelDotnet.Queue.Failed;

/// <summary>Optional provider capability for keyed, potentially lazy retry groups.</summary>
public interface IFailedJobRetryLookupProvider
{
    FailedJobRetryLookup FindForRetry(object? id);
}

public sealed class FailedJobRetryLookup
{
    private FailedJobRetryLookup(FailedJob? job, IEnumerable<KeyValuePair<object?, FailedJob>>? jobs) { Job = job; Jobs = jobs; }
    public FailedJob? Job { get; }
    public IEnumerable<KeyValuePair<object?, FailedJob>>? Jobs { get; }
    public static FailedJobRetryLookup Single(FailedJob? job) => new(job, null);
    public static FailedJobRetryLookup Many(IEnumerable<KeyValuePair<object?, FailedJob>> jobs)
    { ArgumentNullException.ThrowIfNull(jobs); return new(null, jobs); }
}
