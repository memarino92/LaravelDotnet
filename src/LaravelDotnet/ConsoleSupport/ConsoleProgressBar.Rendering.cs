using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleProgressBar
{
    private static readonly Regex Placeholder = new(@"%([A-Za-z\-_]+)(?:\:([^%]+))?%", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static readonly Regex Padding = new(@"^(?<left>-)?(?<zero>0)?(?<width>[0-9]*)(?:\.(?<precision>[0-9]+))?(?<type>[sdf])$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static System.Collections.Concurrent.ConcurrentDictionary<string, string> CreateFormats() => new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["normal"] = " %current%/%max% [%bar%] %percent:3s%%", ["normal_nomax"] = " %current% [%bar%]",
        ["verbose"] = " %current%/%max% [%bar%] %percent:3s%% %elapsed:6s%", ["verbose_nomax"] = " %current% [%bar%] %elapsed:6s%",
        ["very_verbose"] = " %current%/%max% [%bar%] %percent:3s%% %elapsed:6s%/%estimated:-6s%", ["very_verbose_nomax"] = " %current% [%bar%] %elapsed:6s%",
        ["debug"] = " %current%/%max% [%bar%] %percent:3s%% %elapsed:6s%/%estimated:-6s% %memory:6s%", ["debug_nomax"] = " %current% [%bar%] %elapsed:6s% %memory:6s%",
    }, StringComparer.Ordinal);
    private static System.Collections.Concurrent.ConcurrentDictionary<string, Func<ConsoleProgressBar, OutputStyle, string>> CreateFormatters() => new(new Dictionary<string, Func<ConsoleProgressBar, OutputStyle, string>>(StringComparer.Ordinal)
    {
        ["bar"] = (bar, output) =>
        {
            var completed = (int)bar.BarOffset; var display = Repeat(bar.BarCharacter, completed);
            if(completed < bar.barWidth)
            {
                var empty = bar.barWidth - completed - ConsoleHelper.Length(ConsoleHelper.RemoveDecoration(output.Formatter, bar.progressCharacter));
                display += bar.progressCharacter + Repeat(bar.emptyBarCharacter, Math.Max(0, empty));
            }
            return display;
        },
        ["elapsed"] = (bar, _) => ConsoleHelper.FormatTime(bar.NowSeconds - bar.startTime, 2),
        ["remaining"] = (bar, _) => bar.max is null ? throw new InvalidOperationException("Unable to display the remaining time if the maximum number of steps is not set.") : ConsoleHelper.FormatTime(bar.Remaining, 2),
        ["estimated"] = (bar, _) => bar.max is null ? throw new InvalidOperationException("Unable to display the estimated time if the maximum number of steps is not set.") : ConsoleHelper.FormatTime(bar.Estimated, 2),
        ["memory"] = (bar, _) => ConsoleHelper.FormatMemory(bar.memoryUsage()),
        ["current"] = (bar, _) => bar.step.ToString(CultureInfo.InvariantCulture).PadLeft(bar.stepWidth),
        ["max"] = (bar, _) => bar.MaxSteps.ToString(CultureInfo.InvariantCulture),
        ["percent"] = (bar, _) => Math.Floor(bar.percent * 100).ToString(CultureInfo.InvariantCulture),
    }, StringComparer.Ordinal);
    private static string Repeat(string text, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count); if(count == 0 || text.Length == 0) return "";
        var result = new StringBuilder(checked(text.Length * count)); for(var index = 0; index < count; index++) result.Append(text); return result.ToString();
    }
    private void EnsureFormat()
    {
        if(format is not null) return;
        var name = Arr.Truthy(internalFormat) ? internalFormat! : Output.Verbosity switch
        {
            ConsoleVerbosity.Verbose => FormatVerbose, ConsoleVerbosity.VeryVerbose => FormatVeryVerbose, ConsoleVerbosity.Debug => FormatDebug, _ => FormatNormal,
        };
        format = max is null or 0 && GetFormatDefinition(name + "_nomax") is { } noMax ? noMax : GetFormatDefinition(name) ?? name;
    }
    private string BuildLine()
    {
        string Replace(Match match)
        {
            var name = match.Groups[1].Value; string text;
            if(GetPlaceholderFormatter(name) is { } callback) text = callback(this, Output);
            else if(messages.TryGetValue(name, out var message)) text = message;
            else return match.Value;
            return match.Groups[2].Success ? FormatPlaceholder(text, match.Groups[2].Value) : text;
        }
        var line = Placeholder.Replace(format!, Replace);
        var width = line.Split('\n').Max(part => ConsoleHelper.Width(ConsoleHelper.RemoveDecoration(Output.Formatter, part.TrimEnd('\r'))));
        var columns = terminalWidth(); if(width <= columns) return line;
        BarWidth = (int)Math.Clamp((long)barWidth - width + columns,1,int.MaxValue); return Placeholder.Replace(format!, Replace);
    }
    private static string FormatPlaceholder(string text, string specification)
    {
        var match = Padding.Match(specification); if(!match.Success) throw new ArgumentException($"Unsupported progress placeholder format \"{specification}\".");
        var type = match.Groups["type"].Value; var precision = match.Groups["precision"].Success ? int.Parse(match.Groups["precision"].Value, CultureInfo.InvariantCulture) : (int?)null;
        if(type != "s")
        {
            var prefix = PhpNumber.NumericPrefix().Match(text); var value = prefix.Success ? double.Parse(prefix.Value, CultureInfo.InvariantCulture) : 0;
            text = type == "d" ? Math.Truncate(value).ToString("0", CultureInfo.InvariantCulture) : value.ToString("F" + (precision ?? 6).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }
        else if(precision is { } limit && Encoding.UTF8.GetByteCount(text) > limit) text = Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text).AsSpan(0, limit));
        var width = match.Groups["width"].Length > 0 ? int.Parse(match.Groups["width"].Value, CultureInfo.InvariantCulture) : 0;
        var count = Math.Max(0, width - Encoding.UTF8.GetByteCount(text)); var pad = new string(match.Groups["zero"].Success ? '0' : ' ', count);
        return match.Groups["left"].Success ? text + pad : pad + text;
    }
    private IConsoleProgressSection? Section
    {
        get
        {
            TextWriter writer = Output;
            while(true) { if(writer is IConsoleProgressSection section) return section; if(writer is not OutputStyle style) return null; writer = style.GetOutput(); }
        }
    }
    private void WriteTerminal(string text)
    {
        if(Section is { } section) section.WriteTerminal(text); else Output.Write(text);
        Output.Flush();
    }
    private void WriteFrame(string message)
    {
        if(previousMessage == message) return;
        var original = message;
        if(overwrite && previousMessage is not null)
        {
            if(Section is { } section)
            {
                var lines = previousMessage.Split('\n'); var count = lines.Length;
                if(ConsoleHelper.RemoveDecoration(Output.Formatter, lines[^1]).Length == 0) count--;
                section.Clear(count);
            }
            else
            {
                for(var index = 0; index < previousMessage.Count(character => character == '\n'); index++) { Output.Write("\u001b[1G"); Output.Write("\u001b[2K"); Output.Write("\u001b[1A"); }
                Output.Write("\u001b[1G"); Output.Write("\u001b[2K");
            }
        }
        else if(!overwrite && previousMessage is not null) message = Output.NewLine + message;
        previousMessage = original; lastWriteTime = Now; Output.Write(message); Output.Flush(); writeCount++;
    }
}

internal interface IConsoleProgressSection
{
    void Clear(int? lines = null);
    void WriteTerminal(string text);
}
