using System.Globalization;

namespace LaravelDotnet.Support;

public static partial class Arr
{
    /// <summary>Encodes nested dictionaries and lists using PHP's RFC 3986 query format.</summary>
    public static string Query(object items)
    {
        var pairs = new List<string>();
        var ancestors = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Write(items, null);
        return string.Join('&', pairs);

        void Write(object collection, string? prefix)
        {
            if (!ancestors.Add(collection)) throw new ArgumentException("Cannot encode a cyclic collection.", nameof(items));
            foreach (var (name, value) in Entries(collection))
            {
                if (value is null) continue;
                var key = prefix is null ? name : $"{prefix}[{name}]";
                if (Accessible(value)) Write(value, key);
                else
                {
                    var text = value switch { true => "1", false => "0", _ => Convert.ToString(value, CultureInfo.InvariantCulture)! };
                    pairs.Add(Uri.EscapeDataString(key) + "=" + Uri.EscapeDataString(text));
                }
            }
            ancestors.Remove(collection);
        }
    }
}
