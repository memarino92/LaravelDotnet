using System.Collections.Concurrent;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>A non-owning progress display with deterministic clock and terminal dependencies.</summary>
public sealed partial class ConsoleProgressBar : IDisposable
{
    public const string FormatNormal = "normal", FormatVerbose = "verbose", FormatVeryVerbose = "very_verbose", FormatDebug = "debug";
    private readonly TimeProvider clock;
    private readonly Func<int> terminalWidth;
    private readonly Func<long> memoryUsage;
    private readonly Dictionary<string, string> messages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Func<ConsoleProgressBar, OutputStyle, string>> placeholders = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, Func<ConsoleProgressBar, OutputStyle, string>> formatters = CreateFormatters();
    private static readonly ConcurrentDictionary<string, string> formats = CreateFormats();
    private static readonly Lock activeLock = new();
    private static readonly List<WeakReference<ConsoleProgressBar>> active = [];
    private static int pausedCount;
    private int barWidth = 28, step, startingStep, stepWidth, writeCount, lastDrawnStep;
    private int? max, lastDrawnMax, redrawFrequency = 1, oscState, oscPercent;
    private long startTime;
    private double percent, lastWriteTime, minimumRedraw, maximumRedraw = 1;
    private string? barCharacter, format, internalFormat, previousMessage;
    private string emptyBarCharacter = "-", progressCharacter = ">";
    private bool overwrite = true, maxInferred, disposed;
    public ConsoleProgressBar(TextWriter output, int max = 0, double minSecondsBetweenRedraws = 1d / 25,
        TimeProvider? timeProvider = null, Func<int>? terminalWidth = null, Func<long>? memoryUsage = null)
    {
        ArgumentNullException.ThrowIfNull(output); Output = output is ConsoleOutput channel ? channel.ErrorOutput : output as OutputStyle ?? new OutputStyle(output);
        clock = timeProvider ?? TimeProvider.System; this.terminalWidth = terminalWidth ?? ConsoleTerminalWidth.Read;
        this.memoryUsage = memoryUsage ?? (() => GC.GetTotalMemory(false)); SetMaxSteps(max);
        if(minSecondsBetweenRedraws > 0) { redrawFrequency = null; minimumRedraw = minSecondsBetweenRedraws; }
        if(!Output.Decorated) { overwrite = false; redrawFrequency = null; }
        startTime = NowSeconds;
    }
    public OutputStyle Output { get; }
    public long StartTime => startTime;
    public int MaxSteps => max ?? 0;
    public int Progress => step;
    public double ProgressPercent => percent;
    public int BarWidth { get => barWidth; set => barWidth = Math.Max(1, value); }
    public string BarCharacter { get => barCharacter ?? (max is not null ? "=" : emptyBarCharacter); set => barCharacter = value ?? throw new ArgumentNullException(nameof(value)); }
    public string EmptyBarCharacter { get => emptyBarCharacter; set => emptyBarCharacter = value ?? throw new ArgumentNullException(nameof(value)); }
    public string ProgressCharacter { get => progressCharacter; set => progressCharacter = value ?? throw new ArgumentNullException(nameof(value)); }
    public bool Overwrite { get => overwrite; set => overwrite = value; }
    public int? RedrawFrequency { get => redrawFrequency; set => redrawFrequency = value is null ? null : Math.Max(1, value.Value); }
    public double MinSecondsBetweenRedraws { get => minimumRedraw; set => minimumRedraw = value; }
    public double MaxSecondsBetweenRedraws { get => maximumRedraw; set => maximumRedraw = value; }
    public double BarOffset => Math.Floor(max is not null ? percent * barWidth : (redrawFrequency is null ? (int)(Math.Min(5, barWidth / 15d) * writeCount) : step) % barWidth);
    public double Estimated => step == 0 || step == startingStep ? 0 : Math.Round((NowSeconds - startTime) / (double)(step - startingStep) * (max ?? 0), MidpointRounding.AwayFromZero);
    public double Remaining => step == 0 || step == startingStep ? 0 : Math.Round((NowSeconds - startTime) / (double)(step - startingStep) * ((max ?? 0) - step), MidpointRounding.AwayFromZero);
    private long NowSeconds => clock.GetUtcNow().ToUnixTimeSeconds();
    private double Now => (clock.GetUtcNow() - DateTimeOffset.UnixEpoch).TotalSeconds;
    public static void SetFormatDefinition(string name, string value) { ArgumentNullException.ThrowIfNull(name); ArgumentNullException.ThrowIfNull(value); formats[name] = value; }
    public static string? GetFormatDefinition(string name) => formats.TryGetValue(name, out var value) ? value : null;
    public static void SetPlaceholderFormatterDefinition(string name, Func<ConsoleProgressBar, OutputStyle, string> formatter) { ArgumentNullException.ThrowIfNull(formatter); formatters[name] = formatter; }
    public static Func<ConsoleProgressBar, OutputStyle, string>? GetPlaceholderFormatterDefinition(string name) => formatters.TryGetValue(name, out var value) ? value : null;
    public void SetPlaceholderFormatter(string name, Func<ConsoleProgressBar, OutputStyle, string> formatter) { ArgumentNullException.ThrowIfNull(formatter); placeholders[name] = formatter; }
    public Func<ConsoleProgressBar, OutputStyle, string>? GetPlaceholderFormatter(string name) => placeholders.TryGetValue(name, out var value) ? value : GetPlaceholderFormatterDefinition(name);
    public void SetMessage(string message, string name = "message") { ArgumentNullException.ThrowIfNull(message); messages[name] = message; }
    public string? GetMessage(string name = "message") => messages.TryGetValue(name, out var message) ? message : null;
    public void SetFormat(string value) { ArgumentNullException.ThrowIfNull(value); format = null; internalFormat = value; }
    public void SetMaxSteps(int? value)
    {
        if(value == 0) value = null;
        format = null; maxInferred = false; max = value is null ? null : Math.Max(0, value.Value);
        stepWidth = max is null ? 4 : ConsoleHelper.Width(max.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        percent = max is null ? 0 : max == 0 ? 1 : Math.Min(1, step / (double)max.Value);
    }
    public void Start(int? maximum = null, int startAt = 0)
    {
        ObjectDisposedException.ThrowIf(disposed, this); startAt = Math.Max(0, startAt); startTime = NowSeconds; step = startingStep = startAt;
        if(maximum is not null) SetMaxSteps(maximum); else if(maxInferred) SetMaxSteps(null);
        if(max is > 0 && startAt > max) max = startAt;
        percent = startAt == 0 ? 0 : max is null ? 0 : max == 0 ? 1 : startAt / (double)max.Value;
        if(Output.Decorated) Register(); Display();
    }
    public void Advance(int count = 1) => SetProgress(checked(step + count));
    public void SetProgress(int value)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if(max is > 0 && value > max) max = value; else if(value < 0) value = 0;
        var frequency = redrawFrequency ?? ((max ?? 10) / 10d);
        var previousPeriod = frequency != 0 ? (int)(step / frequency) : 0; var currentPeriod = frequency != 0 ? (int)(value / frequency) : 0;
        step = value; percent = max is null ? 0 : max == 0 ? 1 : step / (double)max.Value;
        var interval = Now - lastWriteTime;
        if(max == step) { Display(); return; }
        if(interval < minimumRedraw) return;
        if(previousPeriod != currentPeriod || interval >= maximumRedraw) Display();
    }
    public void Finish()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if(max is > 0 && step > max) max = step;
        var previousMax = max;
        if(max is null) { max = step; percent = 1; maxInferred = true; }
        if(step == max && !overwrite && lastDrawnStep == step && (lastDrawnMax == previousMax || lastDrawnMax == max)) lastDrawnMax = max;
        else SetProgress(max ?? step);
        Unregister(); ResetOsc();
    }
    public IEnumerable<T> Iterate<T>(IEnumerable<T> values, int? maximum = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        return IterateCore(values, maximum);
    }
    private IEnumerable<T> IterateCore<T>(IEnumerable<T> values, int? maximum)
    {
        if(maximum == 0) maximum = null;
        var inferred = false;
        if(maximum is null && TryCount(values, out var count)) { maximum = count; inferred = true; }
        if(maximum == 0) { max = 0; stepWidth = 2; maxInferred = true; Finish(); yield break; }
        Start(maximum); maxInferred = inferred;
        foreach(var value in values) { yield return value; Advance(); }
        Finish();
    }
    public void Display()
    {
        ObjectDisposedException.ThrowIf(disposed, this); if(Output.Verbosity == ConsoleVerbosity.Quiet) return;
        EnsureFormat(); WriteFrame(BuildLine()); lastDrawnStep = step; lastDrawnMax = max; WriteOsc();
    }
    public void Clear()
    {
        ObjectDisposedException.ThrowIf(disposed, this); if(!overwrite) return;
        EnsureFormat(); WriteFrame(""); Unregister(); ResetOsc();
    }
    private static List<ConsoleProgressBar> ActiveBars()
    {
        lock(activeLock)
        {
            var result = new List<ConsoleProgressBar>();
            for(var index = active.Count - 1; index >= 0; index--) if(active[index].TryGetTarget(out var bar)) result.Add(bar); else active.RemoveAt(index);
            result.Reverse(); return result;
        }
    }
    private void Register() { lock(activeLock) { if(!ActiveBars().Contains(this)) active.Add(new(this)); } }
    private void Unregister() { lock(activeLock) active.RemoveAll(reference => !reference.TryGetTarget(out var bar) || ReferenceEquals(bar, this)); }
    public static void PauseAll() { lock(activeLock) { if(++pausedCount != 1) return; } foreach(var bar in ActiveBars()) bar.WriteOsc(); }
    public static void ResumeAll() { lock(activeLock) { if(--pausedCount != 0) return; } foreach(var bar in ActiveBars()) bar.WriteOsc(); }
    private void WriteOsc()
    {
        if(!Output.Decorated) return;
        var state = max is null ? 3 : 1; var progress = max is null ? 0 : (int)Math.Floor(Math.Clamp(percent, 0, 1) * 100);
        if(state == 1 && ActiveBars().Count > 1) { state = 3; progress = 0; }
        if(pausedCount > 0) state = 4;
        if(oscState == state && oscPercent == progress) return;
        oscState = state; oscPercent = progress; WriteTerminal($"\u001b]9;4;{state};{progress}\u001b\\");
    }
    private void ResetOsc()
    {
        if(oscState is null) return; oscState = oscPercent = null;
        var others = ActiveBars(); if(others.Count > 0) { foreach(var bar in others) bar.WriteOsc(); return; }
        if(Output.Decorated) WriteTerminal("\u001b]9;4;0;0\u001b\\");
    }
    public void Dispose() { if(disposed) return; Unregister(); ResetOsc(); disposed = true; }
    internal void Abandon() { if(disposed) return; Unregister(); disposed = true; }
    internal static bool TryCount<T>(IEnumerable<T> values, out int count)
    {
        if(values is IReadOnlyCollection<T> collection) { count = collection.Count; return true; }
        return values.TryGetNonEnumeratedCount(out count);
    }
}
