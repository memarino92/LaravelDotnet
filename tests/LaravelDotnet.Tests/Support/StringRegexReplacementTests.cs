using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringRegexReplacementTests
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-regex-replacement.json")));
        var originalCalls = fixture.RootElement.GetProperty("originalCalls").GetInt32();
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
            yield return [$"{(index < originalCalls ? "testReplaceMatches" : "matrix")}:{index++}", row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void ReplacementAndCallbacksMatchThePinnedRuntime(string source, string json)
    {
        Assert.NotEmpty(source);
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var pattern = Decode(row.GetProperty("pattern"));
        var replacement = Decode(row.GetProperty("replacement"));
        var subject = row.GetProperty("subject");
        var expected = row.GetProperty("result");
        var callback = row.GetProperty("callback").GetBoolean();
        var calls = row.GetProperty("calls").EnumerateArray().ToArray();
        var limit = row.GetProperty("limit").GetInt32();
        var array = Kind(subject) == "array";
        var count = 0;
        object? InvokeCallback(object captures)
        {
            Assert.True(count < calls.Length, "A replacement callback ran more often than in PHP.");
            var call = calls[count++];
            Compare(call.GetProperty("captures"), captures);
            return Decode(call.GetProperty("result"));
        }
        object? Raw()
        {
            if (array)
            {
                var subjects = subject.GetProperty("entries").EnumerateArray().ToDictionary(entry => entry.GetProperty("key").GetString()!, entry => SubjectBytes(entry.GetProperty("value")), StringComparer.Ordinal);
                return callback ? Str.ReplaceMatchesManyUtf8(pattern, captures => InvokeCallback(captures), subjects, limit)
                    : Str.ReplaceMatchesManyUtf8(pattern, replacement, subjects, limit);
            }
            var bytes = SubjectBytes(subject);
            return callback ? Str.ReplaceMatchesUtf8(pattern, captures => InvokeCallback(captures), bytes, limit)
                : Str.ReplaceMatchesUtf8(pattern, replacement, bytes, limit);
        }
        object? Text()
        {
            object? value = array ? Decode(subject) : new Stringable(SubjectBytes(subject).AsSpan());
            return callback ? Str.ReplaceMatches(pattern, captures => InvokeCallback(captures), value, limit)
                : Str.ReplaceMatches(pattern, replacement, value, limit);
        }
        if (row.GetProperty("exception").ValueKind != JsonValueKind.Null)
        {
            Assert.ThrowsAny<ArgumentException>(() => Raw());
            Assert.ThrowsAny<ArgumentException>(() => Text());
            return;
        }
        Compare(expected, Raw());
        Assert.Equal(calls.Length, count);
        count = 0;
        if (AllUtf8(expected) && (!callback || calls.All(call => AllUtf8(call.GetProperty("captures")))))
        {
            Compare(expected, Text());
            Assert.Equal(calls.Length, count);
        }
        else Assert.Throws<DecoderFallbackException>(() => Text());
        if (!array)
        {
            count = 0;
            var original = new Stringable(SubjectBytes(subject).AsSpan());
            var transformed = callback ? original.ReplaceMatchesUtf8(pattern, captures => InvokeCallback(captures), limit)
                : original.ReplaceMatches(pattern, replacement, limit);
            Assert.Equal(calls.Length, count);
            Assert.NotSame(original, transformed);
            Assert.Equal(expected.ValueKind == JsonValueKind.Null ? [] : Convert.FromBase64String(expected.GetProperty("raw").GetString()!), transformed.ToBytes());
            Assert.Equal(SubjectBytes(subject), original.ToBytes());
        }
    }

    private static string? Kind(JsonElement value) => value.ValueKind == JsonValueKind.Object ? value.GetProperty("kind").GetString() : null;

    private static object? Decode(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False) return value.GetBoolean();
        if (value.ValueKind == JsonValueKind.Number) return value.GetInt64();
        if (Kind(value) == "float") return System.Buffers.Binary.BinaryPrimitives.ReadDoubleLittleEndian(Convert.FromBase64String(value.GetProperty("bits").GetString()!));
        if (Kind(value) == "bytes")
        {
            var bytes = Convert.FromBase64String(value.GetProperty("raw").GetString()!);
            try { return Utf8.GetString(bytes); }
            catch (DecoderFallbackException) { return bytes; }
        }
        return value.GetProperty("entries").EnumerateArray().ToDictionary(entry => entry.GetProperty("key").GetString()!, entry => Decode(entry.GetProperty("value")), StringComparer.Ordinal);
    }

    private static byte[] SubjectBytes(JsonElement value) => Kind(value) switch
    {
        "bytes" => Convert.FromBase64String(value.GetProperty("raw").GetString()!),
        "array" => "Array"u8.ToArray(),
        _ => throw new InvalidOperationException("Unexpected reference subject.")
    };

    private static bool AllUtf8(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) return true;
        if (Kind(value) == "array") return value.GetProperty("entries").EnumerateArray().All(entry => AllUtf8(entry.GetProperty("value")));
        try { _ = Utf8.GetString(Convert.FromBase64String(value.GetProperty("raw").GetString()!)); return true; }
        catch (DecoderFallbackException) { return false; }
    }

    private static void Compare(JsonElement expected, object? actual)
    {
        if (expected.ValueKind == JsonValueKind.Null) { Assert.Null(actual); return; }
        if (Kind(expected) == "bytes")
        {
            var bytes = actual switch { byte[] raw => raw, string text => Utf8.GetBytes(text), _ => throw new InvalidOperationException("Unexpected reference result type.") };
            Assert.Equal(Convert.FromBase64String(expected.GetProperty("raw").GetString()!), bytes);
            return;
        }
        var entries = expected.GetProperty("entries").EnumerateArray().ToArray();
        var values = Arr.IterableEntries(Assert.IsAssignableFrom<IEnumerable>(actual)).ToArray();
        Assert.Equal(entries.Select(entry => entry.GetProperty("key").GetString()), values.Select(entry => entry.Key));
        for (var index = 0; index < entries.Length; index++) Compare(entries[index].GetProperty("value"), values[index].Value);
    }

    [Fact]
    public void CallbacksKeepOwnedCapturesAndUseAnIndependentSubjectSnapshot()
    {
        var original = Str.Of("aa");
        IReadOnlyDictionary<string, byte[]>? retained = null;
        var count = 0;
        var result = original.ReplaceMatchesUtf8("/(?<letter>a)/", captures =>
        {
            retained ??= captures;
            original[0] = (byte)'X';
            captures["letter"][0] = (byte)'Z';
            Assert.Equal("a", Utf8.GetString(captures["1"]));
            count++;
            return captures["1"];
        });
        Assert.Equal(2, count);
        Assert.Equal("aa", result.Value());
        Assert.Equal("Xa", original.Value());
        Assert.Equal("a", Utf8.GetString(retained!["0"]));
        Assert.Equal("foo baZ baR", Str.ReplaceMatches("/ba(.)/", captures => "ba" + captures["1"].ToUpperInvariant(), "foo baz bar"));
        Assert.Equal("foo 246", Str.ReplaceMatches("/(\\d+)/", captures => long.Parse(captures["1"], CultureInfo.InvariantCulture) * 2, "foo 123"));
        var failure = new InvalidOperationException("callback failure");
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => Str.ReplaceMatches("/a/", _ => throw failure, "a")));
        var subjects = new Dictionary<string, byte[]> { ["first"] = "a"u8.ToArray(), ["last"] = "a"u8.ToArray() };
        var outputs = Str.ReplaceMatchesManyUtf8("/a/", captures =>
        {
            subjects["last"][0] = (byte)'X';
            return captures["0"];
        }, subjects);
        Assert.Equal("a", Utf8.GetString(outputs["last"]));
        var textSubjects = new Dictionary<string, object?> { ["first"] = "a"u8.ToArray(), ["last"] = "a"u8.ToArray() };
        var textOutputs = Assert.IsType<Dictionary<string, object?>>(Str.ReplaceMatches("/a/", captures =>
        {
            ((byte[])textSubjects["last"]!)[0] = (byte)'X';
            return captures["0"];
        }, textSubjects));
        Assert.Equal("a", textOutputs["last"]);
    }
}
