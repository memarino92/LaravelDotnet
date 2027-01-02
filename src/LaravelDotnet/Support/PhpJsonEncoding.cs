using System.Globalization;
using System.Text;

namespace LaravelDotnet.Support;

internal static partial class PhpJsonEncoding
{
    // Normalize JSON emitted with UnsafeRelaxedJsonEscaping to PHP's default string escaping.
    public static string Escape(string json)
    {
        var result = new StringBuilder();
        for (var index = 0; index < json.Length; index++)
        {
            var current = json[index];
            if (current == '\\' && index + 1 < json.Length)
            {
                var escaped = json[++index];
                if (escaped == 'u' && index + 4 < json.Length)
                {
                    var hex = json.AsSpan(index + 1, 4);
                    if (hex.Equals("007f", StringComparison.OrdinalIgnoreCase)) result.Append('\u007f');
                    else result.Append("\\u").Append(hex.ToString().ToLowerInvariant());
                    index += 4;
                }
                else result.Append('\\').Append(escaped);
            }
            else if (current == '/') result.Append("\\/");
            else if (current >= 128) result.Append("\\u").Append(((int)current).ToString("x4", CultureInfo.InvariantCulture));
            else result.Append(current);
        }
        return result.ToString();
    }
}
