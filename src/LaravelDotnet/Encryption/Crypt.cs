using System.Text;

namespace LaravelDotnet.Encryption;

public static class Crypt
{
    private static readonly AsyncLocal<IEncrypter?> Current = new();
    public static IEncrypter? SetEncrypter(IEncrypter? encrypter)
    {
        var previous = Current.Value; Current.Value = encrypter; return previous;
    }
    public static IEncrypter GetEncrypter() => Current.Value ?? throw new InvalidOperationException("No encrypter has been configured for this execution flow.");
    public static string Encrypt(object? value, bool serialize = true) => GetEncrypter().Encrypt(value, serialize);
    public static object? Decrypt(object? payload, bool unserialize = true) => GetEncrypter().Decrypt(payload, unserialize);
    public static string EncryptString(string value) => GetEncrypter().Encrypt(value, false);
    public static string EncryptBytes(ReadOnlySpan<byte> value) => GetEncrypter().Encrypt(value.ToArray(), false);
    public static byte[] DecryptBytes(string payload) => GetEncrypter().Decrypt(payload, false) switch
    {
        byte[] bytes => (byte[])bytes.Clone(),
        string text => new UTF8Encoding(false, true).GetBytes(text),
        _ => throw new DecryptException("The configured encrypter did not return a string."),
    };
    public static string DecryptString(string payload) => new UTF8Encoding(false, true).GetString(DecryptBytes(payload));
    public static byte[] GetKey() => GetEncrypter().GetKey();
    public static IReadOnlyList<byte[]> GetAllKeys() => GetEncrypter().GetAllKeys();
    public static IReadOnlyList<byte[]> GetPreviousKeys() => GetEncrypter().GetPreviousKeys();
    public static bool AppearsEncrypted(object? value) => Encrypter.AppearsEncrypted(value);
    public static bool Supported(ReadOnlySpan<byte> key, string cipher) => Encrypter.Supported(key, cipher);
    public static byte[] GenerateKey(string cipher) => Encrypter.GenerateKey(cipher);
    public static TResult WithEncrypter<TResult>(IEncrypter encrypter, Func<TResult> callback)
    {
        ArgumentNullException.ThrowIfNull(encrypter); ArgumentNullException.ThrowIfNull(callback);
        var previous = SetEncrypter(encrypter);
        try { return callback(); }
        finally { SetEncrypter(previous); }
    }
    public static async Task<TResult> WithEncrypterAsync<TResult>(IEncrypter encrypter, Func<Task<TResult>> callback)
    {
        ArgumentNullException.ThrowIfNull(encrypter); ArgumentNullException.ThrowIfNull(callback);
        var previous = SetEncrypter(encrypter);
        try { return await callback().ConfigureAwait(false); }
        finally { SetEncrypter(previous); }
    }
}
