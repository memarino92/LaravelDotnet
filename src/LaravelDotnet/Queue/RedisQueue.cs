using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Events;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace LaravelDotnet.Queue;

public sealed class RedisQueueOptions
{
    public string DefaultQueue { get; set; } = "default";
    public int Database { get; set; } = -1;
    public string Prefix { get; set; } = "";
    public bool? Cluster { get; set; }
    public int? RetryAfter { get; set; } = 60;
    public int? BlockFor { get; set; }
    public int MigrationBatchSize { get; set; } = -1;
    public bool AfterCommit { get; set; }
    /// <summary>Creates an exclusively owned connection for BLPOP; it is closed after each wait.</summary>
    public Func<Task<IConnectionMultiplexer>>? BlockingConnectionFactory { get; set; }
}

/// <summary>Redis transport on an application-owned multiplexer, with native atomic Lua operations.</summary>
public sealed partial class RedisQueue : IQueue, IRawQueue, IQueueConnection, IQueueConsumer, IIndexedQueueConsumer, IQueueInspection, IClearableQueue, IQueueCommandCodecProvider, IQueueRetryCommandRestorer
{
    private readonly IConnectionMultiplexer connection;
    private readonly IDatabase database;
    private readonly RedisQueueOptions options;
    private readonly IQueueCommandCodec? codec;
    private readonly IServiceProvider? services;
    private readonly EventDispatcher? events;
    private readonly IQueueTransactions? transactions;
    private readonly TimeProvider time;
    private readonly RedisQueueKeyspace keys;
    private bool secondaryQueueHadJob;

    public RedisQueue(IConnectionMultiplexer connection, RedisQueueOptions? options = null, IQueueCommandCodec? codec = null,
        IServiceProvider? services = null, TimeProvider? clock = null, EventDispatcher? events = null, IQueueTransactions? transactions = null)
    {
        this.connection = connection ?? throw new ArgumentNullException(nameof(connection)); var settings = options ?? new();
        this.options = new() { DefaultQueue = settings.DefaultQueue, Database = settings.Database, Prefix = settings.Prefix, Cluster = settings.Cluster,
            RetryAfter = settings.RetryAfter, BlockFor = settings.BlockFor, MigrationBatchSize = settings.MigrationBatchSize, AfterCommit = settings.AfterCommit, BlockingConnectionFactory = settings.BlockingConnectionFactory };
        this.codec = codec; this.services = services; this.events = events; this.transactions = transactions; time = clock ?? TimeProvider.System;
        if (this.options.BlockFor < 0) throw new ArgumentOutOfRangeException(nameof(options), "Redis blocking time must be zero or positive.");
        database = connection.GetDatabase(this.options.Database);
        keys = new(this.options.DefaultQueue, this.options.Prefix, () => this.options.Cluster ?? connection.GetEndPoints().Any(endpoint => connection.GetServer(endpoint).ServerType == ServerType.Cluster));
    }

    public string? ConnectionName { get; set; }
    public Func<string> UuidFactory { get; set; } = () => Guid.CreateVersion7().ToString();
    public Func<string> IdFactory { get; set; } = () => Guid.NewGuid().ToString("N");
    public IQueueCommandCodec CommandCodec => codec ?? throw new InvalidOperationException("Redis object submission requires registered durable command schemas.");
    public IConnectionMultiplexer GetRedis() => connection;
    private string RequestedQueue(string? queue) => Arr.Truthy(queue) ? queue! : options.DefaultQueue;
    private string LogicalQueue(string? queue) => (services?.GetService<QueueRoutes>())?.ForwardedQueue(RequestedQueue(queue), ConnectionName) ?? RequestedQueue(queue);
    public string GetQueue(string? queue = null) => "queues:" + LogicalQueue(queue);
    public string GetQueueRedisKey(string? queue = null) => keys.ResolvedRedisKey(LogicalQueue(queue));
    public bool IsClusterConnection => keys.IsCluster;
    public string? PushRaw(string payload, string? queue = null, IReadOnlyDictionary<string, object?>? rawOptions = null)
    {
        ArgumentNullException.ThrowIfNull(payload); var key = GetQueueRedisKey(queue);
        database.ScriptEvaluate(RedisQueueLua.Push, [key, key + ":notify"], [payload]); return PayloadId(payload);
    }
    object? IRawQueue.PushRaw(string payload, string? queue, IReadOnlyDictionary<string, object?>? rawOptions) => PushRaw(payload, queue, rawOptions);
    public string? LaterRaw(object delay, string payload, string? queue = null)
    {
        database.ScriptEvaluate(RedisQueueLua.Later, [GetQueueRedisKey(queue) + ":delayed"], [AvailableAt(delay), payload]); return PayloadId(payload);
    }
    private static string? PayloadId(string payload)
    {
        try { using var json = JsonDocument.Parse(payload); return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("id", out var id) && id.ValueKind != JsonValueKind.Null ? id.ToString() : null; }
        catch (JsonException) { return null; }
    }
    private long AvailableAt(object? delay) => delay switch
    {
        DateTimeOffset date => date.ToUnixTimeSeconds(), DateTime date => new DateTimeOffset(date).ToUnixTimeSeconds(),
        TimeSpan interval => time.GetUtcNow().Add(interval).ToUnixTimeSeconds(), null => time.GetUtcNow().ToUnixTimeSeconds(),
        _ => time.GetUtcNow().ToUnixTimeSeconds() + (long)Convert.ToDouble(delay, CultureInfo.InvariantCulture)
    };
    private long SecondsUntil(object? delay) => delay is DateTime or DateTimeOffset or TimeSpan ? Math.Max(0, AvailableAt(delay) - time.GetUtcNow().ToUnixTimeSeconds()) : delay is null ? 0 : (long)Convert.ToDouble(delay, CultureInfo.InvariantCulture);

    public RedisJob? Pop(string? queue = null, int index = 0) => Sync(() => PopAsync(queue, index));
    QueueJob? IQueueConsumer.Pop(string? queue) => Pop(queue);
    QueueJob? IIndexedQueueConsumer.Pop(string queue, int index) => Pop(queue, index);
    public async Task<RedisJob?> PopAsync(string? queue = null, int index = 0, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested(); var key = GetQueueRedisKey(queue);
        await MigrateAsync(key + ":delayed", key, cancellationToken).ConfigureAwait(false);
        if (options.RetryAfter is not null) await MigrateAsync(key + ":reserved", key, cancellationToken).ConfigureAwait(false);
        var block = !secondaryQueueHadJob && index == 0;
        var pair = await RetrieveAsync(key, block, cancellationToken).ConfigureAwait(false);
        if (index == 0) secondaryQueueHadJob = false;
        if (pair.Reserved is null) return null;
        if (index > 0) secondaryQueueHadJob = true;
        return new RedisJob(this, pair.Raw!, pair.Reserved, RequestedQueue(queue), ConnectionName, events);
    }
    private async Task<(string? Raw, string? Reserved)> RetrieveAsync(string key, bool block, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Once a mutating reservation is submitted, observe its result rather than abandon a claimed job on cancellation.
        var result = (RedisResult[]?)await database.ScriptEvaluateAsync(RedisQueueLua.Pop, [key, key + ":reserved", key + ":notify"], [AvailableAt(options.RetryAfter)]).ConfigureAwait(false);
        var raw = result is { Length: > 0 } && !result[0].IsNull ? (string?)result[0] : null;
        var reserved = result is { Length: > 1 } && !result[1].IsNull ? (string?)result[1] : null;
        if (raw is null && block && options.BlockFor is not null && await WaitForNotificationAsync(key + ":notify", token).ConfigureAwait(false))
            return await RetrieveAsync(key, false, token).ConfigureAwait(false);
        return (raw, reserved);
    }
    private async Task<bool> WaitForNotificationAsync(string key, CancellationToken token)
    {
        var factory = options.BlockingConnectionFactory ?? throw new InvalidOperationException("Blocking Redis polling requires an exclusively owned connection factory.");
        var candidate = await factory().ConfigureAwait(false);
        if (ReferenceEquals(candidate, connection)) throw new InvalidOperationException("Blocking polling must not use the shared Redis multiplexer.");
        using var blocking = candidate;
        try
        {
            token.ThrowIfCancellationRequested();
            var request = blocking.GetDatabase(database.Database).ExecuteAsync("BLPOP", (RedisKey)key, options.BlockFor!.Value);
            try { return !(await request.WaitAsync(token).ConfigureAwait(false)).IsNull; }
            catch (OperationCanceledException)
            {
                await blocking.CloseAsync(false).ConfigureAwait(false);
                try { await request.ConfigureAwait(false); } catch (RedisException) { } catch (ObjectDisposedException) { }
                throw;
            }
        }
        finally { await blocking.CloseAsync(false).ConfigureAwait(false); }
    }
    private async Task MigrateAsync(string from, string to, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await database.ScriptEvaluateAsync(RedisQueueLua.MigrateExpiredJobs, [from, to, to + ":notify"], [time.GetUtcNow().ToUnixTimeSeconds(), options.MigrationBatchSize]).ConfigureAwait(false);
    }
    public IReadOnlyList<string> MigrateExpiredJobs(string from, string to) => ((RedisResult[]?)database.ScriptEvaluate(RedisQueueLua.MigrateExpiredJobs, [from, to, to + ":notify"], [time.GetUtcNow().ToUnixTimeSeconds(), options.MigrationBatchSize]) ?? []).Select(value => (string)value!).ToArray();
    public void DeleteReserved(string queue, RedisJob job) => database.SortedSetRemove(GetQueueRedisKey(queue) + ":reserved", job.ReservedBody);
    public void DeleteAndRelease(string queue, RedisJob job, object? delay = null) => database.ScriptEvaluate(RedisQueueLua.Release,
        [GetQueueRedisKey(queue) + ":delayed", GetQueueRedisKey(queue) + ":reserved"], [job.ReservedBody, AvailableAt(delay)]);
    public long Clear(string? queue = null)
    {
        var key = GetQueueRedisKey(queue); return (long)database.ScriptEvaluate(RedisQueueLua.Clear, [key, key + ":delayed", key + ":reserved", key + ":notify"]);
    }
    internal static T Sync<T>(Func<Task<T>> action) { var context = SynchronizationContext.Current; try { SynchronizationContext.SetSynchronizationContext(null); return action().GetAwaiter().GetResult(); } finally { SynchronizationContext.SetSynchronizationContext(context); } }
}

internal sealed class RedisQueueKeyspace(string defaultQueue, string prefix, Func<bool> cluster)
{
    private readonly Lazy<bool> isCluster = new(cluster);
    internal bool IsCluster => isCluster.Value;
    private string Name(string? queue) => Arr.Truthy(queue) ? queue! : defaultQueue;
    internal string GetQueue(string? queue) => "queues:" + Name(queue);
    internal string RedisKey(string? queue) => ResolvedRedisKey(Name(queue));
    internal string ResolvedRedisKey(string name)
    {
        var open = name.IndexOf('{'); var close = open < 0 ? -1 : name.IndexOf('}', open + 1);
        return prefix + "queues:" + (IsCluster && !(close > open + 1 && open >= 0) ? "{" + name + "}" : name);
    }
    internal static IReadOnlyList<string> Names(IEnumerable<string> redisKeys)
    {
        var result = new List<string>();
        foreach (var key in redisKeys)
        {
            var offset = key.IndexOf("queues:", StringComparison.Ordinal); if (offset < 0) continue;
            var name = key[(offset + 7)..]; var end = name.IndexOf(':'); if (end >= 0) name = name[..end]; name = name.Trim('{', '}');
            if (!result.Any(previous => Arr.ValuesEqual(previous, name, strict: false))) result.Add(name);
        }
        return result;
    }
}
