using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Queue;
using LaravelDotnet.Support;
using Xunit;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueueInteractionTests
{
    private static readonly TimeProvider Clock = new FixedClock();
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-interactions.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void InteractionsMatchPinnedLaravel(string source, string json)
    {
        using var document = JsonDocument.Parse(json);
        var steps = document.RootElement.GetProperty("events").EnumerateArray().ToArray();
        var command = new Command();
        if (steps[0].GetProperty("before").ValueKind != JsonValueKind.Null)
        {
            var initial = steps[0].GetProperty("before");
            command.Job = new FakeJob { AttemptCount = initial.GetProperty("attempts").GetInt32(), BackoffSchedule = Decode(initial.GetProperty("backoff")) };
        }
        foreach (var step in steps)
        {
            AssertState(step.GetProperty("before"), command.Job, source);
            var method = step.GetProperty("method").GetString();
            var args = step.GetProperty("arguments").EnumerateArray().Select(Decode).ToArray();
            object? result = null; Exception? error = null;
            try
            {
                switch (method)
                {
                    case "attempts": result = command.Attempts(); break;
                    case "delete": command.Delete(); break;
                    case "fail": command.Fail(args.Length > 0 ? args[0] : null); break;
                    case "release": if (args.Length == 0) command.Release(); else command.Release(args[0], Clock); break;
                    case "releaseUsingBackoff": command.ReleaseUsingBackoff(); break;
                    case "withFakeQueueInteractions": result = command.WithFakeQueueInteractions(); break;
                    case "assertDeleted": result = command.AssertDeleted(); break;
                    case "assertNotDeleted": result = command.AssertNotDeleted(); break;
                    case "assertFailed": result = command.AssertFailed(); break;
                    case "assertNotFailed": result = command.AssertNotFailed(); break;
                    case "assertFailedWith": result = command.AssertFailedWith(args[0]!); break;
                    case "assertReleased": result = command.AssertReleased(args.Length > 0 ? args[0] : null, Clock); break;
                    case "assertNotReleased": result = command.AssertNotReleased(); break;
                    default: throw new InvalidOperationException(method);
                }
            }
            catch (Exception failure) { error = failure; }
            var expectedError = step.GetProperty("error").GetString();
            var actualError = error switch { QueueInteractionAssertionException => "AssertionFailedError", ArgumentException => "InvalidArgumentException", InvalidOperationException => "RuntimeException", null => null, _ => error.GetType().Name };
            // PHP's message construction calls get_class(null) for a null fake failure.
            if (expectedError == "TypeError") Assert.IsType<QueueInteractionAssertionException>(error);
            else if (expectedError == "Error" && command.Job is FakeJob { ReleaseDelay: CalendarInterval })
            {
                // CLR intervals have a printable representation; PHP DateInterval does not.
                if (args[0] is CalendarInterval) { Assert.Null(error); Assert.Same(command, result); }
                else Assert.IsType<QueueInteractionAssertionException>(error);
            }
            else
            {
                Assert.Equal(expectedError, actualError);
                if (expectedError is "AssertionFailedError" or "RuntimeException") Assert.Equal(step.GetProperty("message").GetString(), error!.Message);
            }
            if (error is null && expectedError is null)
            {
                var observed = ReferenceEquals(result, command) ? "self" : result;
                Assert.Equal(JsonSerializer.Serialize(Decode(step.GetProperty("result"))), JsonSerializer.Serialize(observed));
            }
            AssertState(step.GetProperty("after"), command.Job, source);
        }
    }
    private static object? Decode(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind == JsonValueKind.String) return value.GetString();
        if (value.ValueKind == JsonValueKind.True) return true;
        if (value.ValueKind == JsonValueKind.False) return false;
        if (value.ValueKind == JsonValueKind.Number) return value.GetRawText().Contains('.') ? (object)value.GetDouble() : value.GetInt64();
        if (value.ValueKind == JsonValueKind.Array) return value.EnumerateArray().Select(Decode).ToArray();
        return value.GetProperty("type").GetString() switch
        {
            "exception" => Exception(value),
            "date" => DateTimeOffset.Parse(value.GetProperty("value").GetString()!, CultureInfo.InvariantCulture),
            "interval" => new CalendarInterval(Seconds: value.GetProperty("seconds").GetInt32()),
            _ => throw new InvalidOperationException(value.GetRawText()),
        };
    }
    private static Exception Exception(JsonElement value)
    {
        var message = value.GetProperty("message").GetString()!;
        return value.GetProperty("class").GetString() switch
        {
            "ManuallyFailedException" => new ManuallyFailedException(message),
            "RuntimeException" => new ReferenceRuntimeException(message, value.GetProperty("code").GetInt32()),
            _ => new Exception(message),
        };
    }
    private static void AssertState(JsonElement expected, QueueJob? job, string source)
    {
        if (expected.ValueKind == JsonValueKind.Null) { Assert.Null(job); return; }
        var fake = Assert.IsAssignableFrom<FakeJob>(job);
        var observed = JsonSerializer.SerializeToNode(new
        {
            fake = true, attempts = fake.Attempts, backoff = fake.Backoff, deleted = fake.IsDeleted, released = fake.IsReleased, failed = fake.HasFailed,
            delay = fake.ReleaseDelay is CalendarInterval interval ? (object)new { type = "interval", seconds = interval.Seconds } : fake.ReleaseDelay,
            error = fake.FailedWith is not { } failure ? null : new { type = "exception", @class = failure is ReferenceRuntimeException ? "RuntimeException" : failure.GetType().Name, message = failure.Message, code = failure is ReferenceRuntimeException runtime ? runtime.Code : 0 },
        });
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), observed), source + "\nExpected: " + expected + "\nActual: " + observed);
    }
    [Fact]
    public void FakeAssertionsAndSetJobRetainTheCommandAndException()
    {
        var command = new Command(); var job = new FakeJob();
        Assert.Same(command, command.SetJob(job)); Assert.Same(job, command.Job); Assert.Null(job.Queue);
        var error = new InvalidOperationException("work"); command.Fail(error);
        Assert.Same(error, job.FailedWith); Assert.False(job.IsDeleted);
        Assert.Same(command, command.AssertFailedWith(typeof(Exception)).AssertFailedWith(error));
        Assert.Throws<QueueInteractionAssertionException>(() => command.AssertFailedWith(new InvalidOperationException("other")));
        Assert.Throws<QueueInteractionAssertionException>(() => command.AssertFailedWith(typeof(ArgumentException)));
        command.WithFakeQueueInteractions().AssertNotDeleted().AssertNotFailed().AssertNotReleased();
        Assert.NotSame(job, command.Job); Assert.Equal(command.Job!.Id, command.Job.Id); Assert.True(Guid.TryParse(command.Job.Id, out _));
    }
    [Fact]
    public void LiveSyncHandlersCanUseInteractionsWithoutFaking()
    {
        using var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection().BuildServiceProvider();
        var events = new LaravelDotnet.Events.EventDispatcher(); QueueJob? seen = null;
        events.Listen<LaravelDotnet.Queue.Events.JobProcessed>(value => seen = value.Job);
        new SyncQueue(services, events: events).Push(new ReleasingCommand());
        Assert.NotNull(seen); Assert.True(seen.IsReleased); Assert.False(seen.IsDeleted);
        Assert.Throws<InvalidOperationException>(() => new Command().AssertNotFailed());
    }
    private sealed class ReleasingCommand : IShouldQueue, IInteractsWithQueue { public QueueJob? Job { get; set; } public void Handle() => this.ReleaseUsingBackoff(); }
    private sealed class Command : IInteractsWithQueue { public QueueJob? Job { get; set; } }
    private sealed class FixedClock : TimeProvider { public override DateTimeOffset GetUtcNow() => DateTimeOffset.Parse("2026-01-01T00:00:00.5000000+00:00", CultureInfo.InvariantCulture); }
    private sealed class ReferenceRuntimeException : Exception { internal int Code { get; } public ReferenceRuntimeException(string message, int code) : base(message) { Code = code; HResult = code; } }
}
