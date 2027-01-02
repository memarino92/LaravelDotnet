using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LaravelDotnet.ConsoleSupport;

public enum ConsoleTaskResult { Success=1, Failure=2, Skipped=3 }

/// <summary>Renders a timed task over a caller-owned console output.</summary>
public class ConsoleTaskComponent
{
    private static readonly Regex WidthMarkup = new(@"\<[\w=#/;,:.&,%?]+\>|\x1b\[\d+m",RegexOptions.ECMAScript|RegexOptions.CultureInvariant,TimeSpan.FromSeconds(2));
    private readonly OutputStyle output;
    private readonly TimeProvider clock;
    private readonly Func<int> terminalWidth;
    public ConsoleTaskComponent(TextWriter output,Func<int>? terminalWidth=null,TimeProvider? timeProvider=null,string? basePath=null)
    {
        ArgumentNullException.ThrowIfNull(output); this.output=output as OutputStyle??new OutputStyle(output);
        this.terminalWidth=terminalWidth??ConsoleTerminalWidth.Read; clock=timeProvider??TimeProvider.System; BasePath=basePath;
    }
    public string? BasePath {get;set;}
    public void Render<TResult>(object? description,Func<TResult> task,ConsoleVerbosity verbosity=ConsoleVerbosity.Normal)
    {
        ArgumentNullException.ThrowIfNull(task); Render(description,(Func<object?>)(()=>task()),verbosity);
    }
    public void Render(object? description,Func<object?>? task=null,ConsoleVerbosity verbosity=ConsoleVerbosity.Normal)
    {
        var width=Begin(description,verbosity); var start=clock.GetTimestamp(); object? result=ConsoleTaskResult.Failure;
        try {result=task is null?ConsoleTaskResult.Success:task();}
        finally {Finish(width,result,task is null?"":" "+RunTimeForHumans(clock.GetElapsedTime(start)),verbosity);}
    }
    public async ValueTask RenderAsync(object? description,Func<CancellationToken,ValueTask<object?>> task,ConsoleVerbosity verbosity=ConsoleVerbosity.Normal,CancellationToken cancellationToken=default)
    {
        ArgumentNullException.ThrowIfNull(task); cancellationToken.ThrowIfCancellationRequested();
        var (text,width)=Prepare(description);
        await output.WriteWithOptionsAsync(("  "+text+" ").AsMemory(),false,(ConsoleOutputOptions)(int)verbosity,cancellationToken).ConfigureAwait(false);
        var start=clock.GetTimestamp(); object? result=ConsoleTaskResult.Failure;
        try {result=await task(cancellationToken).ConfigureAwait(false);}
        finally
        {
            var (dots,runtime,status)=FinishMessages(width,result," "+RunTimeForHumans(clock.GetElapsedTime(start)));
            foreach(var message in new[]{dots,runtime}) await output.WriteWithOptionsAsync(message.AsMemory(),false,(ConsoleOutputOptions)(int)verbosity).ConfigureAwait(false);
            await output.WriteWithOptionsAsync(status.AsMemory(),true,(ConsoleOutputOptions)(int)verbosity).ConfigureAwait(false);
        }
    }
    public ValueTask RenderAsync<TResult>(object? description,Func<CancellationToken,ValueTask<TResult>> task,ConsoleVerbosity verbosity=ConsoleVerbosity.Normal,CancellationToken cancellationToken=default)
    {
        ArgumentNullException.ThrowIfNull(task);
        Func<CancellationToken,ValueTask<object?>> adapter=async token=>(object?)await task(token).ConfigureAwait(false);
        return RenderAsync(description,adapter,verbosity,cancellationToken);
    }
    private int Begin(object? description,ConsoleVerbosity verbosity)
    {
        var (text,width)=Prepare(description); output.WriteMessage("  "+text+" ",false,verbosity); return width;
    }
    private (string Text,int Width) Prepare(object? description)
    {
        var text=(string)ConsoleComponentMutators.EnsureRelativePaths(ConsoleComponentMutators.EnsureNoPunctuation(ConsoleComponentMutators.EnsureDynamicContentIsHighlighted(description)),BasePath)!;
        return (text,WidthMarkup.Replace(text,"").EnumerateRunes().Count());
    }
    private void Finish(int descriptionWidth,object? result,string runtime,ConsoleVerbosity verbosity)
    {
        var (dots,timing,status)=FinishMessages(descriptionWidth,result,runtime);
        output.WriteMessage(dots,false,verbosity); output.WriteMessage(timing,false,verbosity); output.WriteLine(status,(ConsoleOutputOptions)(int)verbosity);
    }
    private (string Dots,string Timing,string Status) FinishMessages(int descriptionWidth,object? result,string runtime)
    {
        var dots=(int)Math.Max((long)Math.Min(terminalWidth(),150)-descriptionWidth-runtime.EnumerateRunes().Count()-10,0);
        var code=result is ConsoleTaskResult status?(int)status:result is byte or sbyte or short or ushort or int or uint or long or ulong?Convert.ToDecimal(result,CultureInfo.InvariantCulture):-1;
        return (string.Concat(Enumerable.Repeat("<fg=gray>.</>",dots)),"<fg=gray>"+runtime+"</>",code switch {2=>" <fg=red;options=bold>FAIL</>",3=>" <fg=yellow;options=bold>SKIPPED</>",_=>" <fg=green;options=bold>DONE</>"});
    }
    protected virtual string RunTimeForHumans(TimeSpan elapsed)=>FormatRunTime(elapsed);
    public static string FormatRunTime(TimeSpan elapsed)
    {
        var milliseconds=elapsed.TotalMilliseconds;
        if(milliseconds<=1000) return decimal.Round((decimal)milliseconds,2,MidpointRounding.AwayFromZero).ToString("N2",CultureInfo.InvariantCulture)+"ms";
        var seconds=(long)Math.Floor(milliseconds/1000); var parts=new List<string>();
        foreach(var (unit,one,many) in new (long,string,string)[] {(29030400,"yr","yrs"),(2419200,"mo","mos"),(604800,"w","w"),(86400,"d","d"),(3600,"h","h"),(60,"m","m"),(1,"s","s")})
        {
            var count=seconds/unit; seconds%=unit; if(count>0) parts.Add(count.ToString(CultureInfo.InvariantCulture)+(count==1?one:many));
        }
        return string.Join(" ",parts);
    }
}
