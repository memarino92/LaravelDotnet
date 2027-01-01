using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Queue;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public class PendingDispatchReferenceTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "pending-dispatch.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public void OriginalConfigurationAssertionsMatch(string source, string json)
    {
        using var root = new ServiceCollection().AddLaravelBus().BuildServiceProvider();
        var job = new Command(); var pending = new PendingDispatch(root, job); var assertions = new List<object?[]>();
        void Record(string kind, object? value) => assertions.Add([kind, value]);
        switch (source)
        {
            case "testOnConnection": pending.OnConnection("test-connection"); Record("same", job.Connection); break;
            case "testOnQueue": pending.OnQueue("test-queue"); Record("same", job.Queue); break;
            case "testAllOnConnection": pending.AllOnConnection("test-connection"); Record("same", job.Connection); Record("same", job.ChainConnection); break;
            case "testAllOnQueue": pending.AllOnQueue("test-queue"); Record("same", job.Queue); Record("same", job.ChainQueue); break;
            case "testDelay": pending.WithDelay(60); Record("same", job.Delay); break;
            case "testWithoutDelay": pending.WithDelay(60).WithoutDelay(); Record("same", job.Delay); break;
            case "testAfterCommit": pending.AfterCommit(); Record("true", job.AfterCommit); break;
            case "testBeforeCommit": pending.BeforeCommit(); Record("false", job.AfterCommit); break;
            case "testChain":
            case "testDynamicallyProxyMethods":
                if (source == "testChain") pending.Chain([new object()]); else { dynamic proxy = pending; proxy.AppendToChain(new object()); }
                Assert.Single(job.Chained); Assert.IsType<object>(job.Chained[0].Restore());
                Record("same", new[] { "O:8:\"stdClass\":0:{}" }); break;
            case "testAfterResponse": pending.AfterResponse(); Record("true", pending.AfterResponseEnabled); break;
            case "testGetJob": Assert.Same(job, pending.GetJob()); Record("same", new { type = "Illuminate\\Tests\\Bus\\PendingDispatchTestJob" }); break;
            case "testWhenMethodOfConditionableTraitWithTrue": pending.When(true, (value, _) => value.WithDelay(300)); Record("same", job.Delay); break;
            case "testWhenMethodOfConditionableTraitWithFalse": pending.When(false, (value, _) => value.WithDelay(300)); Record("null", job.Delay); break;
            case "testUnlessMethodOfConditionableTraitWithTrue": pending.Unless(true, (value, _) => value.WithDelay(300)); Record("null", job.Delay); break;
            case "testUnlessMethodOfConditionableTraitWithFalse": pending.Unless(false, (value, _) => value.WithDelay(300)); Record("same", job.Delay); break;
            default: throw new InvalidOperationException(source);
        }
        using var row = JsonDocument.Parse(json);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.RootElement.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(assertions)), JsonSerializer.Serialize(assertions));
    }
    private sealed class Command : Queueable { }
}
