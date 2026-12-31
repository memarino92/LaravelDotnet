using LaravelDotnet.Encryption;

namespace LaravelDotnet.Support;

public partial class Stringable
{
    public Stringable Encrypt(bool serialize = false) => Encrypt(Crypt.GetEncrypter(), serialize);
    public Stringable Encrypt(IEncrypter encrypter, bool serialize = false)
    {
        ArgumentNullException.ThrowIfNull(encrypter);
        return New(encrypter.Encrypt(value, serialize));
    }
    public Stringable Decrypt(bool serialize = false) => Decrypt(Crypt.GetEncrypter(), serialize);
    public Stringable Decrypt(IEncrypter encrypter, bool serialize = false)
    {
        ArgumentNullException.ThrowIfNull(encrypter);
        var result = encrypter.Decrypt(value, serialize);
        return New(result is byte[] bytes ? bytes : EncodeScalar(result));
    }
}
