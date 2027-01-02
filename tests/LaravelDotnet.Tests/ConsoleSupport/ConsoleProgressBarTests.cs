using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

[Collection("Console progress")]
public sealed class ConsoleProgressBarTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","console-progress.json")));
        var index=0; foreach(var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++,row.GetRawText()];
    }
    [Theory,MemberData(nameof(Cases))]
    public void ProgressStateAndFramesMatchSymfony(int index,string reference)
    {
        _=index; using var document=JsonDocument.Parse(reference); var row=document.RootElement;
        using var buffer=new StringWriter {NewLine=row.GetProperty("newline").GetString()!};
        using var output=new OutputStyle(buffer) {Verbosity=(ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(),Decorated=row.GetProperty("decorated").GetBoolean()};
        using var bar=new ConsoleProgressBar(output,row.GetProperty("maximum").GetInt32(),0,terminalWidth:()=>row.GetProperty("columns").GetInt32());
        if(row.GetProperty("overwrite").ValueKind != JsonValueKind.Null) bar.Overwrite=row.GetProperty("overwrite").GetBoolean();
        if(row.GetProperty("frequency").ValueKind != JsonValueKind.Null) bar.RedrawFrequency=row.GetProperty("frequency").GetInt32();
        foreach(var pair in new Dictionary<string,string>{{"elapsed","1 s"},{"remaining","2 s"},{"estimated","3 s"},{"memory","16.0 MiB"}}) bar.SetPlaceholderFormatter(pair.Key,(_,_)=>pair.Value);
        bar.SetMessage("日"); if(row.GetProperty("maximum").GetInt32()==100) bar.SetFormat("%current%/%max% [%bar%]\n<info>%message%</info>");
        foreach(var frame in row.GetProperty("frames").EnumerateArray())
        {
            var action=frame.GetProperty("action");
            switch(action[0].GetString())
            {
                case "start": bar.Start(null,action[2].GetInt32()); break;
                case "advance": bar.Advance(action[1].GetInt32()); break;
                case "maximum": bar.SetMaxSteps(action[1].GetInt32()); break;
                case "progress": bar.SetProgress(action[1].GetInt32()); break;
                case "finish": bar.Finish(); break;
                case "clear": bar.Clear(); break;
                case "display": bar.Display(); break;
            }
            Assert.Equal(frame.GetProperty("output").GetString(),buffer.ToString()); buffer.GetStringBuilder().Clear();
            Assert.Equal(frame.GetProperty("progress").GetInt32(),bar.Progress); Assert.Equal(frame.GetProperty("maximum").GetInt32(),bar.MaxSteps);
            Assert.Equal(frame.GetProperty("percent").GetDouble(),bar.ProgressPercent); Assert.Equal(frame.GetProperty("offset").GetDouble(),bar.BarOffset); Assert.Equal(frame.GetProperty("width").GetInt32(),bar.BarWidth);
        }
    }
    [Fact]
    public void ResumedEstimatesUseInjectedClockAndLeaveWriterOpen()
    {
        var clock=new ManualClock(); using var buffer=new StringWriter(); using(var bar=new ConsoleProgressBar(buffer,1200,0,clock,()=>120))
        {
            bar.Start(null,599); bar.Advance(); clock.Advance(TimeSpan.FromSeconds(1)); Assert.Equal(1200,bar.Estimated); Assert.Equal(600,bar.Remaining); bar.Finish();
        }
        buffer.Write("open"); Assert.EndsWith("open",buffer.ToString());
    }
    private sealed class ManualClock:TimeProvider
    {
        private DateTimeOffset now=DateTimeOffset.UnixEpoch.AddDays(1);
        public override DateTimeOffset GetUtcNow()=>now;
        public void Advance(TimeSpan duration)=>now+=duration;
    }
    private static string Frame(string message)=>"\u001b[1G\u001b[2K"+message;
    private static string Osc(int state,int value)=>$"\u001b]9;4;{state};{value}\u001b\\";
    private static IEnumerable<int> Uncountable(int count) {for(var index=1;index<=count;index++) yield return index;}
    public static IEnumerable<object[]> WidthCases()
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","console-progress.json")));
        foreach(var row in document.RootElement.GetProperty("widths").EnumerateArray()) yield return [row.GetProperty("value").GetString()!, (int)Math.Clamp(row.GetProperty("width").GetDouble(),int.MinValue,int.MaxValue)];
    }
    [Theory,MemberData(nameof(WidthCases))]
    public void ConfiguredColumnsMatchNativeNumericConversion(string configured,int expected)=>Assert.Equal(expected,ConsoleTerminalWidth.Read(configured,()=>80));
    [Fact]
    public void GlobalAndInstancePlaceholdersAndNamedFormatsCompose()
    {
        using var buffer=new StringWriter(); using var bar=new ConsoleProgressBar(buffer,10,0,terminalWidth:()=>120);
        Func<ConsoleProgressBar,OutputStyle,string> global=(value,_) => (value.MaxSteps-value.Progress).ToString(System.Globalization.CultureInfo.InvariantCulture);
        ConsoleProgressBar.SetPlaceholderFormatterDefinition("remaining_steps",global); ConsoleProgressBar.SetFormatDefinition("native-custom-test","%remaining_steps%/%message%/%missing%");
        Assert.Same(global,ConsoleProgressBar.GetPlaceholderFormatterDefinition("remaining_steps"));
        bar.SetMessage("hello"); bar.SetFormat("native-custom-test"); bar.Start(); Assert.StartsWith("10/hello/%missing%",buffer.ToString());
        bar.SetPlaceholderFormatter("remaining_steps",(_,_)=>"override"); bar.Display(); Assert.Contains("override/hello/%missing%",buffer.ToString());
    }
    [Fact]
    public void ReadOnlyCollectionsAreCountedOnceWithoutPreEnumeration()
    {
        using var buffer=new StringWriter(); using var bar=new ConsoleProgressBar(buffer,0,0,terminalWidth:()=>120); var values=new CountedValues();
        Assert.Equal(new[]{1,2},bar.Iterate(values)); Assert.Equal(1,values.CountReads); Assert.Equal(1,values.Enumerations);
        var command=new Command(); command.SetOutput(buffer); var callbacks=new CountedValues();
        Assert.Same(callbacks,command.WithProgressBar(callbacks,(_,_,_)=>{})); Assert.Equal(1,callbacks.CountReads); Assert.Equal(1,callbacks.Enumerations);
    }
    private sealed class CountedValues:IReadOnlyCollection<int>
    {
        public int CountReads {get;private set;}
        public int Enumerations {get;private set;}
        public int Count {get {CountReads++; return 2;}}
        public IEnumerator<int> GetEnumerator() {Enumerations++; yield return 1; yield return 2;}
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()=>GetEnumerator();
    }
    [Fact]
    public void IterateCountablePortsOriginalFrames()
    {
        using var buffer=new StringWriter(); using var output=new OutputStyle(buffer) {Decorated=true}; using var bar=new ConsoleProgressBar(output,0,0,terminalWidth:()=>120);
        Assert.Equal(new[]{1,2},bar.Iterate(new[]{1,2}));
        Assert.Equal(" 0/2 [>---------------------------]   0%"+Osc(1,0)+Frame(" 1/2 [==============>-------------]  50%")+Osc(1,50)+Frame(" 2/2 [============================] 100%")+Osc(1,100)+Osc(0,0),buffer.ToString());
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UncountableIterationDropsEarlierInferredMaximum(bool emptyFirst)
    {
        using var buffer=new StringWriter(); using var output=new OutputStyle(buffer) {Decorated=true}; using var bar=new ConsoleProgressBar(output,0,0,terminalWidth:()=>120);
        Assert.Equal(emptyFirst?[]:new[]{1,2},bar.Iterate(emptyFirst?Array.Empty<int>():new[]{1,2})); buffer.GetStringBuilder().Clear();
        var count=emptyFirst?2:3; Assert.Equal(Enumerable.Range(1,count),bar.Iterate(Uncountable(count)));
        var expected=Frame("    0 [>---------------------------]")+Osc(3,0)+Frame("    1 [->--------------------------]")+Frame("    2 [-->-------------------------]");
        if(count==3) expected+=Frame("    3 [--->------------------------]");
        expected+=Frame("    "+count+" [============================]")+Osc(1,100)+Osc(0,0);
        Assert.Equal(expected,buffer.ToString());
    }
    [Fact]
    public void UncountableIterationKeepsExplicitMaximumAcrossRuns()
    {
        using var buffer=new StringWriter(); using var bar=new ConsoleProgressBar(buffer,10,0,terminalWidth:()=>120);
        Assert.Equal(new[]{1,2},bar.Iterate(Uncountable(2))); Assert.Equal(10,bar.MaxSteps);
        _=bar.Iterate(Uncountable(2)).ToArray(); Assert.Equal(10,bar.MaxSteps);
        _=bar.Iterate(new[]{1,2}).ToArray(); bar.SetMaxSteps(5); _=bar.Iterate(Uncountable(2)).ToArray(); Assert.Equal(5,bar.MaxSteps);
        _=bar.Iterate(new[]{1,2},3).ToArray(); _=bar.Iterate(Uncountable(2)).ToArray(); Assert.Equal(3,bar.MaxSteps);
    }
    [Fact]
    public void EmptyIterationHandlesDebugEstimatesWithoutAStartedBar()
    {
        using var buffer=new StringWriter(); using var bar=new ConsoleProgressBar(buffer,0,0,new ManualClock(),()=>120);
        bar.SetFormat("%current%/%max% [%bar%] %percent:3s%% %elapsed:6s%/%estimated:-6s%");
        Assert.Empty(bar.Iterate(Array.Empty<int>())); Assert.Equal(" 0/0 [============================] 100% < 1 ms/< 1 ms",buffer.ToString());
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithProgressBarPreservesCollectionValuesKeysAndIdentity(bool keyed)
    {
        var command=new Command(); using var buffer=new StringWriter(); command.SetOutput(buffer); var calls=0;
        if(keyed)
        {
            IReadOnlyDictionary<string,string> values=new Dictionary<string,string>{{"foo","a"},{"bar","b"},{"baz","c"}};
            Assert.Same(values,command.WithProgressBar(values,(value,bar,key)=> {Assert.Equal(values.ElementAt(calls).Key,key); Assert.Equal(values.ElementAt(calls).Value,value); Assert.Equal(calls++,bar.Progress);}));
        }
        else
        {
            var values=new[]{"a","b","c"};
            Assert.Same(values,command.WithProgressBar(values,(value,bar,key)=> {Assert.Equal(calls,key); Assert.Equal(values[calls],value); Assert.Equal(calls++,bar.Progress);}));
        }
        Assert.Equal(3,calls);
    }
    [Fact]
    public void WithProgressBarIntegerInvokesCallbackOnce()
    {
        var command=new Command(); using var buffer=new StringWriter(); command.SetOutput(buffer); var called=false;
        command.WithProgressBar(5,bar=> {Assert.Equal(5,bar.MaxSteps); Assert.Equal(0,bar.Progress); called=true;}); Assert.True(called);
        buffer.Write("open"); Assert.EndsWith("open",buffer.ToString());
    }
    [Fact]
    public void FailedCallbacksReleaseTheirProgressRegistrationAndPreserveOutput()
    {
        using var buffer=new StringWriter(); using var output=new OutputStyle(buffer) {Decorated=true}; var command=new Command(); command.SetOutput(output);
        var failure=new InvalidOperationException("callback"); Assert.Same(failure,Assert.Throws<InvalidOperationException>(()=>command.WithProgressBar(2,_=>throw failure)));
        Assert.Contains(Osc(0,0),buffer.ToString()); buffer.GetStringBuilder().Clear();
        using(var next=new ConsoleProgressBar(output,2,0,terminalWidth:()=>120)) {next.Start(); Assert.Contains(Osc(1,0),buffer.ToString()); Assert.DoesNotContain(Osc(3,0),buffer.ToString()); next.Finish();}
        buffer.Write("open"); Assert.EndsWith("open",buffer.ToString());
    }
    [Fact]
    public void FramesReachBufferedStreamsBeforeCallerFlushAndLeaveThemOpen()
    {
        using var stream=new MemoryStream(); using var writer=new StreamWriter(stream,new System.Text.UTF8Encoding(false),1024,leaveOpen:true);
        using(var bar=new ConsoleProgressBar(writer,2,0,terminalWidth:()=>120)) {bar.Start(); Assert.True(stream.Length>0); Assert.Contains("0/2",System.Text.Encoding.UTF8.GetString(stream.ToArray())); bar.Finish();}
        writer.Write("open"); writer.Flush(); Assert.EndsWith("open",System.Text.Encoding.UTF8.GetString(stream.ToArray()));
    }
    [Fact]
    public void ThrottlingUsesInjectedTimeAndCompletionBypassesTheLimit()
    {
        var clock=new ManualClock(); using var buffer=new StringWriter(); using var output=new OutputStyle(buffer) {Decorated=true};
        using var bar=new ConsoleProgressBar(output,0,0,clock,()=>120) {RedrawFrequency=1,MinSecondsBetweenRedraws=5,MaxSecondsBetweenRedraws=10};
        bar.Start(); var first=buffer.ToString(); bar.SetProgress(1); Assert.Equal(first,buffer.ToString());
        clock.Advance(TimeSpan.FromSeconds(10)); bar.SetProgress(2); Assert.Contains("    2 [-->-------------------------]",buffer.ToString());
        clock.Advance(TimeSpan.FromSeconds(20)); bar.SetProgress(3); Assert.Contains("    3 [--->------------------------]",buffer.ToString());
        bar.SetMaxSteps(4); bar.SetProgress(4); Assert.Contains("4/4 [============================] 100%",buffer.ToString()); bar.Finish();
    }
    [Fact]
    public void RemainingAndEstimatedPlaceholdersRequireAMaximum()
    {
        using var buffer=new StringWriter(); using var bar=new ConsoleProgressBar(buffer,0,0);
        bar.SetFormat("%remaining%"); Assert.Equal("Unable to display the remaining time if the maximum number of steps is not set.",Assert.Throws<InvalidOperationException>(()=>bar.Display()).Message);
        bar.SetFormat("%estimated%"); Assert.Equal("Unable to display the estimated time if the maximum number of steps is not set.",Assert.Throws<InvalidOperationException>(()=>bar.Display()).Message);
    }
    public static IEnumerable<object[]> SectionCases()
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","console-progress-sections.json")));
        var index=0; foreach(var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++,row.GetRawText()];
    }
    [Theory,MemberData(nameof(SectionCases))]
    public void ConcurrentSectionsAndTaskbarProgressMatchSymfony(int index,string reference)
    {
        _=index; using var document=JsonDocument.Parse(reference); var row=document.RootElement;
        using var buffer=new StringWriter {NewLine=row.GetProperty("newline").GetString()!};
        using var root=new OutputStyle(buffer) {Verbosity=(ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(),Decorated=row.GetProperty("decorated").GetBoolean()};
        var group=new ConsoleSections(root,()=>row.GetProperty("columns").GetInt32()); using var left=group.CreateSection(); using var right=group.CreateSection();
        left.MaxHeight=right.MaxHeight=row.GetProperty("height").GetInt32();
        using var a=new ConsoleProgressBar(left,3,0,terminalWidth:()=>row.GetProperty("columns").GetInt32()); using var b=new ConsoleProgressBar(right,5,0,terminalWidth:()=>row.GetProperty("columns").GetInt32());
        a.RedrawFrequency=b.RedrawFrequency=1; var format=row.GetProperty("multiline").GetBoolean()?"%current%/%max%\n<info>%message%</info>":"normal";
        a.SetFormat(format); b.SetFormat(format); a.SetMessage("left 日本"); b.SetMessage("right 😀");
        var pendingPauses=0;
        try { foreach(var frame in row.GetProperty("frames").EnumerateArray())
        {
            switch(frame.GetProperty("action").GetString())
            {
                case "a-start": a.Start(); break;
                case "b-start": b.Start(null,1); break;
                case "a-advance": a.Advance(); break;
                case "pause": ConsoleProgressBar.PauseAll(); pendingPauses++; break;
                case "resume": ConsoleProgressBar.ResumeAll(); pendingPauses--; break;
                case "b-advance": b.Advance(2); break;
                case "b-finish": b.Finish(); break;
                case "a-clear": a.Clear(); break;
                case "a-display": a.Display(); break;
                case "a-finish": a.Finish(); break;
            }
            Assert.Equal(frame.GetProperty("output").GetString(),buffer.ToString()); buffer.GetStringBuilder().Clear();
            Assert.Equal(frame.GetProperty("content")[0].GetString(),left.Content); Assert.Equal(frame.GetProperty("content")[1].GetString(),right.Content);
        } } finally {while(pendingPauses>0) {ConsoleProgressBar.ResumeAll(); pendingPauses--;}}
    }
}

[CollectionDefinition("Console progress",DisableParallelization=true)]
public sealed class ConsoleProgressCollection { }
