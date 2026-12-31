using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Encryption;

// Laravel Encrypter payload conventions, implemented through .NET cryptographic primitives.
// See LICENSE.laravel.md.
public class Encrypter : IEncrypter, IStringEncrypter
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private const string Unsupported = "Unsupported cipher or incorrect key length. Supported ciphers are: aes-128-cbc, aes-256-cbc, aes-128-gcm, aes-256-gcm.";
    private readonly byte[] key;
    private byte[][] previousKeys = [];
    private readonly bool aead;
    public string Cipher { get; }
    public Encrypter(ReadOnlySpan<byte> key, string cipher = "aes-128-cbc")
    {
        if (!Supported(key, cipher)) throw new ArgumentException(Unsupported);
        this.key = key.ToArray(); Cipher = cipher.ToLowerInvariant(); aead = Cipher.EndsWith("-gcm", StringComparison.Ordinal);
    }
    public Encrypter(string key, string cipher = "aes-128-cbc") : this(Utf8.GetBytes(key), cipher) { }
    public static bool Supported(ReadOnlySpan<byte> key, string cipher) => Size(cipher) is { } size && key.Length == size;
    public static bool Supported(string key, string cipher) => Supported(Utf8.GetBytes(key), cipher);
    private static int? Size(string cipher)
    {
        ArgumentNullException.ThrowIfNull(cipher);
        return cipher.ToLowerInvariant() switch { "aes-128-cbc" or "aes-128-gcm" => 16, "aes-256-cbc" or "aes-256-gcm" => 32, _ => null };
    }
    public static byte[] GenerateKey(string cipher) => RandomNumberGenerator.GetBytes(Size(cipher) ?? 32);
    public byte[] GetKey() => (byte[])key.Clone();
    public IReadOnlyList<byte[]> GetPreviousKeys() => Volatile.Read(ref previousKeys).Select(value => (byte[])value.Clone()).ToArray();
    public IReadOnlyList<byte[]> GetAllKeys() => new[] { GetKey() }.Concat(GetPreviousKeys()).ToArray();
    public Encrypter PreviousKeys(IEnumerable<byte[]> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var snapshot = keys.Select(value => value is not null && Supported(value, Cipher) ? (byte[])value.Clone() : throw new ArgumentException(Unsupported)).ToArray();
        Volatile.Write(ref previousKeys, snapshot); return this;
    }
    public virtual string Encrypt(object? value, bool serialize = true) => EncryptPlaintext(serialize ? PhpSerialization.Serialize(value) : Raw(value));
    public string EncryptString(string value) => EncryptBytes(Utf8.GetBytes(value));
    public string EncryptBytes(ReadOnlySpan<byte> value) => EncryptPlaintext(value);
    private static byte[] Raw(object? value) => value switch
    {
        byte[] raw => (byte[])raw.Clone(),
        string text => Utf8.GetBytes(text),
        null or bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal => Utf8.GetBytes(Str.StringValue(value)),
        _ => throw new ArgumentException("Unserialized encryption input must be a string or scalar.", nameof(value)),
    };
    private string EncryptPlaintext(ReadOnlySpan<byte> plaintext) => EncryptPlaintext(plaintext, RandomNumberGenerator.GetBytes(aead ? 12 : 16));
    internal string EncryptWithIv(object? value, bool serialize, ReadOnlySpan<byte> iv) => EncryptPlaintext(serialize ? PhpSerialization.Serialize(value) : Raw(value), iv);
    private string EncryptPlaintext(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> iv)
    {
        if (iv.Length != (aead ? 12 : 16)) throw new ArgumentException("Incorrect IV length.", nameof(iv));
        byte[] ciphertext; var tag = aead ? new byte[16] : [];
        try
        {
            if (aead)
            {
                ciphertext = new byte[plaintext.Length];
                using var aes = new AesGcm(key, 16); aes.Encrypt(iv, plaintext, ciphertext, tag);
            }
            else
            {
                using var aes = Aes.Create(); aes.Key = key;
                ciphertext = aes.EncryptCbc(plaintext, iv, PaddingMode.PKCS7);
            }
        }
        catch (CryptographicException error) { throw new EncryptException("Could not encrypt the data.", error); }
        var encodedIv = Convert.ToBase64String(iv); var encodedValue = Convert.ToBase64String(ciphertext);
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject(); json.WriteString("iv", encodedIv); json.WriteString("value", encodedValue);
            json.WriteString("mac", aead ? "" : Mac(encodedIv, encodedValue, key)); json.WriteString("tag", Convert.ToBase64String(tag)); json.WriteEndObject();
        }
        return Convert.ToBase64String(stream.ToArray());
    }
    private static string Mac(string iv, string value, byte[] key) => Convert.ToHexStringLower(HMACSHA256.HashData(key, Utf8.GetBytes(iv + value)));
    public virtual object? Decrypt(object? payload, bool unserialize = true)
    {
        var bytes = DecryptBytesCore(payload);
        return unserialize ? PhpSerialization.Deserialize(bytes) : PhpSerialization.TextOrBytes(bytes);
    }
    public string DecryptString(string payload) => Utf8.GetString(DecryptBytes(payload));
    public byte[] DecryptBytes(string payload) => DecryptBytesCore(payload);
    private byte[] DecryptBytesCore(object? payload)
    {
        using var document = Payload(payload, strictOuterBase64: false);
        var data = document.RootElement;
        foreach (var name in new[] { "iv", "value", "mac" })
            if (!data.TryGetProperty(name, out var field) || field.ValueKind != JsonValueKind.String) throw InvalidPayload();
        var encodedIv = data.GetProperty("iv").GetString()!;
        var iv = Str.FromBase64(encodedIv, true);
        if (iv?.Length != (aead ? 12 : 16)) throw InvalidPayload();
        string? encodedTag = null;
        if (data.TryGetProperty("tag", out var tagField) && tagField.ValueKind != JsonValueKind.Null)
        {
            if (tagField.ValueKind != JsonValueKind.String) throw InvalidPayload();
            encodedTag = tagField.GetString();
        }
        var tag = encodedTag is null or "" or "0" ? null : Str.FromBase64(encodedTag);
        if (aead && tag?.Length != 16) throw new DecryptException("Could not decrypt the data.");
        if (!aead && tag is not null) throw new DecryptException("Unable to use tag because the cipher algorithm does not support AEAD.");
        var encodedValue = data.GetProperty("value").GetString()!;
        var value = Str.FromBase64(encodedValue)!;
        var keys = GetAllKeys();
        try
        {
        if (!aead)
        {
            byte[]? validKey = null;
            var supplied = Utf8.GetBytes(data.GetProperty("mac").GetString()!);
            foreach (var candidate in keys)
            {
                var valid = CryptographicOperations.FixedTimeEquals(Utf8.GetBytes(Mac(encodedIv, encodedValue, candidate)), supplied);
                if (valid && validKey is null) validKey = candidate;
            }
            if (validKey is null) throw new DecryptException("The MAC is invalid.");
            try { using var aes = Aes.Create(); aes.Key = validKey; return aes.DecryptCbc(value, iv, PaddingMode.PKCS7); }
            catch (CryptographicException error) { throw new DecryptException("Could not decrypt the data.", error); }
        }
        foreach (var candidate in keys)
        {
            try
            {
                var plaintext = new byte[value.Length];
                using var aes = new AesGcm(candidate, 16); aes.Decrypt(iv, value, tag!, plaintext); return plaintext;
            }
            catch (CryptographicException) { }
        }
        throw new DecryptException("Could not decrypt the data.");
        }
        finally { foreach (var candidate in keys) CryptographicOperations.ZeroMemory(candidate); }
    }
    private static DecryptException InvalidPayload() => new("The payload is invalid.");
    private static JsonDocument Payload(object? payload, bool strictOuterBase64)
    {
        var decoded = payload switch { string text => Str.FromBase64(text, strictOuterBase64), byte[] bytes => Str.FromBase64(bytes, strictOuterBase64), _ => null };
        if (decoded is null) throw InvalidPayload();
        try
        {
            _ = Utf8.GetString(decoded);
            var document = JsonDocument.Parse(decoded, new JsonDocumentOptions { MaxDepth = 512 });
            try
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object) throw InvalidPayload();
                var values = new Stack<JsonElement>(); values.Push(document.RootElement);
                while (values.TryPop(out var value))
                {
                    if (value.ValueKind == JsonValueKind.String) _ = Utf8.GetBytes(value.GetString()!);
                    else if (value.ValueKind == JsonValueKind.Array) foreach (var item in value.EnumerateArray()) values.Push(item);
                    else if (value.ValueKind == JsonValueKind.Object) foreach (var property in value.EnumerateObject()) { _ = Utf8.GetBytes(property.Name); values.Push(property.Value); }
                }
                return document;
            }
            catch { document.Dispose(); throw; }
        }
        catch (Exception error) when (error is JsonException or DecoderFallbackException or EncoderFallbackException or InvalidOperationException) { throw new DecryptException("The payload is invalid.", error); }
    }
    public static bool AppearsEncrypted(object? value)
    {
        try
        {
            using var payload = Payload(value, strictOuterBase64: true);
            return new[] { "iv", "value", "mac" }.All(name => payload.RootElement.TryGetProperty(name, out var field) && field.ValueKind != JsonValueKind.Null);
        }
        catch (DecryptException) { return false; }
    }
}
