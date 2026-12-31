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

public sealed class PhpArray : IEnumerable<KeyValuePair<object, object?>>
{
    private readonly Dictionary<object, object?> entries = new(new KeyComparer());
    private readonly bool numericKeys;
    public PhpArray() : this(true) { }
    internal PhpArray(bool numericKeys) => this.numericKeys = numericKeys;
    private object Key(object key)
    {
        if (key is byte[] raw)
        {
            try { key = new UTF8Encoding(false, true).GetString(raw); }
            catch (DecoderFallbackException) { return raw.ToArray(); }
        }
        if (key is string text)
        {
            if (numericKeys && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) && number.ToString(CultureInfo.InvariantCulture) == text) return number;
            return text;
        }
        if (key is byte or sbyte or short or ushort or int or uint or long) return numericKeys ? Convert.ToInt64(key, CultureInfo.InvariantCulture) : Convert.ToInt64(key, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        throw new ArgumentException("PHP serialized array keys must be integers or strings.", nameof(key));
    }
    private sealed class KeyComparer : IEqualityComparer<object>
    {
        public new bool Equals(object? left, object? right) => left is byte[] a && right is byte[] b ? a.AsSpan().SequenceEqual(b) : object.Equals(left, right);
        public int GetHashCode(object key)
        {
            if (key is not byte[] bytes) return key.GetHashCode();
            var hash = new HashCode(); foreach (var value in bytes) hash.Add(value); return hash.ToHashCode();
        }
    }
    public int Count => entries.Count;
    public object? this[object key]
    {
        get => entries[Key(key)];
        set => entries[Key(key)] = value;
    }
    public bool ContainsKey(object key) => entries.ContainsKey(Key(key));
    public bool TryGetValue(object key, out object? value) => entries.TryGetValue(Key(key), out value);
    public bool Remove(object key) => entries.Remove(Key(key));
    public void Clear() => entries.Clear();
    public IEnumerator<KeyValuePair<object, object?>> GetEnumerator() => entries.Select(entry => new KeyValuePair<object, object?>(entry.Key is byte[] raw ? raw.ToArray() : entry.Key, entry.Value)).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
