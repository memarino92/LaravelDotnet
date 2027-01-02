using System.Collections;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Laravel console view components over caller-owned streams.</summary>
public partial class ConsoleComponents
{
    private readonly OutputStyle output;
    private readonly Func<int> terminalWidth;
    private readonly TimeProvider clock;
    private readonly bool aware;
    public ConsoleComponents(TextWriter output,Func<int>? terminalWidth=null,TimeProvider? timeProvider=null,string? basePath=null,bool? newLineAware=null)
    {
        ArgumentNullException.ThrowIfNull(output); aware=newLineAware??(output is OutputStyle and not (BufferedOutput or ConsoleOutput or ConsoleSectionOutput));
        this.output=output as OutputStyle??new OutputStyle(output); this.terminalWidth=terminalWidth??ConsoleTerminalWidth.Read; clock=timeProvider??TimeProvider.System; BasePath=basePath;
    }
    public string? BasePath {get;set;}
    protected OutputStyle Output=>output;
    private string Mutate(object? text,bool punctuation)=> (string)ConsoleComponentMutators.EnsureRelativePaths(punctuation?ConsoleComponentMutators.EnsurePunctuation(ConsoleComponentMutators.EnsureDynamicContentIsHighlighted(text)):ConsoleComponentMutators.EnsureNoPunctuation(ConsoleComponentMutators.EnsureDynamicContentIsHighlighted(text)),BasePath)!;
    public void Info(object? text,ConsoleVerbosity verbosity=ConsoleVerbosity.Normal)=>Line("info",text,verbosity);
    public void Success(object? text,ConsoleVerbosity verbosity=ConsoleVerbosity.Normal)=>Line("success",text,verbosity);
    public void Warn(object? text,ConsoleVerbosity verbosity=ConsoleVerbosity.Normal)=>Line("warn",text,verbosity);
    public void Error(object? text,ConsoleVerbosity verbosity=ConsoleVerbosity.Normal)=>Line("error",text,verbosity);
    public virtual void Line(string style,object? text,ConsoleVerbosity verbosity=ConsoleVerbosity.Normal)
    {
        var (background,foreground)=style switch {"info"=>("blue","white"),"success"=>("green","white"),"warn"=>("yellow","black"),"error"=>("red","white"),_=>throw new ArgumentException($"Console line style [{style}] is not defined.",nameof(style))};
        var title=ConsoleComponentLayout.Element(ConsoleComponentLayout.Text(style)); title.PL=title.PR=1; title.Background=background; title.Foreground=foreground; title.Upper=true;
        var content=ConsoleComponentLayout.Element(ConsoleComponentLayout.Text(Mutate(text,true))); content.First=false; content.L=1;
        var root=ConsoleComponentLayout.Element(title,content); root.Block=true; root.L=root.R=2; root.T=aware?Math.Max(0,2-output.NewLinesWritten):1; root.B=1;
        Write(root,verbosity);
    }
    public virtual void Alert(object? text,ConsoleVerbosity verbosity=ConsoleVerbosity.Normal)
    {
        var root=ConsoleComponentLayout.Element(ConsoleComponentLayout.Text(Mutate(text,true))); root.Block=true; root.Full=true; root.L=root.R=2; root.PT=root.PB=1; root.T=1; root.Background="yellow"; root.Foreground="black"; root.Upper=true;
        Write(root,verbosity);
    }
    public virtual void BulletList(IEnumerable elements,ConsoleVerbosity verbosity=ConsoleVerbosity.Normal)
    {
        ArgumentNullException.ThrowIfNull(elements); if(elements is string) throw new ArgumentException("Bullet list elements must be a collection.",nameof(elements));
        IEnumerable<object?> values;
        if(elements is Collection collection)
        {
            foreach(var mutator in new Func<object?,object?>[] {ConsoleComponentMutators.EnsureDynamicContentIsHighlighted,ConsoleComponentMutators.EnsureNoPunctuation,value=>ConsoleComponentMutators.EnsureRelativePaths(value,BasePath)})
                foreach(var key in collection.All().Keys) collection[key]=mutator(collection[key]);
            values=collection.All().Values;
        }
        else values=Arr.IterableEntries(elements).Select(pair=>(object?)Mutate(pair.Value,false));
        var root=ConsoleComponentLayout.Element(); root.Block=true;
        foreach(var value in values)
        {
            var row=ConsoleComponentLayout.Element(ConsoleComponentLayout.Text("⇂ "+value)); row.Block=true; row.First=root.Children.Count==0; row.L=row.R=2; row.Foreground="gray"; root.Children.Add(row);
        }
        Write(root,verbosity);
    }
    public virtual void TwoColumnDetail(object? first,object? second=null,ConsoleVerbosity verbosity=ConsoleVerbosity.Normal)
    {
        var left=ConsoleComponentLayout.Element(ConsoleComponentLayout.Text(Mutate(first,false)));
        var dots=ConsoleComponentLayout.Element(); dots.Repeat=true; dots.Foreground="gray"; dots.L=1; dots.First=false;
        var root=ConsoleComponentLayout.Element(left,dots); root.Flex=true; root.L=root.R=2; root.Max=150;
        var value=(string)ConsoleComponentMutators.EnsureRelativePaths(ConsoleComponentMutators.EnsureDynamicContentIsHighlighted(second),BasePath)!;
        if(value!="") {var right=ConsoleComponentLayout.Element(ConsoleComponentLayout.Text(value)); right.L=1; right.First=false; root.Children.Add(right);}
        Write(root,verbosity);
    }
    public void Task(object? description,Func<object?>? task=null,ConsoleVerbosity verbosity=ConsoleVerbosity.Normal)=>new ConsoleTaskComponent(output,terminalWidth,clock,BasePath).Render(description,task,verbosity);
    public void Task<TResult>(object? description,Func<TResult> task,ConsoleVerbosity verbosity=ConsoleVerbosity.Normal)=>new ConsoleTaskComponent(output,terminalWidth,clock,BasePath).Render(description,task,verbosity);
    public ValueTask TaskAsync<TResult>(object? description,Func<CancellationToken,ValueTask<TResult>> task,ConsoleVerbosity verbosity=ConsoleVerbosity.Normal,CancellationToken cancellationToken=default)=>new ConsoleTaskComponent(output,terminalWidth,clock,BasePath).RenderAsync(description,task,verbosity,cancellationToken);
    private void Write(ConsoleComponentLayout.Node node,ConsoleVerbosity verbosity)=>output.WriteLine(new ConsoleComponentLayout(terminalWidth()).Render(node),(ConsoleOutputOptions)(int)verbosity);
}
