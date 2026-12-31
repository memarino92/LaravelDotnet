namespace LaravelDotnet.Encryption;

public interface IEncrypter
{
    string Encrypt(object? value, bool serialize = true);
    object? Decrypt(object? payload, bool unserialize = true);
    byte[] GetKey();
    IReadOnlyList<byte[]> GetAllKeys();
    IReadOnlyList<byte[]> GetPreviousKeys();
}

public interface IStringEncrypter
{
    string EncryptString(string value);
    string DecryptString(string payload);
    string EncryptBytes(ReadOnlySpan<byte> value);
    byte[] DecryptBytes(string payload);
}
