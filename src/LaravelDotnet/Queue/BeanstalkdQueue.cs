using System.Globalization;
using System.Runtime.CompilerServices;
using LaravelDotnet.Events;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public sealed class BeanstalkdQueueOptions
{
    public string DefaultQueue { get; set; } = "default";
    public int TimeToRun { get; set; } = 60;
    public int BlockFor { get; set; }
    public bool AfterCommit { get; set; }
}

/// <summary>Beanstalkd transport using an application-owned session and registered durable command schemas.</summary>
public sealed partial class BeanstalkdQueue : IQueue, IRawQueue, IQueueConnection, IQueueConsumer, IQueueInspection, IQueueCommandCodecProvider, IQueueRetryCommandRestorer
{
    public const uint DefaultPriority = 1024;
    private static readonly ConditionalWeakTable<IBeanstalkdClient, SemaphoreSlim> Sessions = new();
    private readonly IBeanstalkdClient client;
    private readonly SemaphoreSlim session;
    private readonly BeanstalkdQueueOptions options;
    private readonly IQueueCommandCodec? codec;
    private readonly IServiceProvider? services;
    private readonly EventDispatcher? events;
    private readonly IQueueTransactions? transactions;
    private readonly TimeProvider time;
    public string? ConnectionName { get; set; }
    public Func<string> UuidFactory { get; set; } = () => Guid.NewGuid().ToString();
    public IQueueCommandCodec CommandCodec => codec ?? throw new InvalidOperationException("Object Beanstalkd submission requires a registered durable command codec.");
    public BeanstalkdQueue(IBeanstalkdClient client, BeanstalkdQueueOptions? options = null, IQueueCommandCodec? codec = null,
        IServiceProvider? services = null, TimeProvider? clock = null, EventDispatcher? events = null, IQueueTransactions? transactions = null)
    {
        this.client = client ?? throw new ArgumentNullException(nameof(client)); var settings = options ?? new();
        this.options = new() { DefaultQueue = settings.DefaultQueue, TimeToRun = settings.TimeToRun, BlockFor = settings.BlockFor, AfterCommit = settings.AfterCommit };
        if (this.options.BlockFor < 0 || this.options.TimeToRun < 0) throw new ArgumentOutOfRangeException(nameof(options));
        this.codec = codec; this.services = services; this.events = events; this.transactions = transactions; time = clock ?? TimeProvider.System;
        session = Sessions.GetValue(client, _ => new(1, 1));
    }
    public IBeanstalkdClient GetClient() => client;
    internal IServiceProvider? Services => services;
    public string GetQueue(string? queue = null)
    {
        var name = Arr.Truthy(queue) ? queue! : options.DefaultQueue;
        return services?.GetService<QueueRoutes>()?.ForwardedQueue(name, ConnectionName) ?? name;
    }
    public string GetQueue(object? queue) => GetQueue(QueueOption.Optional(queue));
    internal T WithClient<T>(Func<IBeanstalkdClient, T> action)
    {
        session.Wait(); try { return action(client); } finally { session.Release(); }
    }
    internal void WithClient(Action<IBeanstalkdClient> action) => WithClient(value => { action(value); return true; });
    public string PushRaw(string payload, string? queue = null, IReadOnlyDictionary<string, object?>? options = null) => Store(payload, queue, 0);
    object? IRawQueue.PushRaw(string payload, string? queue, IReadOnlyDictionary<string, object?>? options) => PushRaw(payload, queue, options);
    private string Store(string payload, string? queue, long delay) => WithClient(value =>
    {
        value.UseTube(new(GetQueue(queue))); return value.Put(payload, DefaultPriority, delay, options.TimeToRun);
    });
    public BeanstalkdJob? Pop(string? queue = null) => PopAsync(queue).GetAwaiter().GetResult();
    QueueJob? IQueueConsumer.Pop(string? queue) => Pop(queue);
    public async Task<BeanstalkdJob?> PopAsync(string? queue = null, CancellationToken cancellationToken = default)
    {
        await session.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var name = GetQueue(queue); var tube = new BeanstalkdTubeName(name); client.Watch(tube);
            foreach (var watched in client.ListTubesWatched()) if (watched.Value != tube.Value) client.Ignore(watched);
            var message = await client.ReserveWithTimeoutAsync(options.BlockFor, cancellationToken).ConfigureAwait(false);
            return message is null ? null : new(this, message, name, ConnectionName, events);
        }
        finally { session.Release(); }
    }
    public void DeleteMessage(string? queue, string id)
    {
        if (id.Length == 0 || id.Any(character => !char.IsAsciiDigit(character))) throw new ArgumentException("Job ID must be a numeric string.", nameof(id));
        WithClient(value => { value.UseTube(new(GetQueue(queue))); value.Delete(new(id, "")); });
    }
    private BeanstalkdTubeStatistics Stats(string? queue) => WithClient(value => value.StatsTube(new(GetQueue(queue))));
    public long Size(string? queue = null) { var stats = Stats(queue); return stats.Ready + stats.Delayed + stats.Reserved; }
    public long PendingSize(string? queue = null) => Stats(queue).Ready;
    public long DelayedSize(string? queue = null) => Stats(queue).Delayed;
    public long ReservedSize(string? queue = null) => Stats(queue).Reserved;
    public long TotalSize() => 0;
    public long TotalPendingSize() => 0;
    public long TotalDelayedSize() => 0;
    public long TotalReservedSize() => 0;
    public long? CreationTimeOfOldestPendingJob(string? queue = null) => null;
    public IReadOnlyList<InspectedJob> PendingJobs(string? queue = null) => [];
    public IReadOnlyList<InspectedJob> DelayedJobs(string? queue = null) => [];
    public IReadOnlyList<InspectedJob> ReservedJobs(string? queue = null) => [];
    public IReadOnlyList<InspectedJob> AllPendingJobs() => [];
    public IReadOnlyList<InspectedJob> AllDelayedJobs() => [];
    public IReadOnlyList<InspectedJob> AllReservedJobs() => [];
    private long SecondsUntil(object value) => value switch
    {
        DateTimeOffset instant => Math.Max(0, instant.ToUnixTimeSeconds() - time.GetUtcNow().ToUnixTimeSeconds()),
        DateTime instant => Math.Max(0, new DateTimeOffset(instant).ToUnixTimeSeconds() - time.GetUtcNow().ToUnixTimeSeconds()),
        TimeSpan interval => Math.Max(0, (long)interval.TotalSeconds),
        _ => decimal.ToInt64(Convert.ToDecimal(value, CultureInfo.InvariantCulture))
    };
}
