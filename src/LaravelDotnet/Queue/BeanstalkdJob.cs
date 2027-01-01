using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Events;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public sealed class BeanstalkdJob : QueueJob
{
    private readonly BeanstalkdQueue transport;
    private readonly BeanstalkdMessage message;
    private readonly string queue;
    private IServiceProvider? executionServices;
    internal BeanstalkdJob(BeanstalkdQueue transport, BeanstalkdMessage message, string queue, string? connection, EventDispatcher? events)
        : base(new(), message.Body, connection, _ => { }, value => events?.DispatchEvent(value))
    { this.transport = transport; this.message = message; this.queue = queue; }
    public override string Id => message.Id;
    public override string Queue => queue;
    public override string RawBody => message.Body;
    public override int Attempts => transport.WithClient(value => value.StatsJob(message).Reserves);
    public IBeanstalkdClient GetClient() => transport.GetClient();
    public BeanstalkdMessage GetMessage() => message;
    public override Dictionary<string, object?> Payload
    {
        get { using var json = JsonDocument.Parse(RawBody); return json.RootElement.ValueKind == JsonValueKind.Object ? json.RootElement.EnumerateObject().ToDictionary(property => property.Name, property => Read(property.Value), StringComparer.Ordinal) : new(); }
    }
    private static object? Read(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.TryGetInt64(out var number) ? (object)number : value.GetDouble(), JsonValueKind.Array => value.EnumerateArray().Select(Read).ToArray(),
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(field => field.Name, field => Read(field.Value), StringComparer.Ordinal), _ => null
    };
    public override void Delete() { base.Delete(); transport.WithClient(value => value.Delete(message)); }
    public override void Release(object? delay)
    {
        base.Release(delay); transport.WithClient(value => value.Release(message, BeanstalkdQueue.DefaultPriority, delay is null ? 0 : Convert.ToInt64(delay, CultureInfo.InvariantCulture)));
    }
    public void Bury() { base.Release(0); transport.WithClient(value => value.Bury(message)); }
    private bool IsObjectCommand => Payload.GetValueOrDefault("job") is "LaravelDotnet.Queue.Command" or "LaravelDotnet.Queue.CallQueuedHandler@CallAsync";
    internal override void PrepareForExecution(IServiceProvider services) => executionServices = services;
    public override ValueTask FireAsync(IServiceProvider services)
    {
        executionServices = services;
        return IsObjectCommand ? new CallQueuedHandler(services).CallAsync(this, transport.RestoreCommand(this, services)) : services.GetRequiredService<QueueHandlerRegistry>().FireAsync(this, services);
    }
    protected override void OnFailed(Exception? error)
    {
        if ((executionServices ?? transport.Services) is not { } provider) return;
        var result = IsObjectCommand ? new CallQueuedHandler(provider).FailedAsync(transport.RestoreCommand(this, provider), error, this)
            : provider.GetRequiredService<QueueHandlerRegistry>().FailedAsync(this, error, provider);
        result.AsTask().GetAwaiter().GetResult();
    }
}
