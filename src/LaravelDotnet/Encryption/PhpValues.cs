using System.Collections;
using System.Globalization;
using System.Text;

namespace LaravelDotnet.Encryption;

public sealed class PhpReference(object? value)
{
    public object? Value { get; set; } = value;
}

public sealed class PhpObject
{
    private readonly byte[] className;
    public PhpObject(string className) : this(new UTF8Encoding(false, true).GetBytes(className)) { }
    public PhpObject(ReadOnlySpan<byte> className) => this.className = className.ToArray();
    public string ClassName => new UTF8Encoding(false, true).GetString(className);
    public byte[] ClassNameBytes() => (byte[])className.Clone();
    public PhpArray Properties { get; } = new(false);
}

public sealed class PhpCustomObject
{
    private readonly byte[] data;
    private readonly byte[] className;
    public string ClassName => new UTF8Encoding(false, true).GetString(className);
    public byte[] ClassNameBytes() => (byte[])className.Clone();
    public PhpCustomObject(string className, ReadOnlySpan<byte> data) : this(new UTF8Encoding(false, true).GetBytes(className), data) { }
    public PhpCustomObject(ReadOnlySpan<byte> className, ReadOnlySpan<byte> data) { this.className = className.ToArray(); this.data = data.ToArray(); }
    public byte[] ToBytes() => (byte[])data.Clone();
}

public sealed record PhpEnum(string ClassName, string CaseName);

public sealed class PhpArray : LaravelDotnet.Support.PhpValueArray
{
    public PhpArray() { }
    internal PhpArray(bool numericKeys) : base(numericKeys) { }
}
