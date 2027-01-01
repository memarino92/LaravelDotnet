using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Queue;
using LaravelDotnet.Support;
using Xunit;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueueRoutingOptionsTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-routing-options.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void RoutingAndOptionsMatchPinnedLaravel(string source, string json) => Replay(source, json, false);

    [Theory, MemberData(nameof(Cases))]
    public void ManagerRoutingRegistrationsMatchPinnedLaravel(string source, string json) => Replay(source, json, true);

    private static void Replay(string source, string json, bool managerRegistration)
    {
        using var document = JsonDocument.Parse(json);
        var instances = new Dictionary<int, QueueRoutes>();
        foreach (var step in document.RootElement.GetProperty("events").EnumerateArray())
        {
            var operation = step.GetProperty("op").GetString();
            if (operation == "new-routes") { instances[step.GetProperty("id").GetInt32()] = new(); continue; }
            if (operation is "queue-attribute" or "connection-attribute")
            {
                var value = Decode(step.GetProperty("value"));
                string AttributeValue() => operation == "queue-attribute" ? new QueueAttribute(value!).Queue : new ConnectionAttribute(value!).Connection;
                if (step.TryGetProperty("error", out _)) Assert.ThrowsAny<ArgumentException>(() => AttributeValue());
                else Assert.Equal(step.GetProperty("result").GetString(), AttributeValue());
                continue;
            }
            var routes = instances[step.GetProperty("id").GetInt32()];
            using var routeServices = managerRegistration ? new ServiceCollection().AddSingleton(routes).BuildServiceProvider() : null;
            var manager = routeServices is null ? null : new QueueManager(routeServices);
            var args = step.GetProperty("arguments").EnumerateArray().Select(Decode).ToArray();
            var method = step.GetProperty("method").GetString();
            object? actual;
            switch (method)
            {
                case "set":
                    if (args[0] is Dictionary<string, object?> registrations)
                    {
                        var mapped = registrations.ToDictionary(pair => ResolveType(pair.Key), pair => pair.Value is Dictionary<string, object?> values ? (object?)values.Values.ToArray() : pair.Value);
                        if (manager is null) routes.Set(mapped); else manager.Route(mapped);
                    }
                    else if (manager is null) routes.Set(ResolveType((string)args[0]!), args[1], args[2]);
                    else manager.Route(ResolveType((string)args[0]!), args[1], args[2]);
                    actual = null; break;
                case "forward":
                    if (args[0] is Dictionary<string, object?> forwards) { if (manager is null) routes.Forward(forwards, args[2]); else manager.Forward(forwards, args[2]); }
                    else if (manager is null) routes.Forward(args[0]!, args[1], args[2]);
                    else manager.Forward(args[0]!, args[1], args[2]);
                    actual = null; break;
                case "all":
                    var expected = (Dictionary<string, object?>)Decode(step.GetProperty("result"))!;
                    Assert.Equal(expected.Select(pair => ResolveType(pair.Key)), routes.All().Keys);
                    foreach (var (key, value) in expected) Assert.Equal(Route(value), routes.All()[ResolveType(key)]);
                    continue;
                case "getQueue": actual = routes.GetQueue(args[0]!); break;
                case "getConnection": actual = routes.GetConnection(args[0]!); break;
                case "getRoute": Assert.Equal(Route(Decode(step.GetProperty("result"))), routes.GetRoute(args[0]!)); continue;
                case "forwardedQueue": actual = routes.ForwardedQueue((string)args[0]!, (string?)args[1]); break;
                default: throw new InvalidOperationException(method);
            }
            Assert.True(Equals(Decode(step.GetProperty("result")), actual), source + ": " + method);
        }
    }
    private static QueueRoute? Route(object? value) => value switch
    {
        null => null,
        string queue => new(null, queue),
        Dictionary<string, object?> pair => new((string?)pair["0"], (string?)pair["1"]),
        _ => throw new InvalidOperationException(),
    };
    private static Type ResolveType(string name) => name.EndsWith("ObservedQueueRoutes", StringComparison.Ordinal) ? typeof(QueueRoutes) :
        typeof(QueueRoutingOptionsTests).GetNestedType(name.Split('\\')[^1], BindingFlags.NonPublic)!;
    private static object? Decode(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind == JsonValueKind.True) return true;
        if (value.ValueKind == JsonValueKind.False) return false;
        if (value.ValueKind == JsonValueKind.String) return value.GetString();
        if (value.ValueKind == JsonValueKind.Number) return value.GetRawText().IndexOfAny(['.', 'e', 'E']) < 0 && value.TryGetInt64(out var integer) ? (object)integer : value.GetDouble();
        switch (value.GetProperty("type").GetString())
        {
            case "bytes": return Encoding.UTF8.GetString(Convert.FromBase64String(value.GetProperty("raw").GetString()!));
            case "stringable": return Str.Of(Encoding.UTF8.GetString(Convert.FromBase64String(value.GetProperty("raw").GetString()!)));
            case "enum": return Enum.Parse(ResolveType(value.GetProperty("class").GetString()!), value.GetProperty("name").GetString()!);
            case "array": return value.GetProperty("entries").EnumerateArray().ToDictionary(item => item.GetProperty("key").GetString()!, item => Decode(item.GetProperty("value")));
            case "queue-object":
                var name = value.GetProperty("class").GetString()!;
                if (name == "stdClass") return new object();
                var command = Activator.CreateInstance(ResolveType(name), nonPublic: true)!;
                if (command is Queueable options) { options.OnQueue(Decode(value.GetProperty("queue"))); options.OnConnection(Decode(value.GetProperty("connection"))); }
                return command;
            default: throw new InvalidOperationException(value.GetRawText());
        }
    }
    [Fact]
    public void EnumConstantsWorkInAttributesAndFluentOptions()
    {
        Assert.Equal("payments", typeof(EnumJob).GetCustomAttribute<QueueAttribute>()!.Queue);
        Assert.Equal("redis", typeof(EnumJob).GetCustomAttribute<ConnectionAttribute>()!.Connection);
        var job = new SomeJob(); job.OnQueue(QueueName.payments).OnConnection(ConnectionName.redis);
        Assert.Equal("payments", job.Queue); Assert.Equal("redis", job.Connection);
        job.OnQueue(null).OnConnection(null); Assert.Null(job.Queue); Assert.Null(job.Connection);
    }
    [Fact]
    public void BulkRegistrationSnapshotsValuesAndRetainsPrecedence()
    {
        var pair = new object?[] { "redis", "jobs" };
        var routes = new QueueRoutes().Set(new Dictionary<Type, object?> { [typeof(CustomTrait)] = pair, [typeof(SomeJob)] = new QueueRoute(null, "exact") });
        pair[1] = "mutated";
        Assert.Equal("exact", routes.GetQueue(new SomeJob()));
        Assert.Equal(new QueueRoute("redis", "jobs"), routes.All()[typeof(CustomTrait)]);
        var copy = routes.All(); copy.Clear(); Assert.Equal(2, routes.All().Count);
        routes.Forward("reports", "audit", "cloud").Set<AttributeForwardedJob>("explicit");
        Assert.Null(routes.GetConnection(new AttributeForwardedJob()));
    }
    [Fact]
    public void EnumValuedJobMembersParticipateInForwarding()
    {
        var routes = new QueueRoutes().Forward(QueueName.payments, "settlements", ConnectionName.redis);
        Assert.Equal("redis", routes.GetConnection(new EnumMemberJob()));
    }
    private sealed class EnumMemberJob { public QueueName Queue => QueueName.payments; }
    private interface CustomTrait { }
    private interface PaymentContract { }
    private sealed class Payment : PaymentContract { }
    private class BaseNotification : Queueable { }
    private sealed class FinanceNotification : BaseNotification { }
    private sealed class SomeJob : Queueable, CustomTrait { }
    [Queue("reports")] private sealed class AttributeForwardedJob : Queueable { }
    [Queue(QueueName.payments), Connection(ConnectionName.redis)] private sealed class EnumJob : Queueable { }
    private enum QueueName { [JsonStringEnumMemberName("payments")] payments }
    private enum ConnectionName { [JsonStringEnumMemberName("redis")] redis }
    private enum NumericQueue { Zero, One }
    private enum QueueAttributeBackedEnum { [JsonStringEnumMemberName("default")] DEFAULT, [JsonStringEnumMemberName("high")] HIGH }
    private enum QueueAttributeUnitEnum { [JsonStringEnumMemberName("High")] High, [JsonStringEnumMemberName("Default")] Default }
    private enum ConnectionAttributeBackedEnum { [JsonStringEnumMemberName("redis")] REDIS, [JsonStringEnumMemberName("sqs")] SQS }
    private enum ConnectionAttributeUnitEnum { [JsonStringEnumMemberName("Redis")] Redis, [JsonStringEnumMemberName("Sqs")] Sqs }
}
