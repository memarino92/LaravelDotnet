using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueuePayloadEncodingTests
{
    public static IEnumerable<object[]> NativeFailures()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "database-queue-unit.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
            if (row.GetProperty("exception").ValueKind != JsonValueKind.Null) yield return [row.GetProperty("source").GetString()!, row.GetProperty("exception").GetProperty("class").GetString()!.Split('\\')[^1]];
    }
    [Theory, MemberData(nameof(NativeFailures))]
    public void NativeMalformedObjectAndArrayFailureCategoriesReplay(string source, string exceptionType)
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open();
        var codec = new RegisteredQueueCommandCodec().RegisterJson<Command>("command").RegisterJson<string[]>("array");
        var queue = new DatabaseQueue(database, codec: codec); queue.CreateRepository();
        // PHP's invalid UTF-8 bytes become malformed UTF-16 in the CLR text model, not a lossy byte decode.
        object command = source switch
        {
            "testFailureToCreatePayloadFromObject" => new Command { Value = "\uD800(" },
            "testFailureToCreatePayloadFromArray" => new[] { "\uD800(" },
            _ => throw new InvalidOperationException(source)
        };
        var error = Assert.Throws<InvalidPayloadException>(() => queue.PushCommand(command, "queue-name"));
        Assert.Equal(exceptionType, error.GetType().Name); Assert.Contains("queue-name", error.Message); Assert.Equal(0, queue.Size("queue-name"));
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MalformedTextInObjectOrArrayFailsBeforeDatabasePublication(bool highSurrogate)
    {
        var malformed = highSurrogate ? "\uD800(" : "\uDC00";
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open();
        var codec = new RegisteredQueueCommandCodec().RegisterJson<Command>("command").RegisterJson<string[]>("array");
        var queue = new DatabaseQueue(database, codec: codec); queue.CreateRepository();
        foreach (var command in new object[] { new Command { Value = malformed }, new[] { malformed } })
        {
            var error = Assert.Throws<InvalidPayloadException>(() => queue.PushCommand(command, "queue-name"));
            Assert.IsAssignableFrom<ArgumentException>(error); Assert.Contains("queue-name", error.Message); Assert.NotNull(error.Value); Assert.NotNull(error.InnerException);
            Assert.Equal(0, queue.Size("queue-name"));
        }
    }
    [Fact]
    public void HandlerDataAndDictionaryKeysAreCheckedAndValidPairsRoundTrip()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open(); var queue = new DatabaseQueue(database); queue.CreateRepository();
        Assert.Throws<InvalidPayloadException>(() => queue.Push("handler", new[] { "\uD800" }));
        Assert.Throws<InvalidPayloadException>(() => queue.Push("handler", new Dictionary<string, object?> { ["\uD800"] = 1 }));
        const string text = "日本語 😀"; queue.Push("handler", new[] { text });
        var job = Assert.IsType<DatabaseJob>(queue.Pop()); Assert.Equal(text, Assert.Single(Assert.IsType<object?[]>(job.Payload["data"]))); job.Delete();
    }
    [Fact]
    public void ExplicitStringConverterRemainsApplicationOwned()
    {
        var options = new JsonSerializerOptions(); options.Converters.Add(new SanitizingConverter());
        var codec = new RegisteredQueueCommandCodec().RegisterJson<Command>("custom", options);
        var restored = Assert.IsType<Command>(codec.Capture(new Command { Value = "\uD800" }).Restore()); Assert.Equal("sanitized", restored.Value);
    }
    [Fact]
    public void SyncRejectsMalformedCommandBeforeExecutionAndCodecMetadataIsValidated()
    {
        using var services = new ServiceCollection().AddLaravelQueues().BuildServiceProvider(); using var scope = services.CreateScope();
        var sync = new SyncQueue(scope.ServiceProvider, serializer: new RegisteredQueueCommandCodec().RegisterJson<Command>("sync-command"));
        Assert.Throws<InvalidPayloadException>(() => sync.Push(new Command { Value = "\uD800" }, "sync-test"));
        var codec = new RegisteredQueueCommandCodec().RegisterJson<Command>("\uD800");
        Assert.Throws<System.Text.EncoderFallbackException>(() => codec.Capture(new Command { Value = "valid" }));
    }
    [Fact]
    public void ManagedSnapshotPreservesRawUtf16ThroughItsLosslessEnvelope()
    {
        var original = new Command { Value = "\uD800" }; var snapshot = new QueueCommandSerializer().Capture(original);
        Assert.Equal(original.Value, Assert.IsType<Command>(snapshot.Restore()).Value);
        using var body = JsonDocument.Parse(snapshot.Body); Assert.Equal(JsonValueKind.Object, body.RootElement.ValueKind);
    }
    [Fact]
    public void RawSubmissionDoesNotApplyGeneratedPayloadValidation()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open(); var queue = new DatabaseQueue(database); queue.CreateRepository();
        const string raw = "not-json"; queue.PushRaw(raw); Assert.Equal(raw, queue.Pop()!.RawBody);
    }
    public sealed class Command { public string Value { get; set; } = ""; }
    private sealed class SanitizingConverter : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetString();
        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue("sanitized");
    }
}
