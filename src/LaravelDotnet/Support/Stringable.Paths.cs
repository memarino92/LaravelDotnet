using System.Text;
using System.Text.Json;

namespace LaravelDotnet.Support;

public enum StringPathStyle { Native, Unix, Windows }

public partial class Stringable
{
    public Stringable Basename(string suffix = "", StringPathStyle style = StringPathStyle.Native) => Basename(Utf8.GetBytes(suffix), style);
    public Stringable Basename(ReadOnlySpan<byte> suffix, StringPathStyle style = StringPathStyle.Native) => New(PhpStringPath.Basename(value, suffix, style));
    public Stringable ClassBasename(StringPathStyle style = StringPathStyle.Native)
    {
        var path = ToBytes();
        for (var index = 0; index < path.Length; index++) if (path[index] == '\\') path[index] = (byte)'/';
        return New(PhpStringPath.Basename(path, [], style));
    }
    public Stringable Dirname(long levels = 1, StringPathStyle style = StringPathStyle.Native) => New(PhpStringPath.Dirname(value, levels, style));
    public (string Target, string? Method) ParseCallback(string? defaultMethod = null) => Str.ParseCallback(Text, defaultMethod);
    public (byte[] Target, byte[]? Method) ParseCallbackUtf8() => ParseCallbackBytes(null);
    public (byte[] Target, byte[]? Method) ParseCallbackUtf8(ReadOnlySpan<byte> defaultMethod) => ParseCallbackBytes(defaultMethod.ToArray());
    private (byte[] Target, byte[]? Method) ParseCallbackBytes(byte[]? fallback)
    {
        var result = Str.ParseCallback(Encoding.Latin1.GetString(value), fallback is null ? null : Encoding.Latin1.GetString(fallback));
        return (Encoding.Latin1.GetBytes(result.Target), result.Method is null ? null : Encoding.Latin1.GetBytes(result.Method));
    }
}

// PHP 8.4.29 path parsing (7d70f887545452179c543abf44c97d643498f62d).
// Copyright The PHP Group and Zend Technologies Ltd.; see LICENSE.php.md and LICENSE.zend.md.
internal static class PhpStringPath
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly (int First, int Last)[] DriveLetters = LoadDriveLetters();
    private static bool Windows(StringPathStyle style) => style switch
    {
        StringPathStyle.Native => OperatingSystem.IsWindows(), StringPathStyle.Windows => true, StringPathStyle.Unix => false,
        _ => throw new ArgumentOutOfRangeException(nameof(style))
    };
    internal static byte[] Basename(ReadOnlySpan<byte> value, ReadOnlySpan<byte> suffix, StringPathStyle style)
    {
        var windows = Windows(style);
        var start = -1; var end = 0; var component = 0; var fresh = true;
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '/' || windows && (value[index] == '\\' || value[index] == ':' && index == component + 1))
            {
                component = index + 1;
                fresh = true;
                continue;
            }
            if (fresh) { start = index; fresh = false; }
            end = index + 1;
        }
        if (start < 0) return [];
        var name = value[start..end];
        if (suffix.Length < name.Length && name.EndsWith(suffix)) name = name[..^suffix.Length];
        return name.ToArray();
    }
    internal static byte[] Dirname(ReadOnlySpan<byte> value, long levels, StringPathStyle style)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(levels, 1);
        var windows = Windows(style);
        var result = value.ToArray();
        do
        {
            var previous = result.Length;
            result = windows ? WindowsDirname(result) : UnixDirname(result);
            if (result.Length >= previous) break;
        } while (--levels > 0);
        return result;
    }
    private static byte[] UnixDirname(ReadOnlySpan<byte> value)
    {
        if (value.IsEmpty) return [];
        var end = value.Length - 1;
        while (end >= 0 && value[end] == '/') end--;
        if (end < 0) return "/"u8.ToArray();
        while (end >= 0 && value[end] != '/') end--;
        if (end < 0) return "."u8.ToArray();
        while (end >= 0 && value[end] == '/') end--;
        return end < 0 ? "/"u8.ToArray() : value[..(end + 1)].ToArray();
    }
    private static byte[] WindowsDirname(ReadOnlySpan<byte> value)
    {
        if (value.IsEmpty) return [];
        string path;
        try { path = Utf8.GetString(value); }
        catch (DecoderFallbackException) { path = DecodeWindowsFallback(value); }
        var drive = path.Length >= 2 && IsDriveLetter(path[0]) && path[1] == ':' ? 2 : 0;
        if (drive != 0 && value.Length == 2) return value.ToArray();
        var end = path.Length - 1;
        while (end >= drive && IsSlash(path[end])) end--;
        if (end < drive) return Prefix(value, drive, (byte)'\\');
        while (end >= drive && !IsSlash(path[end])) end--;
        if (end < drive) return Prefix(value, drive, (byte)'.');
        while (end >= drive && IsSlash(path[end])) end--;
        if (end < drive) return Prefix(value, drive, (byte)'\\');
        var parent = path[..(end + 1)];
        if (parent.StartsWith("\\\\?\\", StringComparison.Ordinal)) parent = parent[4..];
        return Utf8.GetBytes(parent);
    }
    private static bool IsSlash(char character) => character is '/' or '\\';
    private static byte[] Prefix(ReadOnlySpan<byte> value, int drive, byte last)
    {
        var result = new byte[drive + 1];
        value[..drive].CopyTo(result);
        result[drive] = last;
        return result;
    }
    private static bool IsDriveLetter(int point)
    {
        var low = 0; var high = DriveLetters.Length - 1;
        while (low <= high)
        {
            var middle = low + (high - low) / 2;
            var range = DriveLetters[middle];
            if (point < range.First) high = middle - 1;
            else if (point > range.Last) low = middle + 1;
            else return true;
        }
        return false;
    }
    private static (int, int)[] LoadDriveLetters()
    {
        using var stream = typeof(PhpStringPath).Assembly.GetManifestResourceStream("LaravelDotnet.Support.WindowsPathLetters")!;
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.GetProperty("letterRanges").EnumerateArray().Select(row => (row[0].GetInt32(), row[1].GetInt32())).ToArray();
    }
    private static string DecodeWindowsFallback(ReadOnlySpan<byte> value)
    {
        const string controls = "€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008dŽ\u008f\u0090‘’“”•–—˜™š›œ\u009džŸ";
        var characters = new char[value.Length];
        for (var index = 0; index < value.Length; index++) characters[index] = value[index] is >= 0x80 and <= 0x9f ? controls[value[index] - 0x80] : (char)value[index];
        return new string(characters);
    }
}
