using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Encryption;
using LaravelDotnet.Support;
using Xunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LaravelDotnet.Tests.Bus;

public sealed class BatchJsonReferenceTests
{
    private static readonly DateTimeOffset Created = DateTimeOffset.Parse("2026-01-31T12:00:00.123456+05:45", CultureInfo.InvariantCulture);
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "batch-json.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void BatchJsonMatchesNativeLaravel(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement; var options = new Dictionary<string, object?>();
        if (source == "batch-json-values") foreach (var pair in (PhpValueArray)Read(row.GetProperty("options"))!) options[Convert.ToString(pair.Key, CultureInfo.InvariantCulture)!] = pair.Value;
        else if (source == "recursive-json") { var cycle = new PhpValueArray(); cycle["self"] = cycle; options["cycle"] = cycle; }
        else if (source == "resource-json") options["resource"] = new MemoryStream();
        var status = row.TryGetProperty("status", out var flag) ? flag.GetString() : "active";
        var batch = new BatchFake("json", "batch", 3, 2, 1, ["failed-secret"], options, Created, status == "cancelled" ? Created.AddHours(1) : null, status == "finished" ? Created.AddHours(2) : null);
        if (source == "fake-json-state") { batch.Add("added-secret"); batch.Delete(); }
        try
        {
            if (row.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null) Assert.Throws<JsonException>(() => JsonSerializer.Serialize(batch));
            else
            {
                var encoded = JsonSerializer.Serialize(batch); Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("output").GetRawText()), JsonNode.Parse(encoded)), encoded);
                Assert.True(JsonNode.DeepEquals(JsonNode.Parse(encoded), JsonSerializer.SerializeToNode(batch.JsonSerialize()))); Assert.DoesNotContain("failed-secret", encoded); Assert.DoesNotContain("added-secret", encoded);
            }
        }
        finally { if (options.GetValueOrDefault("resource") is IDisposable resource) resource.Dispose(); }
    }
    [Fact]
    public void NamedAndManagedCallbacksExportDataWithoutExposingCapturedState()
    {
        var callback = BatchCallback.Named("finished"); var codec = new PhpBatchOptionsSerializer(); var options = codec.Deserialize(codec.Serialize(new Dictionary<string, object?> { ["then"] = new Delegate[] { callback } }));
        var batch = new Batch("batch", options: options, createdAt: Created); using var parsed = JsonDocument.Parse(JsonSerializer.Serialize(batch)); Assert.Equal("finished", parsed.RootElement.GetProperty("options").GetProperty("then")[0].GetString());
        var holder = new CallbackState { Secret = "private-capture" }; var managed = new Batch("managed", options: new Dictionary<string, object?> { ["finally"] = new Delegate[] { (Action)holder.Handle } }, createdAt: Created);
        var serialized = JsonSerializer.Serialize(managed); Assert.DoesNotContain("private-capture", serialized); Assert.Equal(0, holder.Calls); using var decoded = JsonDocument.Parse(serialized); Assert.Empty(decoded.RootElement.GetProperty("options").GetProperty("finally")[0].EnumerateObject());
    }
    [Fact]
    public void OptionsCanContainNativeRepresentationsAndValidUtf8Bytes()
    {
        var envelope = new PhpObject("State"); envelope.Properties["visible"] = "ok"; envelope.Properties["\0State\0hidden"] = "hidden-secret";
        var batch = new Batch("batch", options: new Dictionary<string, object?> { ["object"] = envelope, ["text"] = Encoding.UTF8.GetBytes("é"), ["value"] = new JsonValue(), ["array"] = new ArrayValue() }, createdAt: Created);
        using var parsed = JsonDocument.Parse(JsonSerializer.Serialize(batch)); var options = parsed.RootElement.GetProperty("options"); Assert.Equal("ok", options.GetProperty("object").GetProperty("visible").GetString()); Assert.DoesNotContain("hidden-secret", parsed.RootElement.GetRawText()); Assert.Equal("é", options.GetProperty("text").GetString()); Assert.Equal("value", options.GetProperty("value").GetString()); Assert.Equal(42, options.GetProperty("array")[0].GetInt32());
    }
    [Fact]
    public void MetadataCyclesDepthAndInvalidUnicodeFailWithoutTraversingRuntimeServices()
    {
        var batch = new Batch("batch", createdAt: Created); batch.Options["self"] = batch.Options; Assert.Throws<JsonException>(() => JsonSerializer.Serialize(batch));
        batch.Options.Clear(); batch.Options["self"] = batch; Assert.Throws<JsonException>(() => JsonSerializer.Serialize(batch));
        batch.Options.Clear(); batch.Options["invalid"] = "\ud800"; Assert.Throws<JsonException>(() => JsonSerializer.Serialize(batch));
        batch.Options.Clear(); batch.Options["then"] = new Delegate[] { BatchCallback.Named("\ud800") }; Assert.Throws<JsonException>(() => JsonSerializer.Serialize(batch));
        batch.Options.Clear(); batch.Options["nested"] = new object?[] { new object?[] { 1 } }; Assert.Throws<JsonException>(() => JsonSerializer.Serialize(batch, new JsonSerializerOptions { MaxDepth = 2 }));
        Assert.Contains("nested", JsonSerializer.Serialize(batch, new JsonSerializerOptions { MaxDepth = 32, WriteIndented = true }));
        Assert.Throws<NotSupportedException>(() => JsonSerializer.Deserialize<Batch>("{}"));
    }
    [Fact]
    public void BatchServicesConfigureBothHttpAndMvcJsonForDerivedBatchTypes()
    {
        using var services = new ServiceCollection().AddLaravelBatches().AddLaravelBatches().BuildServiceProvider(); var batch = new ApplicationBatch();
        var http = services.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;
        var mvc = services.GetRequiredService<IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>().Value.JsonSerializerOptions;
        foreach (var options in new[] { http, mvc })
        {
            Assert.Single(options.Converters, converter => converter is BatchJsonConverter); using var parsed = JsonDocument.Parse(JsonSerializer.Serialize(batch, options));
            Assert.Equal("application", parsed.RootElement.GetProperty("id").GetString()); Assert.False(parsed.RootElement.TryGetProperty("PrivateState", out _));
        }
    }
    private sealed class ApplicationBatch() : Batch("application", createdAt: Created) { public string PrivateState => "not-batch-metadata"; }
    private static object? Read(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) return value.ValueKind switch { JsonValueKind.Null => null, JsonValueKind.String => value.GetString(), JsonValueKind.Number => value.GetInt64(), JsonValueKind.True => true, JsonValueKind.False => false, _ => throw new InvalidOperationException() };
        switch (value.GetProperty("type").GetString())
        {
            case "array": var array = new PhpValueArray(); foreach (var pair in value.GetProperty("entries").EnumerateArray()) array[Read(pair.GetProperty("key"))!] = Read(pair.GetProperty("value")); return array;
            case "object": var obj = new PhpObject("stdClass"); foreach (var pair in value.GetProperty("entries").EnumerateArray()) obj.Properties[Read(pair.GetProperty("key"))!] = Read(pair.GetProperty("value")); return obj;
            case "closure": return (Action)(() => throw new Exception("callback invoked"));
            case "date": return DateTimeOffset.Parse(value.GetProperty("value").GetString()!, CultureInfo.InvariantCulture);
            case "bytes": return Convert.FromBase64String(value.GetProperty("value").GetString()!);
            case "nonfinite": return value.GetProperty("value").GetString() switch { "NAN" => double.NaN, "INF" => double.PositiveInfinity, _ => double.NegativeInfinity };
            default: throw new InvalidOperationException();
        }
    }
    private sealed class CallbackState { public string Secret { get; set; } = ""; public int Calls; public void Handle() => Calls++; }
    private sealed class JsonValue : IJsonSerializable { public object JsonSerialize() => "value"; }
    private sealed class ArrayValue : IArrayable { public object ToArrayValue() => new object?[] { 42 }; }
}
