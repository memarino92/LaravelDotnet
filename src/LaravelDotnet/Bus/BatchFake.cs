using System.Collections;
using LaravelDotnet.Support;

namespace LaravelDotnet.Bus;

public sealed class BatchFake : Batch
{
    public BatchFake(string id, string name = "", long totalJobs = 0, long pendingJobs = 0, long failedJobs = 0,
        IEnumerable<string>? failedJobIds = null, IReadOnlyDictionary<string, object?>? options = null,
        DateTimeOffset? createdAt = null, DateTimeOffset? cancelledAt = null, DateTimeOffset? finishedAt = null, TimeProvider? clock = null)
        : base(id, name, totalJobs, pendingJobs, failedJobs, failedJobIds, options, createdAt, cancelledAt, finishedAt, clock) { }
    public List<object?> Added { get; } = [];
    public bool IsDeleted { get; private set; }
    public override BatchFake Fresh() => this;
    public BatchFake Add(object? jobs)
    {
        var values = jobs switch
        {
            null => [], Collection collection => collection.All().Values.ToArray(), IDictionary dictionary => dictionary.Values.Cast<object?>().ToArray(),
            IEnumerable sequence when jobs is not string => sequence.Cast<object?>().ToArray(), _ => new[] { jobs },
        };
        Added.AddRange(values); TotalJobs = checked(TotalJobs + values.Length); return this;
    }
    public void RecordSuccessfulJob(string jobId) { ArgumentNullException.ThrowIfNull(jobId); }
    public void DecrementPendingJobs(string jobId) { ArgumentNullException.ThrowIfNull(jobId); }
    public void RecordFailedJob(string jobId, Exception error) { ArgumentNullException.ThrowIfNull(jobId); }
    public UpdatedBatchJobCounts IncrementFailedJobs(string jobId) { ArgumentNullException.ThrowIfNull(jobId); return new(); }
    public override void Cancel(Exception? error = null, TimeProvider? clock = null) => CancelledAt = (clock ?? TimeProvider.System).GetUtcNow();
    public override void Delete() => IsDeleted = true;
    public bool Deleted() => IsDeleted;
}
