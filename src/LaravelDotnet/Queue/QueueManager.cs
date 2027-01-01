using System.Collections.ObjectModel;
using LaravelDotnet.Events;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public interface IQueueConnection { string? ConnectionName { get; set; } }

public sealed class QueueManagerOptions
{
    public string DefaultConnection { get; set; } = "sync";
    internal Dictionary<string, IReadOnlyDictionary<string, object?>> Connections { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, Func<IServiceProvider, IReadOnlyDictionary<string, object?>, IQueue>> Connectors { get; } = new(StringComparer.Ordinal);
    public QueueManagerOptions ConfigureConnection(string name, string driver, IReadOnlyDictionary<string, object?>? configuration = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name); ArgumentException.ThrowIfNullOrWhiteSpace(driver);
        var settings = configuration is null ? new Dictionary<string, object?>() : new Dictionary<string, object?>(configuration); settings["driver"] = driver;
        Connections[name] = new ReadOnlyDictionary<string, object?>(settings); return this;
    }
    public QueueManagerOptions AddConnector(string driver, Func<IServiceProvider, IReadOnlyDictionary<string, object?>, IQueue> connector)
    { ArgumentException.ThrowIfNullOrWhiteSpace(driver); ArgumentNullException.ThrowIfNull(connector); Connectors[driver] = connector; return this; }
    public QueueManagerOptions AddConnection(string name, Func<IServiceProvider, IQueue> factory, string? defaultQueue = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        AddConnector("delegate", (provider, settings) => ((Func<IServiceProvider, IQueue>)settings["factory"]!)(provider));
        var settings = new Dictionary<string, object?> { ["factory"] = factory };
        if (defaultQueue is not null) settings["queue"] = defaultQueue;
        return ConfigureConnection(name, "delegate", settings);
    }
    public QueueManagerOptions AddFailoverConnection(string name, params string[] connections)
    {
        ArgumentNullException.ThrowIfNull(connections); var names = connections.ToArray();
        return AddConnection(name, provider => new FailoverQueue(
            provider.GetRequiredService<QueueManager>(), provider.GetRequiredService<EventDispatcher>(), names));
    }
}

/// <summary>Resolves named connections lazily within an application service scope.</summary>
public sealed partial class QueueManager : IQueue
{
    private readonly IServiceProvider services;
    private readonly EventDispatcher? events;
    private readonly Lock gate = new();
    private readonly Dictionary<string, IReadOnlyDictionary<string, object?>> configuration;
    private readonly Dictionary<string, Func<IServiceProvider, IReadOnlyDictionary<string, object?>, IQueue>> connectors;
    private readonly Dictionary<string, IQueue> connections = new(StringComparer.Ordinal);
    private readonly HashSet<string> resolving = new(StringComparer.Ordinal);
    private string defaultConnection;
    public QueueManager(IServiceProvider services, QueueManagerOptions? options = null, EventDispatcher? events = null)
    {
        this.services = services; this.events = events; options ??= new(); defaultConnection = options.DefaultConnection;
        configuration = new(options.Connections, StringComparer.Ordinal); connectors = new(options.Connectors, StringComparer.Ordinal);
    }
    public string GetDefaultDriver() { lock (gate) return defaultConnection; }
    internal string DefaultQueue(string connection) { lock (gate) return configuration.TryGetValue(connection, out var settings) && settings.TryGetValue("queue", out var queue) ? QueueOption.Optional(queue) ?? "default" : "default"; }
    public void SetDefaultDriver(object name) { lock (gate) defaultConnection = QueueOption.Required(name); }
    public bool Connected(object? name = null) { lock (gate) return connections.ContainsKey(Name(name)); }
    public IQueue Connection(object? name = null)
    {
        lock (gate)
        {
            var key = Name(name); if (connections.TryGetValue(key, out var existing)) return existing;
            var settings = configuration.GetValueOrDefault(key) ?? (key == "null" ? new Dictionary<string, object?> { ["driver"] = "null" } : throw new InvalidOperationException($"The [{key}] queue connection has not been configured."));
            var driver = QueueOption.Required(settings["driver"]!);
            var factory = connectors.GetValueOrDefault(driver) ?? throw new InvalidOperationException($"No connector for [{driver}].");
            if (!resolving.Add(key)) throw new InvalidOperationException($"Recursive queue connection resolution: [{key}].");
            try { var queue = factory(services, settings) ?? throw new InvalidOperationException("The queue connector returned null."); if (queue is IQueueConnection contextual) contextual.ConnectionName = key; connections.Add(key, queue); return queue; }
            finally { resolving.Remove(key); }
        }
    }
    public void AddConnector(string driver, Func<IServiceProvider, IReadOnlyDictionary<string, object?>, IQueue> connector)
    { ArgumentException.ThrowIfNullOrWhiteSpace(driver); ArgumentNullException.ThrowIfNull(connector); lock (gate) connectors[driver] = connector; }
    public void CreatePayloadUsing(QueuePayloadHook? callback) => QueuePayloadHooks.Register(callback);
    public object? Push(object command, string? queue = null) => Connection().Push(command, queue);
    public object? Later(object delay, object command, string? queue = null) => Connection().Later(delay, command, queue);
    public void Bulk(IReadOnlyList<object> commands, string? queue = null) => Connection().Bulk(commands, queue);
    public void WhenJobRunsLongerThan(double milliseconds, Action<QueueJob, double> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        (events ?? throw new InvalidOperationException("Queue duration monitoring requires an EventDispatcher.")).Listen<Events.JobAttempted>(value => { if (value.Duration is { } duration && duration > milliseconds) handler(value.Job, duration); });
    }
    public void WhenJobRunsLongerThan(TimeSpan threshold, Action<QueueJob, double> handler) => WhenJobRunsLongerThan(threshold.TotalMilliseconds, handler);
    private string Name(object? name) { var value = QueueOption.Optional(name); return Arr.Truthy(value) ? value! : defaultConnection; }
}
