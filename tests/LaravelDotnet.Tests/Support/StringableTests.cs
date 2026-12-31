using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Encryption;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringableTests
{
    public static IEnumerable<object[]> ScalarConversions()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stringable.json")));
        foreach (var row in fixture.RootElement.GetProperty("scalarConversions").EnumerateArray())
            yield return [row.GetProperty("kind").GetString()!, row.GetProperty("raw").GetString()!, row.GetProperty("base").GetInt32(), row.GetProperty("result").GetString()!];
    }

    [Theory]
    [MemberData(nameof(ScalarConversions))]
    public void ScalarConversionsMatchThePinnedRuntime(string kind, string raw, int numberBase, string expected)
    {
        var bytes = Convert.FromBase64String(raw);
        var text = new Stringable(bytes.AsSpan());
        switch (kind)
        {
            case "integer": Assert.Equal(long.Parse(expected, CultureInfo.InvariantCulture), text.ToInteger(numberBase)); break;
            case "float": Assert.Equal(System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(Convert.FromBase64String(expected)), BitConverter.DoubleToInt64Bits(text.ToFloat())); break;
            case "boolean": Assert.Equal(expected == "true", text.ToBoolean()); break;
            default: throw new InvalidOperationException("Unknown conversion.");
        }
        Assert.Equal(bytes, text.ToBytes());
    }

    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stringable.json")));
        var eol = fixture.RootElement.GetProperty("phpEol").GetString()!;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText(), eol, fixture.RootElement.GetProperty("phpPathStyle").GetString()!];
    }

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedStringableMethods(string source, string json, string encodedEol, string pathStyle)
    {
        using var fixture = JsonDocument.Parse(json);
        var instances = new Dictionary<int, Stringable>();
        var callbackChecks = new List<Action>();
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
            if (type == "callback")
            {
                var invocations = node.GetProperty("invocations").EnumerateArray().ToArray();
                var count = 0;
                callbackChecks.Add(() => Assert.Equal(invocations.Length, count));
                return new ReferenceCallback(values =>
                {
                    Assert.True(count < invocations.Length, "A callback ran more often than in Laravel.");
                    var invocation = invocations[count++];
                    var arguments = invocation.GetProperty("arguments").EnumerateArray().ToArray();
                    Assert.Equal(arguments.Length, values.Length);
                    for (var index = 0; index < arguments.Length; index++)
                    {
                        Compare(arguments[index], values[index]);
                        if (arguments[index].ValueKind == JsonValueKind.Object && arguments[index].GetProperty("type").GetString() == "stringable")
                            Assert.Same(instances[arguments[index].GetProperty("id").GetInt32()], values[index]);
                    }
                    Replay(invocation.GetProperty("events"));
                    return Decode(invocation.GetProperty("result"));
                });
            }
            if (type == "markdown-extension")
            {
                var extension = new RecordingMarkdownExtension();
                callbackChecks.Add(() => { Assert.Equal(node.GetProperty("configured").GetBoolean(), extension.Configured); Assert.Equal(1, extension.ParserCalls); Assert.Equal(1, extension.RendererCalls); });
                return extension;
            }
            if (type == "float") return System.Buffers.Binary.BinaryPrimitives.ReadDoubleLittleEndian(Convert.FromBase64String(node.GetProperty("bits").GetString()!));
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
            if (actual is System.Runtime.CompilerServices.ITuple tuple) actual = Enumerable.Range(0, tuple.Length).Select(index => tuple[index]).ToArray();
            if (type == "float") { Assert.Equal(System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(Convert.FromBase64String(expected.GetProperty("bits").GetString()!)), BitConverter.DoubleToInt64Bits(Assert.IsType<double>(actual))); return; }
            if (type is "bytes" or "stringable")
            {
                var bytes = actual switch { Stringable text => text.ToBytes(), IHtmlable html => Encoding.UTF8.GetBytes(html.ToHtml() ?? ""), string text => Encoding.UTF8.GetBytes(text), byte[] raw => raw, byte value => new[] { value }, _ => throw new InvalidOperationException("Unexpected byte result.") };
                Assert.Equal(Bytes(expected), bytes);
                return;
            }
            var entries = expected.GetProperty("entries").EnumerateArray().ToArray();
            if (type == "collection") Assert.IsType<Collection>(actual);
            var items = Arr.IterableEntries(Assert.IsAssignableFrom<IEnumerable>(actual)).ToArray();
            Assert.Equal(entries.Select(entry => entry.GetProperty("key").GetString()), items.Select(entry => Str.StringValue(entry.Key)));
            for (var index = 0; index < entries.Length; index++) Compare(entries[index].GetProperty("value"), items[index].Value);
        }
        void Replay(JsonElement events)
        {
            foreach (var step in events.EnumerateArray())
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
                if (method is "basename" or "dirname" or "classBasename") arguments = [..arguments, ("style", Enum.Parse<StringPathStyle>(pathStyle))];
                var actual = method is "__toString" or "toString" ? receiver.ToBytes() : Invoke(receiver, method, arguments);
                var result = step.GetProperty("result");
                Compare(result, actual);
                if (result.ValueKind == JsonValueKind.Object && result.GetProperty("type").GetString() == "stringable")
                {
                    var resultId = result.GetProperty("id").GetInt32();
                    if (resultId == id) Assert.Same(receiver, actual);
                    else Assert.NotSame(receiver, actual);
                    instances[resultId] = Assert.IsAssignableFrom<Stringable>(actual);
                }
            }
        }
        if (source == "testEncryptAndDecrypt")
        {
            var ivs = fixture.RootElement.GetProperty("events").EnumerateArray().Where(step => step.TryGetProperty("method", out var method) && method.GetString() == "encrypt").Select(step =>
            {
                using var payload = JsonDocument.Parse(Convert.FromBase64String(Encoding.ASCII.GetString(Bytes(step.GetProperty("result")))));
                return payload.RootElement.GetProperty("iv").GetString()!;
            }).ToArray();
            var reference = new ReferenceEncrypter(ivs.Select(Convert.FromBase64String));
            Crypt.WithEncrypter(reference, () => { Replay(fixture.RootElement.GetProperty("events")); return true; });
            Assert.Equal(0, reference.Remaining);
        }
        else Replay(fixture.RootElement.GetProperty("events"));
        foreach (var check in callbackChecks) check();
    }

    private static object? Invoke(Stringable receiver, string name, (string Key, object? Value)[] arguments)
    {
        if (name == "dump")
        {
            var previous = VarDumper.SetHandler((_, _) => null);
            try { return receiver.Dump(arguments.Select(argument => argument.Value).ToArray()); }
            finally { VarDumper.SetHandler(previous); }
        }
        if (name == "replaceMatches" && arguments[1].Value is ReferenceCallback replacement)
            return receiver.ReplaceMatches(arguments[0].Value, captures => replacement.Body([captures]), arguments.Length > 2 ? Convert.ToInt32(arguments[2].Value, CultureInfo.InvariantCulture) : -1);
        if (name == "tap") return receiver.Tap(text => ((ReferenceCallback)arguments[0].Value!).Body([text]));
        if (name is "when" or "unless")
        {
            var condition = arguments[0].Value;
            if (condition is ReferenceCallback resolve) condition = (Func<Stringable, object?>)(text => resolve.Body([text]));
            var callback = (ReferenceCallback)arguments[1].Value!;
            var otherwise = arguments.Length > 2 ? arguments[2].Value as ReferenceCallback : null;
            return name == "when"
                ? receiver.WhenResult(condition, (text, resolved) => callback.Body([text, resolved]), otherwise is null ? null : (text, resolved) => otherwise.Body([text, resolved]))
                : receiver.UnlessResult(condition, (text, resolved) => callback.Body([text, resolved]), otherwise is null ? null : (text, resolved) => otherwise.Body([text, resolved]));
        }
        if (name.StartsWith("when", StringComparison.OrdinalIgnoreCase)) name += "Result";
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
        if (value is ReferenceCallback callback)
        {
            if (target == typeof(Func<Stringable, bool, object?>)) return (Func<Stringable, bool, object?>)((text, condition) => callback.Body([text, condition]));
            if (target == typeof(Func<Stringable, object?>)) return (Func<Stringable, object?>)(text => callback.Body([text]));
        }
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

    private sealed class ReferenceEncrypter(IEnumerable<byte[]> ivs) : IEncrypter
    {
        private readonly Encrypter inner = new("bbbbbbbbbbbbbbbb");
        private readonly Queue<byte[]> pending = new(ivs);
        internal int Remaining => pending.Count;
        public string Encrypt(object? value, bool serialize = true) => inner.EncryptWithIv(value, serialize, pending.Dequeue());
        public object? Decrypt(object? payload, bool unserialize = true) => inner.Decrypt(payload, unserialize);
        public byte[] GetKey() => inner.GetKey();
        public IReadOnlyList<byte[]> GetAllKeys() => inner.GetAllKeys();
        public IReadOnlyList<byte[]> GetPreviousKeys() => inner.GetPreviousKeys();
    }
    private sealed class RecordingMarkdownExtension : Markdig.IMarkdownExtension
    {
        internal bool Configured => ParserCalls > 0;
        internal int ParserCalls { get; private set; }
        internal int RendererCalls { get; private set; }
        public void Setup(Markdig.MarkdownPipelineBuilder pipeline) => ParserCalls++;
        public void Setup(Markdig.MarkdownPipeline pipeline, Markdig.Renderers.IMarkdownRenderer renderer) => RendererCalls++;
    }

    private sealed class DerivedStringable(ReadOnlySpan<byte> value) : Stringable(value)
    {
        protected override Stringable New(ReadOnlySpan<byte> bytes) => new DerivedStringable(bytes);
    }
    private sealed record ReferenceCallback(Func<object?[], object?> Body);
    [Fact]
    public void ConditionalHelpersKeepFluentResultsAndPropagateCallbackErrors()
    {
        var original = Str.Of("foo");
        Assert.Equal("FOO!", original.WhenContains("oo", (text, matched) =>
        {
            Assert.True(matched);
            Assert.Same(original, text);
            return text.Upper();
        }).Append("!").Value());
        Assert.Equal("foo", original.Value());
        Assert.Same(original, original.WhenContains("oo", (_, _) => null));
        Assert.Same(original, original.WhenEmpty((_, _) => throw new InvalidOperationException("unselected")));
        Assert.Equal("fallback", original.WhenEmpty((_, _) => null, (text, matched) =>
        {
            Assert.False(matched);
            Assert.Same(original, text);
            return Str.Of("fallback");
        }).Value());
        Assert.Equal(0, original.WhenExactlyResult("foo", (_, _) => 0));
        Assert.Equal(false, original.WhenExactlyResult("foo", (_, _) => false));
        Assert.Same(original, original.WhenExactlyResult("foo", (_, _) => null));
        var failure = new InvalidOperationException("callback failure");
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => original.WhenIs("f*", (_, _) => throw failure)));
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => original.Pipe(_ => throw failure)));
        Assert.Equal("FOO", original.WhenStartsWith(new Collection(new[] { "missing", "fo" }), (text, _) => text.Upper()).Value());
        var derived = new DerivedStringable("source"u8);
        var piped = Assert.IsType<DerivedStringable>(derived.Pipe(_ => original));
        Assert.NotSame(original, piped);
        Assert.Equal("foo", piped.Value());
        original[0] = (byte)'X';
        Assert.Equal("foo", piped.Value());
    }

    [Fact]
    public void RegexPredicatesPreserveBytesAndDisposeShortCircuitedPatternSources()
    {
        Assert.True(Str.Of(new byte[] { 0xff }).Test("/./s"));
        Assert.False(Str.Of(new byte[] { 0xff }).Test("/./u"));
        Assert.True(Str.Of("é").WhenTest("/^\\p{L}$/u", (text, _) => text.Upper()).Exactly("É"));
        var disposed = false;
        IEnumerable<string> Patterns()
        {
            try { yield return "/foo/"; throw new InvalidOperationException("Enumeration should stop at a match."); }
            finally { disposed = true; }
        }
        Assert.True(Str.Of("foo").IsMatch(Patterns()));
        Assert.True(disposed);
        Assert.False(Str.Of("foo").Test(Array.Empty<string>()));
        Assert.True(Str.Of("foo").Test(new Collection(new Dictionary<string, string> { ["pattern"] = "/foo/" })));
    }
    [Fact]
    public void FluentOperationsKeepTheOriginalAndSubclassFactory()
    {
        var original = Str.Of(" LaravelPhpFramework ");
        Assert.Equal("laravel-php-framework", original.Trim().Kebab().ToString());
        Assert.Equal(" LaravelPhpFramework ", original.Value());
        var derived = new DerivedStringable("FOO"u8);
        Assert.Equal("foo", Assert.IsType<DerivedStringable>(derived.Lower()).Value());
        Assert.Equal("FOO", Assert.IsType<DerivedStringable>(derived.Ascii()).Value());
        Assert.Equal("FOO", Assert.IsType<DerivedStringable>(derived.Transliterate()).Value());
        Assert.Equal("foo", Assert.IsType<DerivedStringable>(derived.Slug()).Value());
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
