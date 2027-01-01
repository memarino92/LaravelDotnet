using System.Globalization;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

internal static class ConsoleAscii
{
    private sealed record Tables(Dictionary<string, string> Map, Dictionary<int, string> Fallback);
    private static readonly Lazy<Tables> Data = new(() =>
    {
        using var stream = typeof(ConsoleAscii).Assembly.GetManifestResourceStream("LaravelDotnet.ConsoleSupport.AsciiMap") ?? throw new InvalidOperationException("The console ASCII tables are missing.");
        using var document = JsonDocument.Parse(stream);
        return new(document.RootElement.GetProperty("map").EnumerateObject().ToDictionary(value => value.Name, value => value.Value.GetString()!, StringComparer.Ordinal),
            document.RootElement.GetProperty("fallback").EnumerateObject().ToDictionary(value => int.Parse(value.Name, CultureInfo.InvariantCulture), value => value.Value.GetString()!));
    });

    internal static string Transform(string value)
    {
        var remaining = value.Normalize(NormalizationForm.FormC); var result = new StringBuilder(); var phase = 0;
        while (remaining.Any(character => character > 127))
        {
            var prefix = 0; while (prefix < remaining.Length && remaining[prefix] <= 127) prefix++;
            if (--prefix > 0) { result.Append(remaining.AsSpan(0, prefix)); remaining = remaining[prefix..]; }
            remaining = phase++ switch
            {
                0 => remaining.Normalize(NormalizationForm.FormD),
                1 => string.Concat(remaining.EnumerateRunes().Select(rune => Data.Value.Map.GetValueOrDefault(rune.ToString(), rune.ToString()))),
                2 => IcuTransliteration.TransformLatin(remaining),
                3 => remaining.Normalize(NormalizationForm.FormKD),
                4 => string.Concat(remaining.EnumerateRunes().Where(rune => Rune.GetUnicodeCategory(rune) != UnicodeCategory.NonSpacingMark).Select(rune => rune.ToString())),
                _ => string.Concat(remaining.EnumerateRunes().Select(rune => rune.IsAscii ? rune.ToString() : Data.Value.Fallback.GetValueOrDefault(rune.Value, "?")))
            };
        }
        return result.Append(remaining).ToString();
    }
}
