using System.Collections;
using System.Globalization;
using System.Text;

namespace LaravelDotnet.Support;

public class PhpValueArray : IEnumerable<KeyValuePair<object, object?>>
{
    private readonly Dictionary<object, object?> entries = new(new KeyComparer());
    private readonly bool numericKeys;
    private bool hasNumericKey;
    private long nextIndex;
    public PhpValueArray() : this(true) { }
    protected internal PhpValueArray(bool numericKeys) => this.numericKeys = numericKeys;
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
        throw new ArgumentException("PHP array keys must be integers or strings.", nameof(key));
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
    internal bool NormalizesNumericKeys => numericKeys;
    public int Count => entries.Count;
    public object? this[object key]
    {
        get => entries[Key(key)];
        set
        {
            var normalized = Key(key); entries[normalized] = value;
            if (normalized is long integer && (!hasNumericKey || integer >= nextIndex))
            {
                hasNumericKey = true; nextIndex = integer == long.MaxValue ? long.MaxValue : integer + 1;
            }
        }
    }
    public bool ContainsKey(object key) => entries.ContainsKey(Key(key));
    public bool TryGetValue(object key, out object? value) => entries.TryGetValue(Key(key), out value);
    public bool Remove(object key) => entries.Remove(Key(key));
    public void Append(object? value)
    {
        var key = hasNumericKey ? nextIndex : 0;
        if (key == long.MaxValue && entries.ContainsKey(key)) throw new OverflowException("Cannot append a PHP array element after the maximum integer key.");
        this[key] = value;
    }
    public void Clear() { entries.Clear(); hasNumericKey = false; nextIndex = 0; }
    public IEnumerator<KeyValuePair<object, object?>> GetEnumerator() => entries.Select(entry => new KeyValuePair<object, object?>(entry.Key is byte[] raw ? raw.ToArray() : entry.Key, entry.Value)).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
