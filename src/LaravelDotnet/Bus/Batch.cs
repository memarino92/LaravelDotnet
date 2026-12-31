using LaravelDotnet.Support;
using System.Text.Json.Serialization;

namespace LaravelDotnet.Bus;

/// <summary>Batch metadata and status; storage and dispatch contracts are supplied separately.</summary>
[JsonConverter(typeof(BatchJsonConverter))]
public partial class Batch : IArrayable, IJsonSerializable
{
    public Batch(string id, string name = "", long totalJobs = 0, long pendingJobs = 0, long failedJobs = 0,
        IEnumerable<string>? failedJobIds = null, IReadOnlyDictionary<string, object?>? options = null,
        DateTimeOffset? createdAt = null, DateTimeOffset? cancelledAt = null, DateTimeOffset? finishedAt = null, TimeProvider? clock = null, IBatchRepository? repository = null, IServiceProvider? services = null)
    {
        this.repository = repository; this.services = services;
        ArgumentNullException.ThrowIfNull(id); ArgumentNullException.ThrowIfNull(name);
        Id = id; Name = name; TotalJobs = totalJobs; PendingJobs = pendingJobs; FailedJobs = failedJobs;
        FailedJobIds = failedJobIds?.ToArray() ?? []; Options = options is null ? new(StringComparer.Ordinal) : Arr.CopyMap(options);
        CreatedAt = createdAt ?? (clock ?? TimeProvider.System).GetUtcNow(); CancelledAt = cancelledAt; FinishedAt = finishedAt;
    }
    [NonSerialized] private readonly IBatchRepository? repository;
    private IBatchRepository Repository => repository ?? throw new InvalidOperationException("This batch has no repository. Look it up through IBatchRepository to perform storage operations.");
    public virtual Batch? Fresh() => Repository.Find(Id);
    public virtual void Cancel(Exception? error = null, TimeProvider? clock = null) { Repository.Cancel(Id); Dispatch(new Events.BatchCanceled(Fresh() ?? this, error)); }
    public virtual void Delete() => Repository.Delete(Id);
    public string Id { get; set; }
    public string Name { get; set; }
    public long TotalJobs { get; set; }
    public long PendingJobs { get; set; }
    public long FailedJobs { get; set; }
    public string[] FailedJobIds { get; set; }
    public Dictionary<string, object?> Options { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public long ProcessedJobs() => checked(TotalJobs - PendingJobs);
    public long Progress() => TotalJobs > 0 ? checked((long)Math.Round((double)ProcessedJobs() / TotalJobs * 100, MidpointRounding.AwayFromZero)) : 0;
    public bool Finished() => FinishedAt is not null;
    public bool Cancelled() => CancelledAt is not null;
    public bool Canceled() => Cancelled();
    public bool AllowsFailures() => Options.GetValueOrDefault("allowFailures") is true;
    public bool HasFailures() => FailedJobs > 0;
    public bool HasProgressCallbacks() => HasCallbacks("progress");
    public bool HasThenCallbacks() => HasCallbacks("then");
    public bool HasCatchCallbacks() => HasCallbacks("catch");
    public bool HasFailureCallbacks() => HasCallbacks("failure");
    public bool HasFinallyCallbacks() => HasCallbacks("finally");
    private bool HasCallbacks(string key) => Arr.Truthy(Options.GetValueOrDefault(key));
    public object? this[string key] => Options.GetValueOrDefault(key);
    public Dictionary<string, object?> ToArray() => Metadata(copyOptions: true);
    internal Dictionary<string, object?> Metadata(bool copyOptions) => new()
    {
        ["id"] = Id, ["name"] = Name, ["totalJobs"] = TotalJobs, ["pendingJobs"] = PendingJobs,
        ["processedJobs"] = ProcessedJobs(), ["progress"] = Progress(), ["failedJobs"] = FailedJobs,
        ["options"] = copyOptions ? Arr.CopyMap(Options) : Options, ["createdAt"] = CreatedAt, ["cancelledAt"] = CancelledAt, ["finishedAt"] = FinishedAt,
    };
    public object ToArrayValue() => ToArray();
    public object JsonSerialize() => BatchJsonProjection.Create(this);
}

public sealed record UpdatedBatchJobCounts(long PendingJobs = 0, long FailedJobs = 0)
{
    public bool AllJobsHaveRanExactlyOnce() => PendingJobs == FailedJobs;
}
