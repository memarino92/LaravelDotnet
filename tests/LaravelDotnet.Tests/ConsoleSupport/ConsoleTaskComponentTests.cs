using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleTaskComponentTests
{
    private sealed class Clock : TimeProvider
    {
        public long Timestamp;
        public override long TimestampFrequency=>TimeSpan.TicksPerSecond;
        public override long GetTimestamp()=>Timestamp;
    }
    private static IEnumerable<object[]> Read(string property)
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","console-task-components.json")));
        foreach(var item in document.RootElement.GetProperty(property).EnumerateArray()) yield return [item.GetRawText()];
    }
    public static IEnumerable<object[]> Cases()=>Read("cases");
    public static IEnumerable<object[]> Mutators()=>Read("mutators");
    public static IEnumerable<object[]> Runtimes()=>Read("runtimes");
    private static object? Scalar(JsonElement value)=>value.ValueKind switch {JsonValueKind.Null=>null,JsonValueKind.True=>true,JsonValueKind.False=>false,JsonValueKind.Number=>value.TryGetInt64(out var integer)?(object)integer:value.GetDouble(),_=>value.GetString()};
    [Theory,MemberData(nameof(Cases))]
    public void TasksMatchPinnedLaravelRenderingAndTracking(string reference)
    {
        using var document=JsonDocument.Parse(reference); var row=document.RootElement; var clock=new Clock();
        using var buffer=new StringWriter {NewLine=row.GetProperty("newline").GetString()!};
        using var output=new OutputStyle(buffer) {Verbosity=(ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(),Formatter=new ConsoleFormatter(row.GetProperty("decorated").GetBoolean(),colorMode:ConsoleColorMode.Ansi4,supportsHyperlinks:false)};
        var component=new ConsoleTaskComponent(output,()=>row.GetProperty("width").GetInt32(),clock,row.GetProperty("basePath").GetString()); var called=0; string? error=null;
        var kind=row.GetProperty("kind").GetString();
        Func<object?>? callback=kind=="none"?null:()=> {
            called++; clock.Timestamp=TimeSpan.FromMilliseconds(row.GetProperty("milliseconds").GetDouble()).Ticks;
            return kind switch {"success"=>(object)1,"failure"=>2,"skipped"=>3,"false"=>false,"true"=>true,"null"=>null,"string"=>"2","float"=>2.0,"throw"=>throw new InvalidOperationException("task failed"),_=>throw new InvalidOperationException()};
        };
        try {component.Render(row.GetProperty("description").GetString(),callback,(ConsoleVerbosity)row.GetProperty("minimum").GetInt32());} catch(Exception failure) {error=failure.Message;}
        Assert.Equal(row.GetProperty("error").GetString(),error); Assert.Equal(row.GetProperty("called").GetInt32(),called); Assert.Equal(row.GetProperty("output").GetString(),buffer.ToString());
        Assert.Equal(row.GetProperty("newLines").GetInt32(),output.NewLinesWritten); Assert.Equal(row.GetProperty("newLineWritten").GetBoolean(),output.NewLineWritten);
    }
    [Theory,MemberData(nameof(Mutators))]
    public void MutatorTransformationsAndScalarTypesMatchNative(string reference)
    {
        using var document=JsonDocument.Parse(reference); var row=document.RootElement; var value=Scalar(row.GetProperty("value"));
        Assert.Equal(Scalar(row.GetProperty("highlight")),ConsoleComponentMutators.EnsureDynamicContentIsHighlighted(value));
        Assert.Equal(Scalar(row.GetProperty("noPunctuation")),ConsoleComponentMutators.EnsureNoPunctuation(value));
        Assert.Equal(Scalar(row.GetProperty("punctuation")),ConsoleComponentMutators.EnsurePunctuation(value));
        Assert.Equal(Scalar(row.GetProperty("relative")),ConsoleComponentMutators.EnsureRelativePaths(value,row.GetProperty("basePath").GetString()));
    }
    [Theory,MemberData(nameof(Runtimes))]
    public void RuntimeFormattingMatchesPinnedCarbonCascade(string reference)
    {
        using var document=JsonDocument.Parse(reference); var row=document.RootElement;
        var ticks=(long)Math.Round(row.GetProperty("milliseconds").GetDouble()*TimeSpan.TicksPerMillisecond,MidpointRounding.AwayFromZero);
        Assert.Equal(row.GetProperty("text").GetString(),ConsoleTaskComponent.FormatRunTime(TimeSpan.FromTicks(ticks)));
    }
    [Fact]
    public async Task AsyncCancellationRendersFailureAndPreservesCallbackAndWriterOwnership()
    {
        using var buffer=new StringWriter {NewLine="\n"}; var clock=new Clock(); var component=new ConsoleTaskComponent(buffer,()=>40,clock); using var cancellation=new CancellationTokenSource();
        var failure=await Assert.ThrowsAnyAsync<OperationCanceledException>(async()=>await component.RenderAsync("Work",async token=> {await Task.Yield(); clock.Timestamp=TimeSpan.TicksPerMillisecond*2; cancellation.Cancel(); token.ThrowIfCancellationRequested(); return ConsoleTaskResult.Success;},cancellationToken:cancellation.Token));
        Assert.Equal(cancellation.Token,failure.CancellationToken); Assert.EndsWith("2.00ms FAIL\n",buffer.ToString());
        buffer.GetStringBuilder().Clear(); var called=false;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async()=>await component.RenderAsync("Work",_=> {called=true; return ValueTask.FromResult<object?>(ConsoleTaskResult.Success);},cancellationToken:cancellation.Token));
        Assert.False(called); Assert.Equal("",buffer.ToString()); component.Render("Original task",()=>ConsoleTaskResult.Skipped); Assert.Contains("SKIPPED",buffer.ToString()); buffer.Write("open");
    }
    private sealed class AsyncWriter : StringWriter
    {
        public int Calls {get;private set;}
        public override void Write(string? value)=>throw new InvalidOperationException("Synchronous output is unavailable.");
        public override Task WriteAsync(ReadOnlyMemory<char> value,CancellationToken cancellationToken=default) {cancellationToken.ThrowIfCancellationRequested(); Calls++; GetStringBuilder().Append(value.Span); return Task.CompletedTask;}
        public override Task WriteLineAsync(ReadOnlyMemory<char> value,CancellationToken cancellationToken=default) {cancellationToken.ThrowIfCancellationRequested(); Calls++; GetStringBuilder().Append(value.Span).Append(NewLine); return Task.CompletedTask;}
    }
    [Fact]
    public async Task AsyncRenderingUsesHostAsyncHooksAndTypedCallbacks()
    {
        using var writer=new AsyncWriter {NewLine="\n"}; var component=new ConsoleTaskComponent(writer,()=>40,new Clock());
        Func<CancellationToken,ValueTask<ConsoleTaskResult>> callback=_=>ValueTask.FromResult(ConsoleTaskResult.Success);
        await component.RenderAsync("Typed task",callback);
        Assert.Equal(4,writer.Calls); Assert.EndsWith("0.00ms DONE\n",writer.ToString());
    }
}
