using System.Globalization;
using System.Security.Cryptography;

namespace LaravelDotnet.Support;

public static partial class Arr
{
    public static object?[] Shuffle(object items)
    {
        var values = Entries(items).Select(entry => Copy(entry.Value)).ToArray();
        RandomNumberGenerator.Shuffle(values.AsSpan());
        return values;
    }

    public static object? Random(object items)
    {
        var entries = Entries(items).ToArray();
        CheckSampleSize(1, entries.Length);
        return Copy(entries[RandomNumberGenerator.GetInt32(entries.Length)].Value);
    }

    public static Dictionary<string, object?> Random(object items, string count, bool preserveKeys = false) =>
        Random(items, int.Parse(count, CultureInfo.InvariantCulture), preserveKeys);

    public static Dictionary<string, object?> Random(object items, int count, bool preserveKeys = false)
    {
        var entries = Entries(items).ToArray();
        CheckSampleSize(count, entries.Length);
        var sample = new Dictionary<string, object?>(StringComparer.Ordinal);
        var needed = count;
        for (var i = 0; i < entries.Length && needed > 0; i++)
        {
            var remaining = entries.Length - i;
            if (needed < remaining && RandomNumberGenerator.GetInt32(remaining) >= needed) continue;
            var (key, value) = entries[i];
            sample.Add(preserveKeys ? key : sample.Count.ToString(CultureInfo.InvariantCulture), Copy(value));
            needed--;
        }
        return sample;
    }

    private static void CheckSampleSize(int requested, int available)
    {
        if (requested > available)
            throw new ArgumentException($"You requested {requested} items, but there are only {available} items available.");
    }
}
