using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class DeferredCallbackTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "deferred-callbacks.json")));
        return fixture.RootElement.GetProperty("cases").EnumerateArray().Select(item => new object[] { item.Clone() }).ToArray();
    }

    [Theory, MemberData(nameof(Cases))]
    public async Task PinnedNativeCollectionCases(JsonElement expected)
    {
        var trace = new List<string>(); var errors = new List<string>();
        var collection = new DeferredCallbackCollection(error => errors.Add(error.Message));
        DeferredCallback Add(string value, string? key = null, bool always = false) => collection.Defer(() => trace.Add(value), key, always);
        var name = expected.GetProperty("name").GetString();
        switch (name)
        {
            case "nested": collection.Defer(() => { trace.Add("first"); Add("nested"); }, "first"); Add("second"); break;
            case "duplicates": Add("old", "same"); Add("middle", "middle"); Add("new", "same"); break;
            case "renamed": Add("old", "same"); Add("new", "other").WithName("same"); break;
            case "forgotten": Add("removed", "same"); Add("kept", "other"); Add("removed-again", "same"); collection.Forget("same"); break;
            case "failure": collection.Defer((Action)(() => throw new InvalidOperationException("callback failed")), "error"); Add("after"); break;
            case "filtered":
                Add("discarded", "normal"); Add("always", "always").RunAlways();
                collection.Defer(() => { trace.Add("parent"); Add("nested-discarded"); Add("nested-always", "nested", true); }, "parent", true); break;
            case "numeric-names": Add("one", "1"); Add("zero-padded", "01"); Add("scientific", "1e0"); break;
            case "forget-during-invocation": collection.Defer(() => { trace.Add("first"); collection.Forget("first"); }, "first"); Add("second", "second"); Add("third", "third"); break;
            case "replace-during-invocation": collection.Defer(() => { trace.Add("first"); collection[1] = new DeferredCallback(() => trace.Add("replacement"), "replacement"); }, "first"); Add("second", "second"); break;
            case "predicate-error": Add("pending", "pending"); break;
            default: throw new InvalidOperationException(name);
        }
        Assert.Equal(expected.GetProperty("count").GetInt32(), collection.Count);
        if (name == "predicate-error")
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(async () => await collection.InvokeWhenAsync(_ => throw new InvalidOperationException("predicate failed")));
            errors.Add("propagated: " + error.Message);
        }
        else if (name == "filtered") await collection.InvokeWhenAsync(callback => callback.Always);
        else await collection.InvokeAsync();
        Assert.Equal(expected.GetProperty("trace").EnumerateArray().Select(item => item.GetString()), trace);
        Assert.Equal(expected.GetProperty("errors").EnumerateArray().Select(item => item.GetString()), errors);
        Assert.Equal(expected.GetProperty("remaining").GetInt32(), collection.Count);
    }

    [Fact]
    public async Task AsyncCallbacksAreAwaitedBeforeNestedCallbacksAndErrorsAreReported()
    {
        var trace = new List<string>(); var errors = new List<Exception>();
        var collection = new DeferredCallbackCollection(errors.Add);
        collection.Defer(async () => { await Task.Yield(); trace.Add("first"); collection.Defer(() => trace.Add("nested")); });
        collection.Defer(async () => { await Task.Yield(); throw new InvalidOperationException("async failure"); });
        collection.Defer(() => trace.Add("second"));
        await collection.InvokeAsync();
        Assert.Equal(new[] { "first", "second", "nested" }, trace);
        Assert.Equal("async failure", Assert.Single(errors).Message);
        Assert.Equal(0, collection.Count);
    }

    [Fact]
    public async Task CallbackIdentityCanBeRenamedReplacedAndRemoved()
    {
        var trace = new List<string>(); var collection = new DeferredCallbackCollection(_ => throw new InvalidOperationException());
        var first = collection.Defer(() => trace.Add("old"));
        var second = collection.Defer(() => trace.Add("second"));
        Assert.NotEqual(first.Name, second.Name);
        Assert.Same(first, collection.First);
        collection[0] = new DeferredCallback(() => trace.Add("replacement"), "replacement");
        Assert.True(collection.ContainsIndex(1)); Assert.False(collection.ContainsIndex(-1));
        collection.RemoveAt(1);
        await collection.InvokeAsync(); Assert.Equal(new[] { "replacement" }, trace);
    }

    [Fact]
    public async Task FatalAllocationAndReporterFailuresStopDrainingWithoutHidingTheFailure()
    {
        var reports = 0; var executed = false;
        var collection = new DeferredCallbackCollection(_ => reports++);
        var allocation = new OutOfMemoryException("synthetic allocation failure");
        collection.Defer((Action)(() => throw allocation));
        collection.Defer(() => executed = true);
        Assert.Same(allocation, await Assert.ThrowsAsync<OutOfMemoryException>(async () => await collection.InvokeAsync()));
        Assert.Equal(0, reports); Assert.False(executed); Assert.Equal(2, collection.Count);

        var reporting = new InvalidOperationException("reporter failed");
        var failingReporter = new DeferredCallbackCollection(_ => throw reporting);
        failingReporter.Defer((Action)(() => throw new ArgumentException("callback failed")));
        failingReporter.Defer(() => executed = true);
        Assert.Same(reporting, await Assert.ThrowsAsync<InvalidOperationException>(async () => await failingReporter.InvokeAsync()));
        Assert.False(executed); Assert.Equal(2, failingReporter.Count);
    }

    [Fact]
    public async Task NestedInvocationLeavesTheOwningDrainInControlAndFailureResetsTheGuard()
    {
        var trace = new List<string>(); var callbacks = new DeferredCallbackCollection(_ => { });
        callbacks.Defer(async () => { trace.Add("first"); callbacks.Defer(() => trace.Add("nested")); await callbacks.InvokeAsync(); trace.Add("returned"); });
        await callbacks.InvokeAsync(); Assert.Equal(new[] { "first", "returned", "nested" }, trace);
        callbacks.Defer(() => trace.Add("retried"));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await callbacks.InvokeWhenAsync(_ => throw new InvalidOperationException()));
        await callbacks.InvokeAsync(); Assert.Equal("retried", trace[^1]); Assert.Equal(0, callbacks.Count);
    }
}
