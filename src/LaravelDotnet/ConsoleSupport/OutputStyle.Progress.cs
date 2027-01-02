namespace LaravelDotnet.ConsoleSupport;

public partial class OutputStyle
{
    private ConsoleProgressBar? styleProgressBar;
    public bool? UseShadedProgressCharacters { get; set; }

    public virtual ConsoleProgressBar CreateProgressBar(int maximum = 0, string? format = null)
    {
        var channel = output as ConsoleOutput ?? this as ConsoleOutput;
        var writer = channel is not null ? channel : output is OutputStyle style ? style : new StyleHelperOutput(this);
        var bar = new ConsoleProgressBar(writer, maximum, terminalWidth: terminalWidth);
        if (UseShadedProgressCharacters ?? (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("TERM_PROGRAM") == "Hyper"))
        {
            bar.EmptyBarCharacter = "░"; bar.ProgressCharacter = ""; bar.BarCharacter = "▓";
        }
        if (format is not null) bar.SetFormat(format);
        return bar;
    }

    public void ProgressStart(int maximum = 0, string? format = null)
    {
        var bar = CreateProgressBar(maximum, format);
        styleProgressBar?.Abandon(); styleProgressBar = bar; bar.Start();
    }
    public void ProgressAdvance(int step = 1) => GetStyleProgressBar().Advance(step);
    public void ProgressFinish()
    {
        var bar = GetStyleProgressBar(); bar.Finish(); NewLines(2); styleProgressBar = null; bar.Dispose();
    }
    private ConsoleProgressBar GetStyleProgressBar() => styleProgressBar ?? throw new InvalidOperationException("The ProgressBar is not started.");

    public IEnumerable<T> ProgressIterate<T>(IEnumerable<T> values, int? maximum = null, string? format = null)
    {
        ArgumentNullException.ThrowIfNull(values); return ProgressIterateCore(values, maximum, format);
    }
    private IEnumerable<T> ProgressIterateCore<T>(IEnumerable<T> values, int? maximum, string? format)
    {
        var bar = CreateProgressBar(0, format);
        try { foreach (var value in bar.Iterate(values, maximum)) yield return value; NewLines(2); }
        finally { bar.Abandon(); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { styleProgressBar?.Dispose(); styleProgressBar = null; }
        base.Dispose(disposing);
    }
}
