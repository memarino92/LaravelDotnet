using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringableTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stringable.json")));
        var eol = fixture.RootElement.GetProperty("phpEol").GetString()!;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText(), eol];
    }

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedStringableMethods(string source, string json, string encodedEol)
    {
        using var fixture = JsonDocument.Parse(json);
        var instances = new Dictionary<int, Stringable>();
        var referenceEol = Encoding.UTF8.GetString(Convert.FromBase64String(encodedEol));
        byte[] Bytes(JsonElement node, string field = "raw")
        {
            var raw = Convert.FromBase64String(node.GetProperty(field).GetString()!);
            return source == "testNewLine" ? Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(raw).Replace(referenceEol, Environment.NewLine, StringComparison.Ordinal)) : raw;
        }
        object? Decode(JsonElement node)
        {
            if (node.ValueKind == JsonValueKind.Null) return null;
            if (node.ValueKind is JsonValueKind.True or JsonValueKind.False) return node.GetBoolean();
            if (node.ValueKind == JsonValueKind.Number)
            {
                if (node.TryGetInt32(out var integer)) return integer;
                if (node.TryGetInt64(out var number)) return number;
                return node.GetDouble();
            }
            var type = node.GetProperty("type").GetString();
            if (type == "float") return node.GetProperty("value").GetDouble();
            if (type == "bytes")
            {
                var bytes = Bytes(node);
                try { return new UTF8Encoding(false, true).GetString(bytes); }
                catch (DecoderFallbackException) { return bytes; }
            }
            if (type == "stringable")
            {
                var id = node.GetProperty("id").GetInt32();
                if (!instances.TryGetValue(id, out var text)) instances[id] = text = new Stringable(Bytes(node));
                return text;
            }
            var entries = node.GetProperty("entries").EnumerateArray().ToDictionary(entry => entry.GetProperty("key").GetString()!, entry => Decode(entry.GetProperty("value")), StringComparer.Ordinal);
            if (type == "collection") return new Collection(entries);
            return entries.Keys.SequenceEqual(Enumerable.Range(0, entries.Count).Select(index => index.ToString(CultureInfo.InvariantCulture))) ? entries.Values.ToArray() : entries;
        }
        void Compare(JsonElement expected, object? actual)
        {
            if (expected.ValueKind == JsonValueKind.Null) { Assert.Null(actual); return; }
            if (expected.ValueKind is JsonValueKind.True or JsonValueKind.False) { Assert.Equal(expected.GetBoolean(), actual); return; }
            if (expected.ValueKind == JsonValueKind.Number) { Assert.Equal(expected.GetInt64(), Convert.ToInt64(actual, CultureInfo.InvariantCulture)); return; }
            var type = expected.GetProperty("type").GetString();
            if (type is "bytes" or "stringable")
            {
                var bytes = actual switch { Stringable text => text.ToBytes(), string text => Encoding.UTF8.GetBytes(text), byte[] raw => raw, byte value => new[] { value }, _ => throw new InvalidOperationException("Unexpected byte result.") };
                Assert.Equal(Bytes(expected), bytes);
                return;
            }
            var collection = Assert.IsType<Collection>(actual);
            var entries = expected.GetProperty("entries").EnumerateArray().ToArray();
            Assert.Equal(entries.Select(entry => entry.GetProperty("key").GetString()), collection.All().Keys);
            foreach (var entry in entries) Compare(entry.GetProperty("value"), collection.Get(entry.GetProperty("key").GetString()!));
        }
        foreach (var step in fixture.RootElement.GetProperty("events").EnumerateArray())
        {
            var id = step.GetProperty("id").GetInt32();
            if (step.GetProperty("op").GetString() == "new")
            {
                instances[id] = new Stringable(Decode(step.GetProperty("argument")));
                Assert.Equal(Bytes(step), instances[id].ToBytes());
                continue;
            }
            var receiver = instances[id];
            var method = step.GetProperty("method").GetString()!;
            var arguments = step.GetProperty("arguments").EnumerateArray().Select(argument => (argument.GetProperty("key").GetString()!, Decode(argument.GetProperty("value")))).ToArray();
            var actual = method is "__toString" or "toString" ? receiver.ToBytes() : Invoke(receiver, method, arguments);
            var result = step.GetProperty("result");
            Compare(result, actual);
            if (result.ValueKind == JsonValueKind.Object && result.GetProperty("type").GetString() == "stringable")
            {
                var resultId = result.GetProperty("id").GetInt32();
                if (resultId == id) Assert.Same(receiver, actual);
                instances[resultId] = Assert.IsAssignableFrom<Stringable>(actual);
            }
        }
    }

    private static object? Invoke(Stringable receiver, string name, (string Key, object? Value)[] arguments)
    {
        if (name.Equals("excerpt", StringComparison.OrdinalIgnoreCase) && arguments.Length > 1 && arguments[1].Value is Dictionary<string, object?> options)
            arguments = [("0", arguments[0].Value), ("1", options.GetValueOrDefault("radius", 100)), ("2", options.GetValueOrDefault("omission", "..."))];
        foreach (var declaration in typeof(Stringable).GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(method => method.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            var method = declaration;
            if (method.IsGenericMethodDefinition)
            {
                var first = arguments.FirstOrDefault().Value;
                var element = first?.GetType().GetInterfaces().FirstOrDefault(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GetGenericArguments()[0];
                if (element is null) continue;
                method = method.MakeGenericMethod(element);
            }
            object?[] bound;
            try
            {
                var parameters = method.GetParameters();
                bound = new object?[parameters.Length];
                for (var index = 0; index < parameters.Length; index++)
                {
                    var parameter = parameters[index];
                    var named = arguments.FirstOrDefault(argument => argument.Key == parameter.Name || argument.Key == "charlist" && parameter.Name == "characters" || argument.Key == "break" && parameter.Name == "lineBreak");
                    var supplied = named.Key is not null ? named : arguments.FirstOrDefault(argument => argument.Key == index.ToString(CultureInfo.InvariantCulture));
                    if (parameter.IsDefined(typeof(ParamArrayAttribute)))
                    {
                        var tail = arguments.Where(argument => int.TryParse(argument.Key, out var position) && position >= index).Select(argument => argument.Value).ToArray();
                        bound[index] = tail.Length == 1 && tail[0] is IEnumerable and not string ? ConvertArgument(tail[0], parameter.ParameterType) : ConvertArgument(tail, parameter.ParameterType);
                    }
                    else if (supplied.Key is not null) bound[index] = ConvertArgument(supplied.Value, parameter.ParameterType);
                    else if (parameter.HasDefaultValue) bound[index] = parameter.DefaultValue;
                    else throw new InvalidCastException("Missing typed argument.");
                }
            }
            catch (Exception error) when (error is InvalidCastException or FormatException or OverflowException or ArgumentException) { continue; }
            try { return method.Invoke(receiver, bound); }
            catch (TargetInvocationException error) when (error.InnerException is not null) { throw new InvalidOperationException($"Stringable.{name} failed.", error.InnerException); }
        }
        throw new InvalidOperationException($"No typed Stringable.{name} overload matched the source call.");
    }
    private static object? ConvertArgument(object? value, Type target)
    {
        if (value is null) return null;
        target = Nullable.GetUnderlyingType(target) ?? target;
        if (target == typeof(object) || target.IsInstanceOfType(value)) return value;
        if (target.IsEnum) return Enum.ToObject(target, value);
        if (target == typeof(Encoding)) return Encoding.GetEncoding((string)value);
        if (target == typeof(byte) && value is string single) return Encoding.UTF8.GetBytes(single).Single();
        if (target == typeof(IReadOnlyDictionary<string, string>) && value is IDictionary dictionary)
        {
            var result = new Dictionary<string, string>();
            foreach (DictionaryEntry entry in dictionary) result[(string)entry.Key] = (string)ConvertArgument(entry.Value, typeof(string))!;
            return result;
        }
        if (value is IEnumerable sequence && value is not string)
        {
            Type? element = target.IsArray ? target.GetElementType() : target.IsGenericType && target.GetGenericTypeDefinition() == typeof(IEnumerable<>) ? target.GetGenericArguments()[0] : null;
            if (element is null) throw new InvalidCastException("Cannot pass an iterable as a scalar.");
            var values = value is Collection rows ? rows.All().Values.Cast<object?>().ToArray() : sequence.Cast<object?>().ToArray();
            var array = Array.CreateInstance(element, values.Length);
            for (var index = 0; index < values.Length; index++) array.SetValue(ConvertArgument(values[index], element), index);
            return array;
        }
        return Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
    }

    private sealed class DerivedStringable(ReadOnlySpan<byte> value) : Stringable(value)
    {
        protected override Stringable New(ReadOnlySpan<byte> bytes) => new DerivedStringable(bytes);
    }
    [Fact]
    public void FluentOperationsKeepTheOriginalAndSubclassFactory()
    {
        var original = Str.Of(" LaravelPhpFramework ");
        Assert.Equal("laravel-php-framework", original.Trim().Kebab().ToString());
        Assert.Equal(" LaravelPhpFramework ", original.Value());
        var derived = new DerivedStringable("FOO"u8);
        Assert.Equal("foo", Assert.IsType<DerivedStringable>(derived.Lower()).Value());
        Assert.Equal("\"FOO\"", derived.ToJson());
        var options = new JsonSerializerOptions(); options.Converters.Add(new StringableJsonConverter());
        Assert.Equal("\"FOO\"", JsonSerializer.Serialize(derived, options));
        Assert.Equal("123", Str.Of(123).ToString());
        Assert.Equal("", Str.Of(null).ToString());
    }
    [Fact]
    public void RawBytesAndOffsetsRemainLossless()
    {
        var input = new byte[] { 0xff };
        var value = Str.Of(input);
        input[0] = 0;
        Assert.Equal(new byte[] { 0xff }, value.ToBase64().FromBase64(true).ToBytes());
        Assert.Throws<DecoderFallbackException>(() => value.ToString());
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(value));
        var original = Str.Of("abc");
        var appended = original.Append("d");
        original[0] = (byte)'X'; original[5] = (byte)'Z';
        Assert.Equal("Xbc  Z", original.Value()); Assert.Equal("abcd", appended.Value());
        Assert.True(original.OffsetExists(-1)); Assert.False(original.OffsetExists(-100));
        Assert.Equal((byte)'Z', original[-1]);
        Assert.Throws<NotSupportedException>(() => original.OffsetUnset(0));
    }
    [Fact]
    public void JsonAndExistingTraitsUseTheFacade()
    {
        Assert.Equal("\"foo\"", JsonSerializer.Serialize(Str.Of("foo")));
        Assert.Equal("[\"foo\"]", JsonSerializer.Serialize(new[] { Str.Of("foo") }));
        Assert.Equal("{\"title\":\"foo\"}", JsonSerializer.Serialize(new { title = Str.Of("foo") }));
        Assert.Equal("foo", JsonSerializer.Deserialize<Stringable>("\"foo\"")!.Value());
        var original = Str.Of("foo");
        Assert.Equal("FOO", original.When(true, (text, _) => text.Upper()).Value());
        Assert.Same(original, original.Tap(text => Assert.Equal("foo", text.Value())));
        Stringable.Macro("stringableLength", (MacroCallback)((context, _) => context.Target<Stringable>().Length()));
        try { Assert.Equal(3, original.InvokeMacro("stringableLength")); Assert.False(Str.HasMacro("stringableLength")); }
        finally { Stringable.FlushMacros(); }
        Assert.True(Str.Of("\t\0 ").IsBlank()); Assert.False(Str.Of("\u00a0").IsBlank());
        Assert.True(Str.StartsWith("prefix", new Collection(new[] { "pre" })));
        Assert.True(Str.EndsWith("suffix", new Collection(new[] { "fix" })));
    }
}
