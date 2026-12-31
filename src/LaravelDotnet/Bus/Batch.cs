using LaravelDotnet.Support;

namespace LaravelDotnet.Bus;

/// <summary>Batch metadata and status; storage and dispatch contracts are supplied separately.</summary>
public class Batch : IArrayable, IJsonSerializable
{
    public Batch(string id, string name = "", long totalJobs = 0, long pendingJobs = 0, long failedJobs = 0,
        IEnumerable<string>? failedJobIds = null, IReadOnlyDictionary<string, object?>? options = null,
        DateTimeOffset? createdAt = null, DateTimeOffset? cancelledAt = null, DateTimeOffset? finishedAt = null, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(id); ArgumentNullException.ThrowIfNull(name);
        Id = id; Name = name; TotalJobs = totalJobs; PendingJobs = pendingJobs; FailedJobs = failedJobs;
        FailedJobIds = failedJobIds?.ToArray() ?? []; Options = options is null ? new(StringComparer.Ordinal) : Arr.CopyMap(options);
        CreatedAt = createdAt ?? (clock ?? TimeProvider.System).GetUtcNow(); CancelledAt = cancelledAt; FinishedAt = finishedAt;
    }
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
    public Dictionary<string, object?> ToArray() => new()
    {
        ["id"] = Id, ["name"] = Name, ["totalJobs"] = TotalJobs, ["pendingJobs"] = PendingJobs,
        ["processedJobs"] = ProcessedJobs(), ["progress"] = Progress(), ["failedJobs"] = FailedJobs,
        ["options"] = Arr.CopyMap(Options), ["createdAt"] = CreatedAt, ["cancelledAt"] = CancelledAt, ["finishedAt"] = FinishedAt,
    };
    public object ToArrayValue() => ToArray();
    public object JsonSerialize() => ToArray();
}

public sealed record UpdatedBatchJobCounts(long PendingJobs = 0, long FailedJobs = 0)
{
    public bool AllJobsHaveRanExactlyOnce() => PendingJobs == FailedJobs;
}
