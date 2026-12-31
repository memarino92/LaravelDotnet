using System.Security.Cryptography;

namespace LaravelDotnet.Encryption;

public sealed class EncryptException(string message, Exception? innerException = null) : CryptographicException(message, innerException);
public sealed class DecryptException(string message, Exception? innerException = null) : CryptographicException(message, innerException);
