using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using PCRE;

namespace LaravelDotnet.Validation;

/// <summary>PHP-delimited patterns evaluated with the 8-bit PCRE2 engine.</summary>
internal sealed class NativeRegexRule
{
    private readonly string name;
    private readonly bool missingPattern;
    private readonly Lazy<PcreRegex8Bit?> pattern;

    internal NativeRegexRule(string name, string? declaration)
    {
        this.name = name;
        missingPattern = declaration is null;
        pattern = new Lazy<PcreRegex8Bit?>(() => PhpRegex.Compile(Bytes(declaration ?? "")));
    }

    internal bool Passes(object? value)
    {
        if (value is JsonElement json) value = JsonData.ConvertJson(json);
        var text = value switch
        {
            string source => source,
            float single => PhpNumber.FloatText(single),
            double number => PhpNumber.FloatText(number),
            decimal number => PhpNumber.FloatText((double)number),
            byte or sbyte or short or ushort or int or uint or long or ulong => Convert.ToString(value, CultureInfo.InvariantCulture),
            _ => null
        };
        if (text is null) return false;
        if (missingPattern) throw new ArgumentException($"Validation rule {name} requires at least 1 parameters.");
        if (pattern.Value is not { } compiled) return false;
        try
        {
            using var match = compiled.CreateMatchBuffer(new PcreMatchSettings { MatchLimit = 1_000_000, DepthLimit = 100_000 });
            return match.IsMatch(Bytes(text)) != (name == "not_regex");
        }
        catch (PcreMatchException) { return false; }
    }

    // Fixture byte escapes preserve malformed PHP strings. Ordinary .NET strings encode as UTF-8.
    private static byte[] Bytes(string text)
    {
        var result = new ArrayBufferWriter<byte>();
        var remaining = text.AsSpan();
        while (!remaining.IsEmpty)
        {
            var status = Rune.DecodeFromUtf16(remaining, out var rune, out var consumed);
            if (status != OperationStatus.Done && remaining[0] is >= '\udc80' and <= '\udcff')
            {
                result.GetSpan(1)[0] = (byte)(remaining[0] - 0xdc00);
                result.Advance(1);
            }
            else result.Advance(rune.EncodeToUtf8(result.GetSpan(4)));
            remaining = remaining[Math.Max(consumed, 1)..];
        }
        return result.WrittenSpan.ToArray();
    }
}
