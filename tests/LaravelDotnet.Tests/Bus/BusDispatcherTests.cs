using System.Text.Json;
using System.Text.Json.Nodes;
using System.Reflection;
using LaravelDotnet.Bus;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public sealed class BusDispatcherTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "bus-dispatcher.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void DispatcherMatchesCompleteOriginalLaravelTests(string source, string json)
    {
        using var row = JsonDocument.Parse(json);
        var actual = new List<object?>();
        using var services = new ServiceCollection().AddSingleton(new BusInjectionStub()).AddSingleton(new CommandTrace(actual)).BuildServiceProvider();
        var recorder = new RecordingQueue(actual);
        BusDispatcher? bus = null;
        foreach (var step in row.RootElement.GetProperty("events").EnumerateArray())
        {
            switch (step.GetProperty("op").GetString())
            {
                case "new-bus":
                    var routes = new QueueRoutes();
                    if (step.GetProperty("routes").ValueKind == JsonValueKind.Object)
                        foreach (var route in step.GetProperty("routes").EnumerateObject()) routes.Set(CommandType(route.Name), route.Value[1].GetString(), route.Value[0].GetString());
                    if (step.GetProperty("forwards").ValueKind == JsonValueKind.Object)
                        foreach (var forward in step.GetProperty("forwards").EnumerateObject()) routes.Forward(forward.Name, forward.Value[1].GetString(), forward.Value[0].GetString());
                    var resolver = step.GetProperty("resolver").GetString();
                    bus = new BusDispatcher(services, resolver == "none" ? null : connection => { actual.Add(new { op = "resolve-queue", connection }); return resolver == "invalid" ? null : recorder; }, routes);
                    break;
                case "map":
                    foreach (var mapping in step.GetProperty("handlers").EnumerateObject()) bus!.Map(CommandType(mapping.Name), CommandType(mapping.Value.GetString()!));
                    break;
                case "dispatch": case "dispatchNow": case "dispatchSync":
                    var command = Command(step.GetProperty("job"));
                    object? handler = step.TryGetProperty("handler", out var handlerName) && handlerName.GetString() is { } name ? Activator.CreateInstance(CommandType(name), nonPublic: true) : null;
                    try
                    {
                        var result = step.GetProperty("op").GetString() switch { "dispatchNow" => bus!.DispatchNow(command, handler), "dispatchSync" => bus!.DispatchSync(command, handler), _ => bus!.Dispatch(command) };
                        actual.Add(new { op = "dispatch-result", result = result is StandAloneCommand ? (object)new { @class = result.GetType().Name } : result });
                    }
                    catch (InvalidOperationException error) { actual.Add(new { op = "dispatch-error", message = error.Message }); }
                    if (command is BusDispatcherBasicCommand basic) Assert.NotNull(basic.Injected);
                    break;
                case "pipe-through":
                    bus!.PipeThrough(step.GetProperty("mode").GetString() == "wrap" ? (value, next) => "before:" + next(value) + ":after" : (_, _) => "short");
                    break;
                case "dispatch-bulk": bus!.Bulk(step.GetProperty("jobs").EnumerateArray().Select(Command)); break;
            }
        }
        var expected = row.RootElement.GetProperty("events").EnumerateArray().Where(step => step.GetProperty("op").GetString() is "resolve-queue" or "push" or "later" or "bulk" or "dispatch-result" or "dispatch-error" or "handled").Select(step => JsonNode.Parse(step.GetRawText())).ToArray();
        var observed = JsonSerializer.SerializeToNode(actual)!.AsArray();
        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(expected), observed), source + "\nExpected: " + JsonSerializer.Serialize(expected) + "\nActual: " + observed);
    }
    private static Type CommandType(string name) => name == "ShouldQueue" ? typeof(IShouldQueue) : typeof(BusDispatcherTests).GetNestedType(name, BindingFlags.NonPublic) ?? throw new InvalidOperationException(name);
    private static object Command(JsonElement row)
    {
        var command = Activator.CreateInstance(CommandType(row.GetProperty("class").GetString()!), nonPublic: true)!;
        foreach (var name in new[] { "Connection", "Queue", "Delay" })
        {
            var property = command.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            if (property?.SetMethod is null) continue;
            var value = row.GetProperty(name.ToLowerInvariant());
            property.SetValue(command, value.ValueKind == JsonValueKind.Null ? null : name == "Delay" ? value.GetInt32() : value.GetString());
        }
        return command;
    }
    private static object Snapshot(object command) => new { @class = command.GetType().Name, connection = command.GetType().GetProperty("Connection")?.GetValue(command), queue = command.GetType().GetProperty("Queue")?.GetValue(command), delay = command.GetType().GetProperty("Delay")?.GetValue(command) };
    private sealed class RecordingQueue(List<object?> calls) : IQueue
    {
        public object? Push(object command, string? queue = null) { calls.Add(new { op = "push", jobs = new[] { Snapshot(command) }, queue, delay = (object?)null }); return "queued"; }
        public object? Later(object delay, object command, string? queue = null) { calls.Add(new { op = "later", jobs = new[] { Snapshot(command) }, queue, delay }); return "queued"; }
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) => calls.Add(new { op = "bulk", jobs = commands.Select(Snapshot).ToArray(), queue, delay = (object?)null });
    }
    private sealed class BusInjectionStub { }
    private sealed class BusDispatcherBasicCommand
    {
        public BusInjectionStub? Injected { get; private set; }
        public void Handle(BusInjectionStub injected) => Injected = injected;
    }
    private sealed class BusDispatcherTestCustomQueueCommand : IShouldQueue, ICustomQueueable
    {
        public object? Queue(IQueue queue, object command) { queue.Push(command); return null; }
    }
    private sealed class BusDispatcherTestSpecificQueueAndDelayCommand : Queueable, IShouldQueue
    { public BusDispatcherTestSpecificQueueAndDelayCommand() { Queue = "foo"; Delay = 10; } }
    private sealed class BusDispatcherTestSpecificQueueCommand : Queueable, IShouldQueue
    { public BusDispatcherTestSpecificQueueCommand() { Queue = "high"; } }
    [Connection("redis"), Queue("foo"), Delay(10)]
    private abstract class BusDispatcherTestParentCommandWithAttributes : Queueable, IShouldQueue { }
    private sealed class BusDispatcherTestQueueableChildCommand : BusDispatcherTestParentCommandWithAttributes { }
    private class BusDispatcherQueueable : Queueable, IShouldQueue { }
    private sealed class SelfHandlingQueueCommand : BusDispatcherQueueable { public string Handle() => "handled"; }
    private sealed class SelfHandlingMarkedCommand : IShouldQueue { public string Handle() => "handled"; }
    private sealed class CommandTrace(List<object?> calls) { public void Handled(string name) => calls.Add(new { op = "handled", job = name }); }
    private sealed class TracingCommand { public void Handle(CommandTrace trace) => trace.Handled(nameof(TracingCommand)); }
    [Queue("attribute")]
    private class AttributePropertyCommand : IShouldQueue
    { [System.ComponentModel.DefaultValue("default")] public string? Queue { get; set; } = "default"; }
    private sealed class AttributePropertyChildCommand : AttributePropertyCommand
    { [System.ComponentModel.DefaultValue("child")] public new string? Queue { get; set; } = "child"; }
    private sealed class StandAloneCommand { }
    private sealed class StandAloneHandler
    { public StandAloneHandler() { } public object Handle(StandAloneCommand command) => command; }
    private sealed class ShouldNotBeDispatched : Queueable, IShouldQueue
    { public void Handle() => throw new InvalidOperationException("This should not be run"); }
}
