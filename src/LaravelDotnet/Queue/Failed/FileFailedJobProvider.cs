using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Cache;
using LaravelDotnet.Support;

namespace LaravelDotnet.Queue.Failed;

/// <summary>Newest-first JSON failed-job storage with optional cache-coordinated mutations.</summary>
public sealed class FileFailedJobProvider(string path, int limit = 100, Func<CacheRepository>? lockProviderResolver = null, TimeProvider? clock = null) : IFailedJobProvider, ICountableFailedJobProvider, IPrunableFailedJobProvider
{
    private readonly string file = !string.IsNullOrEmpty(path) ? path : throw new ArgumentException("A failed-job file path is required.", nameof(path));
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, MaxDepth = 512 };
    private sealed record StoredJob([property: JsonPropertyName("id")] JsonElement Id,
        [property: JsonPropertyName("connection")] string Connection, [property: JsonPropertyName("queue")] string Queue,
        [property: JsonPropertyName("payload")] string Payload, [property: JsonPropertyName("exception")] string Exception,
        [property: JsonPropertyName("failed_at")] string FailedAt, [property: JsonPropertyName("failed_at_timestamp")] long Timestamp)
    { [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; init; } }
    public object? Log(string connection, string queue, string payload, Exception exception) => Locked(() =>
    {
        using var document = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 512 }); var id = JsonData.ConvertJson(document.RootElement.GetProperty("uuid")); var now = time.GetUtcNow();
        var jobs = Read(); jobs.Insert(0, new(JsonSerializer.SerializeToElement(id, Json), connection, queue, payload, exception.ToString(), now.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), now.ToUnixTimeSeconds()));
        Write(jobs.Take(limit >= 0 ? limit : Math.Max(0, jobs.Count + limit))); return id;
    });
    public IReadOnlyList<object?> Ids(string? queue = null) => Read().Where(job => queue is null || Arr.ValuesEqual(job.Queue, queue, strict: false)).Select(job => JsonData.ConvertJson(job.Id)).ToArray();
    public IReadOnlyList<FailedJob> All() => Read().Select(ToJob).ToArray();
    public FailedJob? Find(object? id) => Read().FirstOrDefault(job => Arr.ValuesEqual(JsonData.ConvertJson(job.Id), id, strict: true)) is { } found ? ToJob(found) : null;
    public bool Forget(object? id) => Locked(() => { var jobs = Read(); var removed = jobs.RemoveAll(job => Arr.ValuesEqual(JsonData.ConvertJson(job.Id), id, strict: true)); Write(jobs); return removed != 0; });
    public void Flush(double? hours = null, string? queue = null) => Locked(() =>
    {
        var before = time.GetUtcNow().AddHours(-(hours ?? 0)).ToUnixTimeSeconds(); Write(Read().Where(job => !(job.Timestamp <= before && (queue is null || job.Queue == queue)))); return 0;
    });
    public long Prune(DateTimeOffset before) => Locked(() => { var jobs = Read(); var removed = jobs.RemoveAll(job => job.Timestamp <= before.ToUnixTimeSeconds()); Write(jobs); return (long)removed; });
    public long Count(string? connection = null, string? queue = null) => Read().LongCount(job => (connection is null || job.Connection == connection) && (queue is null || job.Queue == queue));
    private T Locked<T>(Func<T> callback)
    {
        if (lockProviderResolver is null) return callback();
        var lease = lockProviderResolver().Store.Lock("laravel-failed-jobs", TimeSpan.FromSeconds(5)); lease.BlockAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
        try { return callback(); } finally { lease.Release(); }
    }
    private List<StoredJob> Read()
    {
        if (!File.Exists(file)) return [];
        string content;
        try { using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var reader = new StreamReader(stream, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false); content = reader.ReadToEnd(); }
        catch (FileNotFoundException) { return []; } catch (DecoderFallbackException) { return []; }
        if (string.IsNullOrWhiteSpace(content)) return [];
        JsonDocument document; try { document = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = 512 }); } catch (JsonException) { return []; }
        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array) return [];
            try
            {
                var jobs = document.RootElement.Deserialize<List<StoredJob>>(Json) ?? [];
                if (jobs.Any(job => job is null || job.Id.ValueKind == JsonValueKind.Undefined || job.Connection is null || job.Queue is null || job.Payload is null || job.Exception is null || job.FailedAt is null)) throw new InvalidDataException("A stored failed-job record is malformed.");
                return jobs;
            }
            catch (JsonException error) { throw new InvalidDataException("A stored failed-job record is malformed.", error); }
        }
    }
    private void Write(IEnumerable<StoredJob> jobs)
    {
        using var stream = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.ReadWrite); JsonSerializer.Serialize(stream, jobs.ToArray(), Json);
    }
    private static FailedJob ToJob(StoredJob job) => new(JsonData.ConvertJson(job.Id), job.Connection, job.Queue, job.Payload, job.Exception,
        DateTimeOffset.Parse(job.FailedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal));
}
