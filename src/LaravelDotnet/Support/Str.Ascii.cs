using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Support;

public static partial class Str
{
    public static string Ascii(string? value, string language = "en") => Encoding.ASCII.GetString(AsciiUtf8(new UTF8Encoding(false, true).GetBytes(value ?? ""), language));
    public static byte[] AsciiUtf8(ReadOnlySpan<byte> value, string language = "en") => PortableAscii.Convert(value, language);
    public static string Transliterate(string? value, string? unknown = "?", bool strict = false)
    {
        var utf8 = new UTF8Encoding(false, true);
        return utf8.GetString(TransliterateUtf8(utf8.GetBytes(value ?? ""), unknown is null ? null : utf8.GetBytes(unknown), strict));
    }
    public static byte[] TransliterateUtf8(ReadOnlySpan<byte> value, bool strict = false) => PortableAscii.Transliterate(value, "?"u8.ToArray(), strict);
    public static byte[] TransliterateUtf8(ReadOnlySpan<byte> value, byte[]? unknown, bool strict = false) => PortableAscii.Transliterate(value, unknown, strict);
}

// Adapted from voku/portable-ascii 2.1.2. See LICENSE.portable-ascii.md.
internal static class PortableAscii
{
    private sealed class Node
    {
        internal readonly Dictionary<char, Node> Children = [];
        internal string? Replacement;
    }
    private static readonly Encoding Bytes = Encoding.Latin1;
    private static readonly Dictionary<string, Dictionary<string, string>> Languages;
    private static readonly Dictionary<string, string> Merged;
    private static readonly Dictionary<int, Dictionary<int, string>> Banks;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Node> Maps = new(StringComparer.Ordinal);
    private static readonly AsyncLocal<Dictionary<string, Node>?> WarmMaps = new();
    private static readonly object TransliterationSync = new();
    static PortableAscii()
    {
        using var stream = typeof(PortableAscii).Assembly.GetManifestResourceStream("LaravelDotnet.Support.AsciiData")!;
        using var document = JsonDocument.Parse(stream);
        Languages = document.RootElement.GetProperty("languages").EnumerateObject().ToDictionary(language => language.Name, language => Map(language.Value), StringComparer.Ordinal);
        Merged = Map(document.RootElement.GetProperty("merged"));
        Banks = document.RootElement.GetProperty("banks").EnumerateObject().ToDictionary(bank => System.Convert.ToInt32(bank.Name, 16), bank => Bank(bank.Value));
    }
    private static Dictionary<int, string> Bank(JsonElement bank) => bank.ValueKind == JsonValueKind.Array
        ? bank.EnumerateArray().Select((value, index) => (index, value)).ToDictionary(entry => entry.index, entry => Wire(entry.value.GetString()!))
        : bank.EnumerateObject().ToDictionary(entry => int.Parse(entry.Name, System.Globalization.CultureInfo.InvariantCulture), entry => Wire(entry.Value.GetString()!));
    private static string Wire(string value) => Bytes.GetString(Encoding.UTF8.GetBytes(value));
    private static Dictionary<string, string> Map(JsonElement value) => value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 0
        ? new(StringComparer.Ordinal)
        : value.EnumerateObject().ToDictionary(entry => Wire(entry.Name), entry => Wire(entry.Value.GetString()!), StringComparer.Ordinal);
    private static bool Printable(string value) => value.All(ch => ch is >= ' ' and <= '~');
    private static bool Basic(string value) => value.All(ch => ch is '\t' or '\n' or '\r' or '\x10' or '\x13' or >= ' ' and <= '~');
    private static bool Invisible(char ch) => ch is <= '\x08' or '\x0b' or '\x0c' or >= '\x0e' and <= '\x1f' or '\x7f';
    private static string Language(string value)
    {
        value = string.Concat(value.Select(ch => ch is >= 'A' and <= 'Z' ? (char)(ch + 32) : ch)).Replace('-', '_');
        return Regex.Replace(value, @"(?<first>[a-z]+)_\k<first>", "$1", RegexOptions.CultureInvariant);
    }
    private static Node Trie(IEnumerable<KeyValuePair<string, string>> map)
    {
        var root = new Node();
        foreach (var (key, replacement) in map)
        {
            var node = root;
            foreach (var ch in key)
            {
                if (!node.Children.TryGetValue(ch, out var child)) node.Children[ch] = child = new Node();
                node = child;
            }
            node.Replacement = replacement;
        }
        return root;
    }
    private static string Replace(string value, Node root)
    {
        var result = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length;)
        {
            var node = root; string? replacement = null; var end = index;
            for (var next = index; next < value.Length && node.Children.TryGetValue(value[next], out node); next++)
                if (node.Replacement is not null) { replacement = node.Replacement; end = next + 1; }
            if (replacement is null) result.Append(value[index++]);
            else { result.Append(replacement); index = end; }
        }
        return result.ToString();
    }
    private static string RemoveInvalid(string value, out bool valid)
    {
        var input = Bytes.GetBytes(value);
        var result = new StringBuilder(input.Length);
        valid = true;
        for (var index = 0; index < input.Length;)
        {
            if (Rune.DecodeFromUtf8(input.AsSpan(index), out _, out var consumed) != OperationStatus.Done) { valid = false; index++; }
            else { result.Append(value, index, consumed); index += consumed; }
        }
        return result.ToString();
    }
    private static string Normalize(string value)
    {
        foreach (var codepoint in new[] { 8234, 8235, 8236, 8237, 8238, 8294, 8295, 8296, 8297 }) value = value.Replace(Wire(char.ConvertFromUtf32(codepoint)), "", StringComparison.Ordinal);
        foreach (var key in Languages[" "].Keys) value = value.Replace(key, " ", StringComparison.Ordinal);
        foreach (var (key, replacement) in Languages["msword"]) value = value.Replace(key, replacement, StringComparison.Ordinal);
        return value;
    }
    internal static byte[] Transliterate(ReadOnlySpan<byte> input, byte[]? unknown, bool strict) => Bytes.GetBytes(TransliterateValue(Bytes.GetString(input), unknown is null ? null : Bytes.GetString(unknown), strict));
    private static string TransliterateUnknownLanguage(string value) => TransliterateValue(value, null, false);
    private static string TransliterateValue(string value, string? unknown, bool strict)
    {
        if (Basic(value)) return value;
        lock (TransliterationSync) return TransliterateLocked(value, unknown, strict);
    }
    private static string TransliterateLocked(string value, string? unknown, bool strict)
    {
        var cacheKey = unknown is null ? "\0null" : "\x01" + unknown;
        var warmMaps = WarmMaps.Value ??= new(StringComparer.Ordinal);
        warmMaps.TryGetValue(cacheKey, out var warm);
        var warmApplied = false;
        _ = RemoveInvalid(value, out var originallyValid);
        if (unknown != "?" && warm is not null && originallyValid)
        {
            value = Replace(value, warm);
            if (value.All(ch => ch < 128 && !Invisible(ch))) return value;
            warmApplied = true;
        }
        var before = value;
        var cleaned = RemoveInvalid(value, out var valid);
        if (!valid) value = string.Concat(Normalize(cleaned).Where(ch => !Invisible(ch)));
        else if (unknown == "?" || value.Contains('\xc2') || value.Contains('\xe2') || value.Any(Invisible))
        {
            value = Normalize(value);
            value = string.Concat(value.Where(ch => !Invisible(ch)));
            value = Normalize(RemoveInvalid(value, out _));
        }
        if (value != before && Basic(value)) return value;
        if (strict)
        {
            before = value;
            value = Wire(IcuTransliteration.Transform(Encoding.UTF8.GetString(Bytes.GetBytes(value))));
            if (value != before && Basic(value)) return value;
        }
        if (!warmApplied && warm is not null)
        {
            value = Replace(value, warm);
            if (value.All(ch => ch < 128)) return value;
        }
        var bytes = Bytes.GetBytes(value);
        var replacements = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < bytes.Length;)
        {
            if (Rune.DecodeFromUtf8(bytes.AsSpan(index), out var rune, out var consumed) != OperationStatus.Done) { index++; continue; }
            if (rune.IsAscii) { index += consumed; continue; }
            var original = value.Substring(index, consumed);
            var replacement = Banks.TryGetValue(rune.Value >> 8, out var bank) && bank.TryGetValue(rune.Value & 255, out var mapped) ? mapped : null;
            if (replacement is null or "[?]" or "[?] ") { if (unknown is not null) replacements[original] = unknown; }
            else if (replacement != "" || unknown is not null) replacements[original] = replacement;
            index += consumed;
        }
        if (replacements.Count == 0) return value;
        if (warm is null) warmMaps[cacheKey] = warm = new Node();
        foreach (var (key, replacement) in replacements)
        {
            var node = warm;
            foreach (var ch in key)
            {
                if (!node.Children.TryGetValue(ch, out var child)) node.Children[ch] = child = new Node();
                node = child;
            }
            node.Replacement = replacement;
        }
        return Replace(value, warm);
    }
    internal static byte[] Convert(ReadOnlySpan<byte> input, string language)
    {
        ArgumentNullException.ThrowIfNull(language);
        var value = Bytes.GetString(input);
        if (Printable(value)) return input.ToArray();
        language = Language(language);
        _ = RemoveInvalid(value, out var valid);
        var known = Languages.TryGetValue(language, out var local);
        if (valid)
        {
            var map = new Dictionary<string, string>(Merged, StringComparer.Ordinal);
            if (local is not null) foreach (var (key, replacement) in local) map[key] = replacement;
            // Match portable-ascii's short-input filtering, including mixed ASCII/combining keys.
            if (value.Length <= 64)
            {
                var text = Encoding.UTF8.GetString(input);
                var chars = text.EnumerateRunes().Where(rune => rune.Value is < 32 or > 126).Select(rune => Wire(rune.ToString())).ToArray();
                var filtered = new Dictionary<string, string>(StringComparer.Ordinal);
                if (chars.Length == 1 && map.TryGetValue(chars[0], out var single)) filtered[chars[0]] = single;
                else if (chars.Length >= 2 && Regex.IsMatch(text, "[A-Za-z][\u0300-\u036f]", RegexOptions.CultureInvariant)) filtered = map;
                else
                {
                    for (var span = 5; span >= 2; span--)
                        for (var start = 0; start + span <= chars.Length; start++)
                        {
                            var key = string.Concat(chars.AsSpan(start, span));
                            if (map.TryGetValue(key, out var replacement)) filtered[key] = replacement;
                        }
                    foreach (var ch in chars) if (map.TryGetValue(ch, out var replacement)) filtered[ch] = replacement;
                }
                value = Replace(value, Trie(filtered));
            }
            else value = Replace(value, Maps.GetOrAdd(language, _ => Trie(map)));
        }
        if (!known) value = TransliterateUnknownLanguage(value);
        value = value.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
        return Bytes.GetBytes(string.Concat(value.Where(ch => ch is '\x10' or '\x13' or >= ' ' and <= '~')));
    }
}
