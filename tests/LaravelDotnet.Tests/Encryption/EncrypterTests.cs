using System.Globalization;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Encryption;
using Xunit;

namespace LaravelDotnet.Tests.Encryption;

public sealed class EncrypterTests
{
    private static object? Decode(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => value.GetInt64(),
        _ => value.GetProperty("type").GetString() switch
        {
            "bytes" => Convert.FromBase64String(value.GetProperty("raw").GetString()!),
            "float" => System.Buffers.Binary.BinaryPrimitives.ReadDoubleLittleEndian(Convert.FromBase64String(value.GetProperty("bits").GetString()!)),
            "array" => value.GetProperty("entries").EnumerateArray().ToDictionary(entry => entry.GetProperty("key").GetString()!, entry => Decode(entry.GetProperty("value"))),
            "serialized" => PhpSerialization.Deserialize(Convert.FromBase64String(value.GetProperty("raw").GetString()!)),
            "custom" => new PhpCustomObject(value.GetProperty("name").GetString()!, Convert.FromBase64String(value.GetProperty("raw").GetString()!)),
            _ => throw new InvalidOperationException("Unknown encryption reference value."),
        },
    };
    private static string Text(object? value) => value is byte[] bytes ? Encoding.UTF8.GetString(bytes) : (string)value!;
    private static byte[] Bytes(object? value) => value is byte[] bytes ? bytes : Encoding.UTF8.GetBytes((string)value!);
    private static void Compare(JsonElement expected, object? actual)
    {
        if (expected.ValueKind == JsonValueKind.Object && expected.GetProperty("type").GetString() == "custom")
        {
            var custom = Assert.IsType<PhpCustomObject>(actual);
            Assert.Equal(expected.GetProperty("name").GetString(), custom.ClassName); Assert.Equal(Convert.FromBase64String(expected.GetProperty("raw").GetString()!), custom.ToBytes()); return;
        }
        if (expected.ValueKind == JsonValueKind.Object && expected.GetProperty("type").GetString() == "serialized")
        {
            Assert.Equal(Convert.FromBase64String(expected.GetProperty("raw").GetString()!), PhpSerialization.Serialize(actual)); return;
        }
        var wanted = Decode(expected);
        if (wanted is byte[] bytes) { Assert.Equal(bytes, actual is byte[] raw ? raw : Encoding.UTF8.GetBytes(Assert.IsType<string>(actual))); return; }
        if (wanted is Dictionary<string, object?> array)
        {
            var entries = actual switch
            {
                IReadOnlyDictionary<string, object?> map => map,
                PhpArray php => php.ToDictionary(entry => Convert.ToString(entry.Key, CultureInfo.InvariantCulture)!, entry => entry.Value),
                _ => Assert.IsAssignableFrom<IEnumerable<byte[]>>(actual).Select((value, index) => new KeyValuePair<string, object?>(index.ToString(CultureInfo.InvariantCulture), value)).ToDictionary(),
            };
            Assert.Equal(array.Keys, entries.Keys);
            foreach (var entry in expected.GetProperty("entries").EnumerateArray()) Compare(entry.GetProperty("value"), entries[entry.GetProperty("key").GetString()!]);
            return;
        }
        Assert.Equal(wanted, actual);
    }
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "encryption.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public void OperationsMatchPinnedLaravel(string source, string json)
    {
        Assert.NotEmpty(source);
        using var fixture = JsonDocument.Parse(json);
        var instances = new Dictionary<int, Encrypter>();
        foreach (var step in fixture.RootElement.GetProperty("events").EnumerateArray())
        {
            var method = step.GetProperty("method").GetString()!;
            var arguments = step.GetProperty("arguments").EnumerateArray().Select(Decode).ToArray();
            var id = step.GetProperty("id").ValueKind == JsonValueKind.Null ? 0 : step.GetProperty("id").GetInt32();
            object? Invoke()
            {
                if (method == "new") return instances[id] = new Encrypter(Bytes(arguments[0]), Text(arguments[1]));
                if (method == "supported") return Encrypter.Supported(Bytes(arguments[0]), Text(arguments[1]));
                if (method == "generateKey") return Encrypter.GenerateKey(Text(arguments[0]));
                if (method == "appearsEncrypted") return Encrypter.AppearsEncrypted(arguments[0]);
                var encrypter = instances[id];
                if (method is "encrypt" or "encryptString")
                {
                    var expected = Text(Decode(step.GetProperty("result")));
                    using var payload = JsonDocument.Parse(Convert.FromBase64String(expected));
                    var iv = Convert.FromBase64String(payload.RootElement.GetProperty("iv").GetString()!);
                    return encrypter.EncryptWithIv(arguments[0], method == "encrypt" && (bool)arguments[1]!, iv);
                }
                return method switch
                {
                    "decrypt" => encrypter.Decrypt(arguments[0], (bool)arguments[1]!),
                    "decryptString" => encrypter.DecryptBytes(Text(arguments[0])),
                    "previousKeys" => encrypter.PreviousKeys(((Dictionary<string, object?>)arguments[0]!).Values.Select(Bytes)),
                    "getKey" => encrypter.GetKey(),
                    "getAllKeys" => encrypter.GetAllKeys(),
                    "getPreviousKeys" => encrypter.GetPreviousKeys(),
                    _ => throw new InvalidOperationException("Unknown encryption operation: " + method),
                };
            }
            if (step.TryGetProperty("error", out var error))
            {
                var actual = Assert.ThrowsAny<Exception>(() => Invoke());
                Assert.Equal(step.GetProperty("message").GetString(), actual.Message);
                if (error.GetString()!.EndsWith("DecryptException", StringComparison.Ordinal)) Assert.IsType<DecryptException>(actual);
                else Assert.IsType<ArgumentException>(actual);
                continue;
            }
            var result = Invoke(); var expectedResult = step.GetProperty("result");
            if (method == "generateKey") { Assert.Equal(Bytes(Decode(expectedResult)).Length, Assert.IsType<byte[]>(result).Length); continue; }
            if (expectedResult.ValueKind == JsonValueKind.Object && expectedResult.GetProperty("type").GetString() == "encrypter") Assert.Same(instances[expectedResult.GetProperty("id").GetInt32()], result);
            else Compare(expectedResult, result);
        }
    }
    [Theory]
    [InlineData("aes-128-cbc", 16, 16)]
    [InlineData("aes-256-cbc", 32, 16)]
    [InlineData("aes-128-gcm", 16, 12)]
    [InlineData("aes-256-gcm", 32, 12)]
    public void PublicEncryptionUsesFreshIvsAndPreservesRawBytes(string cipher, int keyLength, int ivLength)
    {
        var key = Encrypter.GenerateKey(cipher); Assert.Equal(keyLength, key.Length); Assert.True(Encrypter.Supported(key, cipher));
        var encrypter = new Encrypter(key, cipher);
        var input = new byte[] { 0xff, 0, 0xc0, 0x80, 0x41 };
        var first = encrypter.EncryptBytes(input); var second = encrypter.EncryptBytes(input);
        Assert.NotEqual(first, second); Assert.Equal(input, encrypter.DecryptBytes(first)); Assert.Equal(input, encrypter.DecryptBytes(second));
        using var payload = JsonDocument.Parse(Convert.FromBase64String(first));
        Assert.Equal(ivLength, Convert.FromBase64String(payload.RootElement.GetProperty("iv").GetString()!).Length);
        Assert.Equal("hello", encrypter.DecryptString(encrypter.EncryptString("hello")));
        Assert.Equal(input, Assert.IsType<byte[]>(encrypter.Decrypt(encrypter.Encrypt(input))));
    }
    [Fact]
    public void KeySnapshotsCannotBeChangedThroughInputsOrGetters()
    {
        var key = Enumerable.Repeat((byte)'a', 16).ToArray();
        var oldKey = Enumerable.Repeat((byte)'b', 16).ToArray();
        var previous = new Encrypter(oldKey); var oldPayload = previous.EncryptString("before rotation");
        var current = new Encrypter(key).PreviousKeys([oldKey]);
        var payload = current.EncryptString("current"); key[0] = 0; oldKey[0] = 0;
        current.GetKey()[0] = 0; current.GetAllKeys()[0][0] = 0; current.GetPreviousKeys()[0][0] = 0;
        Assert.Equal("current", current.DecryptString(payload)); Assert.Equal("before rotation", current.DecryptString(oldPayload));
        Assert.Throws<ArgumentException>(() => current.PreviousKeys([new byte[5]]));
        Assert.Equal("before rotation", current.DecryptString(oldPayload));
    }
}
