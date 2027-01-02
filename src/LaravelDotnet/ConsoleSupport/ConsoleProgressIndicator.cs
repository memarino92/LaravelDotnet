using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>A caller-driven indeterminate progress display over a non-owning output.</summary>
public sealed partial class ConsoleProgressIndicator
{
    private readonly TimeProvider clock;
    private readonly Func<long> memoryUsage;
    private readonly string? format;
    private readonly int interval;
    private readonly string[] values;
    private string finishedValue;
    private string? message;
    private long startTime, current;
    private double updateTime;
    private bool started, finished;
    private static readonly ConcurrentDictionary<string, Func<ConsoleProgressIndicator, string?>> formatters = new(StringComparer.Ordinal)
    {
        ["indicator"] = indicator => indicator.finished ? indicator.finishedValue : indicator.values[(int)(indicator.current % indicator.values.Length)],
        ["message"] = indicator => indicator.message,
        ["elapsed"] = indicator => ConsoleHelper.FormatTime(indicator.clock.GetUtcNow().ToUnixTimeSeconds() - indicator.startTime, 2),
        ["memory"] = indicator => ConsoleHelper.FormatMemory(indicator.memoryUsage()),
    };

    public ConsoleProgressIndicator(TextWriter output, string? format = null, int indicatorChangeInterval = 100,
        IEnumerable<string>? indicatorValues = null, string? finishedIndicatorValue = null,
        TimeProvider? timeProvider = null, Func<long>? memoryUsage = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        // Unlike a determinate progress bar, the native indicator keeps the supplied channel.
        Output = output as OutputStyle ?? new OutputStyle(output);
        clock = timeProvider ?? TimeProvider.System; this.memoryUsage = memoryUsage ?? (() => GC.GetTotalMemory(false));
        interval = indicatorChangeInterval; values = indicatorValues?.ToArray() ?? ["-", "\\", "|", "/"];
        if (values.Length < 2) throw new ArgumentException("Must have at least 2 indicator value characters.");
        if (values.Any(value => value is null)) throw new ArgumentException("Indicator values must be strings.", nameof(indicatorValues));
        finishedValue = finishedIndicatorValue ?? "✔";
        this.format = GetFormatDefinition(format ?? BestFormat()); startTime = clock.GetUtcNow().ToUnixTimeSeconds();
    }

    public OutputStyle Output { get; }
    public bool IsStarted => started;
    public bool IsFinished => finished;
    public long StartTime => startTime;
    public void SetMessage(string? value) { message = value; if (started) Display(); }
    public void Start(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (started) throw new InvalidOperationException("Progress indicator already started.");
        this.message = message; started = true; finished = false; startTime = clock.GetUtcNow().ToUnixTimeSeconds();
        updateTime = Milliseconds + interval; current = 0; Display();
    }
    public void Advance()
    {
        RequireStarted(); if (!Output.Decorated) return;
        var now = Milliseconds; if (now < updateTime) return;
        updateTime = now + interval; current = checked(current + 1); Display();
    }
    public void Finish(string message, string? finishedIndicator = null)
    {
        ArgumentNullException.ThrowIfNull(message); RequireStarted();
        if (finishedIndicator is not null) finishedValue = finishedIndicator;
        finished = true; this.message = message; Display();
        if (Output is not ConsoleSectionOutput) Output.WriteLine("");
        started = false;
    }

    public static string? GetFormatDefinition(string name) => name switch
    {
        "normal" => " %indicator% %message%", "normal_no_ansi" => " %message%",
        "verbose" => " %indicator% %message% (%elapsed:6s%)", "verbose_no_ansi" => " %message% (%elapsed:6s%)",
        "very_verbose" => " %indicator% %message% (%elapsed:6s%, %memory:6s%)", "very_verbose_no_ansi" => " %message% (%elapsed:6s%, %memory:6s%)",
        _ => null,
    };
    public static void SetPlaceholderFormatterDefinition(string name, Func<ConsoleProgressIndicator, string?> formatter)
    {
        ArgumentNullException.ThrowIfNull(name); ArgumentNullException.ThrowIfNull(formatter); formatters[name] = formatter;
    }
    public static Func<ConsoleProgressIndicator, string?>? GetPlaceholderFormatterDefinition(string name)
        => formatters.TryGetValue(name, out var formatter) ? formatter : null;
    private string BestFormat()
    {
        var name = Output.Verbosity switch { ConsoleVerbosity.Verbose => "verbose", ConsoleVerbosity.VeryVerbose or ConsoleVerbosity.Debug => "very_verbose", _ => "normal" };
        return name + (Output.Decorated ? "" : "_no_ansi");
    }
    private double Milliseconds => Math.Round((clock.GetUtcNow() - DateTimeOffset.UnixEpoch).TotalMilliseconds, MidpointRounding.AwayFromZero);
    private void RequireStarted() { if (!started) throw new InvalidOperationException("Progress indicator has not yet been started."); }
    private void Display()
    {
        if (Output.Verbosity == ConsoleVerbosity.Quiet) return;
        var text = Placeholder().Replace(format ?? "", match => GetPlaceholderFormatterDefinition(match.Groups[1].Value) is { } formatter ? formatter(this) ?? "" : match.Value);
        if (Output is ConsoleSectionOutput section) section.Overwrite(text);
        else if (Output.Decorated) { Output.Write("\r\u001b[2K"); Output.Write(text); }
        else Output.WriteLine(text);
    }
    [GeneratedRegex("%([a-z\\-_]+)(?:\\:([^%]+))?%", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();
}
