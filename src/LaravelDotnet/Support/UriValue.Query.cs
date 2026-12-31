using System.Globalization;
using System.Text;
using LaravelDotnet.Routing;

namespace LaravelDotnet.Support;

public partial class UriValue
{
    public UriValue WithQuery(IDictionary<string, object?> query, bool merge = true)
    {
        ArgumentNullException.ThrowIfNull(query);
        return WithQuery(UriQueryCodec.Array(query), merge);
    }
    public UriValue WithQuery(PhpValueArray query, bool merge = true)
    {
        ArgumentNullException.ThrowIfNull(query);
        var values = merge ? Query().ToArrayUtf8() : new PhpValueArray();
        foreach (var (key, item) in UriQueryCodec.Array(query))
            UriQueryCodec.Set(values, key, item is IUrlRoutable model ? model.GetRouteKey() : item);
        var encoded = EncodeQuery(values);
        return Change(parts with { Query = encoded.Length == 0 ? null : encoded });
    }

    public UriValue ReplaceQuery(IDictionary<string, object?> query) => WithQuery(query, false);
    public UriValue ReplaceQuery(PhpValueArray query) => WithQuery(query, false);
    public UriValue PushOntoQuery(string key, object? value)
    {
        var current = Query().GetUtf8(key);
        var added = value switch { null => new PhpValueArray(), byte[] bytes => new PhpValueArray { [0L] = bytes }, PhpValueArray array => UriQueryCodec.Array(array), _ => UriQueryCodec.Array(Arr.Wrap(value)) };
        var result = new PhpValueArray();
        if (current is PhpValueArray map)
        {
            var isList = map.Select((entry, index) => entry.Key is long integer && integer == index).All(match => match);
            Merge(map); Merge(added);
            if (isList)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var unique = new PhpValueArray();
                foreach (var entry in result)
                    if (seen.Add(Convert.ToBase64String(entry.Value is byte[] bytes ? bytes : Utf8.GetBytes(entry.Value is PhpValueArray ? "Array" : DataString.Read(entry.Value, false)!)))) unique.Append(entry.Value);
                result = unique;
            }
        }
        else if (current is null) result = added;
        else { result.Append(current); Merge(added); }
        return WithQuery(new PhpValueArray { [key] = result });
        void Merge(PhpValueArray source)
        {
            // PHP array spread preserves string keys and reindexes integer keys.
            foreach (var (name, item) in source) if (name is long) result.Append(item); else result[name] = item;
        }
    }
    public UriValue WithoutQuery(params string[] keys)
    {
        var values = Query().ToArrayUtf8();
        foreach (var key in keys) UriQueryCodec.Forget(values, key);
        return ReplaceQuery(values);
    }
    public UriValue WithQueryIfMissing(IDictionary<string, object?> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return WithQueryIfMissing(UriQueryCodec.Array(query));
    }
    public UriValue WithQueryIfMissing(PhpValueArray query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var pending = UriQueryCodec.Array(query);
        var current = Query().ToArrayUtf8();
        foreach (var (key, _) in query) if (UriQueryCodec.Has(current, key)) UriQueryCodec.Forget(pending, key);
        return WithQuery(pending);
    }

    internal static string EncodeQuery(PhpValueArray values)
    {
        var pairs = new List<string>();
        var ancestors = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Write(values, null);
        return string.Join('&', pairs);

        static string Escape(byte[] bytes)
        {
            var result = new StringBuilder();
            foreach (var value in bytes)
                if (Unreserved(value)) result.Append((char)value);
                else result.Append('%').Append(value.ToString("X2", CultureInfo.InvariantCulture));
            return result.ToString();
        }
        void Write(PhpValueArray collection, byte[]? prefix)
        {
            if (!ancestors.Add(collection)) throw new ArgumentException("Cannot encode a cyclic collection.", nameof(values));
            foreach (var (name, value) in collection)
            {
                if (value is null) continue;
                var rawName = UriQueryCodec.Bytes(name);
                byte[] key = prefix is null ? rawName : [.. prefix, (byte)'[', .. rawName, (byte)']'];
                if (value is PhpValueArray nested) Write(nested, key);
                else pairs.Add(Escape(key) + "=" + Escape(value is byte[] bytes ? bytes : Utf8.GetBytes(value switch { true => "1", false => "0", double number => PhpNumber.FloatText(number), float number => PhpNumber.FloatText(number), _ => Convert.ToString(value, CultureInfo.InvariantCulture)! })));
            }
            ancestors.Remove(collection);
        }
    }
}
