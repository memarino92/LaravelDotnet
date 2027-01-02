using System.Globalization;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

internal static class ConsoleTerminalWidth
{
    internal static int Read() => Read(Environment.GetEnvironmentVariable("COLUMNS"), Detect);
    internal static int Read(string? configured, Func<int> detect)
    {
        if(configured is null) return detect();
        var prefix=PhpNumber.NumericPrefix().Match(configured.Trim(' ','\t','\n','\r','\0','\u000b'));
        if(!prefix.Success || !double.TryParse(prefix.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out var value) || !double.IsFinite(value)) return 0;
        return (int)Math.Clamp(Math.Truncate(value),int.MinValue,int.MaxValue);
    }
    private static int Detect()
    {
        try {var width=Console.WindowWidth; return width>0?width:80;}
        catch(Exception error) when(error is IOException or InvalidOperationException or PlatformNotSupportedException) {return 80;}
    }
}
