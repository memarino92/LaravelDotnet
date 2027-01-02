using System.Globalization;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public enum ConsoleColorMode { Ansi4, Ansi8, Ansi24 }

/// <summary>ANSI foreground/background, ordered style options and optional OSC 8 hyperlinks.</summary>
public sealed class ConsoleFormatStyle : IConsoleFormatStyle
{
    private static readonly string[] Colors = ["black", "red", "green", "yellow", "blue", "magenta", "cyan", "white", "default", "gray", "bright-red", "bright-green", "bright-yellow", "bright-blue", "bright-magenta", "bright-cyan", "bright-white"];
    private static readonly Dictionary<string, (int Set, int Unset)> Options = new(StringComparer.Ordinal)
    { ["bold"] = (1, 22), ["underscore"] = (4, 24), ["blink"] = (5, 25), ["reverse"] = (7, 27), ["conceal"] = (8, 28) };
    private string foreground;
    private string background;
    private string[] options;
    private string prefix = "";
    private string suffix = "";
    private string? href;
    private bool? supportsHyperlinks;

    public ConsoleFormatStyle(string? foreground = null, string? background = null, IEnumerable<string>? options = null, ConsoleColorMode? colorMode = null, bool? supportsHyperlinks = null)
    {
        ColorMode = colorMode ?? DetectColorMode();
        this.foreground = NormalizeColor(foreground); this.background = NormalizeColor(background);
        this.options = options?.ToArray() ?? []; this.supportsHyperlinks = supportsHyperlinks;
        (prefix, suffix) = Sequences(this.foreground, this.background, this.options);
    }
    public ConsoleColorMode ColorMode { get; }
    public ConsoleFormatStyle SetForeground(string? color)
    {
        var value = NormalizeColor(color); var sequences = Sequences(value, background, options);
        foreground = value; (prefix, suffix) = sequences; return this;
    }
    public ConsoleFormatStyle SetBackground(string? color)
    {
        var value = NormalizeColor(color); var sequences = Sequences(foreground, value, options);
        background = value; (prefix, suffix) = sequences; return this;
    }
    public ConsoleFormatStyle SetOptions(IEnumerable<string> values)
    {
        ArgumentNullException.ThrowIfNull(values); var snapshot = values.ToArray(); var sequences = Sequences(foreground, background, snapshot);
        options = snapshot; (prefix, suffix) = sequences; return this;
    }
    public ConsoleFormatStyle SetOption(string option) => SetOptions(options.Append(option));
    public ConsoleFormatStyle UnsetOption(string option) => SetOptions(options.Where(value => value != option));
    public ConsoleFormatStyle SetHref(string url) { ArgumentNullException.ThrowIfNull(url); href = url; return this; }
    public ConsoleFormatStyle Clone() => new(foreground, background, options, ColorMode, supportsHyperlinks) { href = href };
    IConsoleFormatStyle IConsoleFormatStyle.Clone() => Clone();
    public string Apply(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        supportsHyperlinks ??= DetectHyperlinks();
        if (href is not null && supportsHyperlinks.Value) text = "\u001b]8;;" + href + "\u001b\\" + text + "\u001b]8;;\u001b\\";
        return prefix + text + suffix;
    }
    private (string Prefix, string Suffix) Sequences(string fg, string bg, string[] values)
    {
        var set = new List<string>(); var unset = new List<string>();
        var foregroundCode = Color(fg, false); var backgroundCode = Color(bg, true);
        if (foregroundCode.Length > 0) { set.Add(foregroundCode); unset.Add("39"); }
        if (backgroundCode.Length > 0) { set.Add(backgroundCode); unset.Add("49"); }
        foreach (var option in values.Distinct(StringComparer.Ordinal))
        {
            if (!Options.TryGetValue(option, out var codes)) throw new ArgumentException($"Invalid option specified: \"{option}\". Expected one of (bold, underscore, blink, reverse, conceal).");
            set.Add(codes.Set.ToString(CultureInfo.InvariantCulture)); unset.Add(codes.Unset.ToString(CultureInfo.InvariantCulture));
        }
        return (Escape(set), Escape(unset));
    }
    private string Color(string value, bool backgroundColor)
    {
        if (value.Length == 0) return "";
        if (value[0] == '#') return (backgroundColor ? "4" : "3") + ConvertHex(value, ColorMode);
        var index = Array.IndexOf(Colors, value);
        if (index < 0) throw new ArgumentException($"Invalid \"{value}\" color; expected one of ({string.Join(", ", Colors)}).");
        var code = index < 8 ? (backgroundColor ? 40 : 30) + index : index == 8 ? (backgroundColor ? 49 : 39) : (backgroundColor ? 100 : 90) + index - 9;
        return code.ToString(CultureInfo.InvariantCulture);
    }
    public static string ConvertHex(string value, ConsoleColorMode mode)
    {
        // Symfony Console AnsiColorMode; its 8-bit quantization credits AJ Alt's MIT-licensed colormath.
        ArgumentNullException.ThrowIfNull(value); var hex = value.Replace("#", "", StringComparison.Ordinal);
        if (hex.Length == 3) hex = string.Concat(hex.Select(character => new string(character, 2)));
        if (hex.Length != 6 || !hex.All(Uri.IsHexDigit)) throw new ArgumentException($"Invalid \"#{hex}\" color.");
        var rgb = int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture); var red = rgb >> 16; var green = rgb >> 8 & 255; var blue = rgb & 255;
        int Round(double number) => (int)Math.Round(number, MidpointRounding.AwayFromZero);
        return mode switch
        {
            ConsoleColorMode.Ansi4 => ((Round(blue / 255d) << 2) | (Round(green / 255d) << 1) | Round(red / 255d)).ToString(CultureInfo.InvariantCulture),
            ConsoleColorMode.Ansi8 => "8;5;" + (red == green && green == blue ? red < 8 ? 16 : red > 248 ? 231 : Round((red - 8d) / 247 * 24) + 232 : 16 + 36 * Round(red / 255d * 5) + 6 * Round(green / 255d * 5) + Round(blue / 255d * 5)).ToString(CultureInfo.InvariantCulture),
            ConsoleColorMode.Ansi24 => FormattableString.Invariant($"8;2;{red};{green};{blue}"),
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };
    }
    private static string NormalizeColor(string? color) => color is null or "" or "0" ? "" : color;
    private static string Escape(List<string> codes) => codes.Count == 0 ? "" : "\u001b[" + string.Join(';', codes) + "m";
    private static ConsoleColorMode DetectColorMode()
    {
        foreach (var variable in new[] { "COLORTERM", "TERM" })
        {
            var value = Environment.GetEnvironmentVariable(variable)?.ToLowerInvariant() ?? "";
            if (value.Contains("truecolor", StringComparison.Ordinal)) return ConsoleColorMode.Ansi24;
            if (value.Contains("256color", StringComparison.Ordinal)) return ConsoleColorMode.Ansi8;
        }
        return ConsoleColorMode.Ansi4;
    }
    private static bool DetectHyperlinks()
    {
        if (Environment.GetEnvironmentVariable("TERMINAL_EMULATOR") == "JetBrains-JediTerm" || Environment.GetEnvironmentVariable("IDEA_INITIAL_DIRECTORY") is not null) return false;
        var version = Environment.GetEnvironmentVariable("KONSOLE_VERSION");
        if (version is null or "" or "0") return true;
        var prefix = PhpNumber.NumericPrefix().Match(version);
        return prefix.Success && double.TryParse(prefix.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && Math.Truncate(number) > 201100;
    }
}
