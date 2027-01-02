using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleOutputChannelTests
{
    private static ConsoleFormatter Formatter(bool decorated=false)=>new(decorated,colorMode:ConsoleColorMode.Ansi4,supportsHyperlinks:false);
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConstructorClonesOnlyTheErrorFormatter(bool supplied)
    {
        using var stdout=new StringWriter(); using var stderr=new StringWriter(); var formatter=supplied?Formatter():null;
        using var output=new ConsoleOutput(stdout,stderr,ConsoleVerbosity.Quiet,true,formatter);
        Assert.Equal(ConsoleVerbosity.Quiet,output.Verbosity); Assert.Equal(ConsoleVerbosity.Quiet,output.ErrorOutput.Verbosity);
        Assert.NotSame(output.Formatter,output.ErrorOutput.Formatter);
        if(supplied) Assert.Same(formatter,output.Formatter);
        Assert.Equal(output.Formatter.Format("<info>x</info>"),output.ErrorOutput.Formatter.Format("<info>x</info>"));
        output.ErrorOutput.Decorated=false; Assert.True(output.Decorated); Assert.False(output.ErrorOutput.Decorated);
    }
    [Fact]
    public void SettersPropagateToTheCurrentErrorChannel()
    {
        using var stdout=new StringWriter(); using var stderr=new StringWriter(); using var output=new ConsoleOutput(stdout,stderr);
        var formatter=Formatter(); output.Formatter=formatter; Assert.Same(formatter,output.ErrorOutput.Formatter);
        output.Verbosity=ConsoleVerbosity.Verbose; Assert.Equal(ConsoleVerbosity.Verbose,output.ErrorOutput.Verbosity);
        using var replacement=new BufferedOutput(ConsoleVerbosity.Debug,true); output.ErrorOutput=replacement;
        Assert.True(replacement.Decorated); Assert.Equal(ConsoleVerbosity.Debug,replacement.Verbosity);
        output.Decorated=false; Assert.False(replacement.Decorated); output.Verbosity=ConsoleVerbosity.Quiet; Assert.Equal(ConsoleVerbosity.Quiet,replacement.Verbosity);
        output.Formatter=formatter; Assert.Same(formatter,replacement.Formatter);
    }
    private static IEnumerable<object[]> Read(string property)
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","console-output-channels.json")));
        foreach(var item in document.RootElement.GetProperty(property).EnumerateArray()) yield return [item.GetRawText()];
    }
    public static IEnumerable<object[]> Programs()=>Read("programs");
    public static IEnumerable<object[]> Buffers()=>Read("buffers");
    public static IEnumerable<object[]> Applications()=>Read("applications");
    private sealed class BufferedCommand : Command
    {
        protected override string Signature=>"buffered";
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) {Output.WriteLine("<info>application</info>"); return ValueTask.FromResult(7);}
    }
    [Theory,MemberData(nameof(Applications))]
    public async Task ApplicationFetchesCallerSuppliedBuffersLikeNative(string reference)
    {
        using var document=JsonDocument.Parse(reference); var row=document.RootElement;
        using var services=new ServiceCollection().BuildServiceProvider(); using var application=new ConsoleApplication(services) {ShellVerbosity=0}; application.Add(new BufferedCommand());
        using var stream=new StringWriter {NewLine=row.GetProperty("newline").GetString()!};
        using OutputStyle output=row.GetProperty("kind").GetString() switch {"memory"=>new BufferedOutput(),"tee"=>new BufferedConsoleOutput(stream,TextWriter.Null,decorated:false),_=>new OutputStyle(stream)};
        output.NewLine=row.GetProperty("newline").GetString()!;
        Assert.Equal(row.GetProperty("exit").GetInt32(),await application.CallAsync("buffered",output:output));
        Assert.Equal(row.GetProperty("firstFetch").GetString(),application.Output()); Assert.Equal(row.GetProperty("secondFetch").GetString(),application.Output());
        output.Write("tail"); Assert.Equal(row.GetProperty("tail").GetString(),application.Output()); Assert.Equal(row.GetProperty("stdout").GetString(),stream.ToString());
    }
    [Theory,MemberData(nameof(Programs))]
    public void OutputChannelsAndTeeBufferMatchNative(string reference)
    {
        using var document=JsonDocument.Parse(reference); var row=document.RootElement; var newline=row.GetProperty("newline").GetString()!;
        using var stdout=new StringWriter {NewLine=newline}; using var stderr=new StringWriter {NewLine=newline};
        var verbosity=(ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(); var decorated=row.GetProperty("decorated").GetBoolean(); var formatter=row.GetProperty("explicitFormatter").GetBoolean()?Formatter():null;
        using ConsoleOutput output=row.GetProperty("tee").GetBoolean()?new BufferedConsoleOutput(stdout,stderr,verbosity,decorated,formatter,()=>80):new ConsoleOutput(stdout,stderr,verbosity,decorated,formatter,()=>80);
        foreach(var frame in row.GetProperty("frames").EnumerateArray())
        {
            var action=frame.GetProperty("action"); string? fetched=null;
            switch(action[0].GetString())
            {
                case "write": (action[1].GetString()=="out"?output:output.ErrorOutput).WriteMessage(action[2].GetString()!,action[3].GetBoolean(),(ConsoleOutputOptions)action[4].GetInt32()); break;
                case "fetch": if(output is BufferedConsoleOutput tee) fetched=tee.Fetch(); break;
                case "errDecorated": output.ErrorOutput.Decorated=action[1].GetBoolean(); break;
                case "decorated": output.Decorated=action[1].GetBoolean(); break;
                case "verbosity": output.Verbosity=(ConsoleVerbosity)action[1].GetInt32(); break;
                case "errVerbosity": output.ErrorOutput.Verbosity=(ConsoleVerbosity)action[1].GetInt32(); break;
                case "formatter": var shared=Formatter(true); shared.SetStyle("info",new ConsoleFormatStyle("red",colorMode:ConsoleColorMode.Ansi4,supportsHyperlinks:false)); output.Formatter=shared; break;
                case "replaceError": output.ErrorOutput=new OutputStyle(stderr) {Formatter=Formatter(),Verbosity=ConsoleVerbosity.Debug}; break;
                case "nested": using(var nested=new OutputStyle(output)) nested.WriteLine(action[1].GetString()); break;
                case "section": output.Section().WriteLine(action[1].GetString()); break;
            }
            Assert.Equal(frame.GetProperty("stdout").GetString(),stdout.ToString()); Assert.Equal(frame.GetProperty("stderr").GetString(),stderr.ToString());
            Assert.Equal(frame.GetProperty("fetched").GetString(),fetched); Assert.Equal(frame.GetProperty("decorated").GetBoolean(),output.Decorated); Assert.Equal(frame.GetProperty("errorDecorated").GetBoolean(),output.ErrorOutput.Decorated);
            Assert.Equal(frame.GetProperty("verbosity").GetInt32(),(int)output.Verbosity); Assert.Equal(frame.GetProperty("errorVerbosity").GetInt32(),(int)output.ErrorOutput.Verbosity);
            Assert.Equal(frame.GetProperty("shared").GetBoolean(),ReferenceEquals(output.Formatter,output.ErrorOutput.Formatter)); stdout.GetStringBuilder().Clear(); stderr.GetStringBuilder().Clear();
        }
    }
    [Theory,MemberData(nameof(Buffers))]
    public void MemoryBufferMatchesNative(string reference)
    {
        using var document=JsonDocument.Parse(reference); var row=document.RootElement;
        using var output=new BufferedOutput((ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(),row.GetProperty("decorated").GetBoolean(),row.GetProperty("formatterProvided").GetBoolean()?Formatter():null) {NewLine=row.GetProperty("newline").GetString()!};
        foreach(var frame in row.GetProperty("frames").EnumerateArray())
        {
            var action=frame.GetProperty("action"); string? fetched=null;
            if(action[0].GetString()=="fetch") fetched=output.Fetch(); else output.WriteMessage(action[1].GetString()!,action[2].GetBoolean(),(ConsoleOutputOptions)action[3].GetInt32());
            Assert.Equal(frame.GetProperty("fetched").GetString(),fetched);
        }
    }
    [Fact]
    public async Task AsyncCaptureHonorsCancellationAndLeavesBothWritersOpen()
    {
        using var stdout=new StringWriter {NewLine="\n"}; using var stderr=new StringWriter {NewLine="\n"};
        var output=new BufferedConsoleOutput(stdout,stderr,decorated:false,formatter:Formatter());
        await output.WriteLineAsync("<info>async</info>"); await output.ErrorOutput.WriteAsync("error");
        using var cancelled=new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>output.WriteAsync("cancelled".AsMemory(),cancelled.Token));
        Assert.Equal("async\n",output.Fetch()); Assert.Equal("",output.Fetch()); output.Dispose();
        stdout.Write("open"); stderr.Write("open"); Assert.Equal("async\nopen",stdout.ToString()); Assert.Equal("erroropen",stderr.ToString());
    }
    [Fact]
    public void DiscardingTheStandardStreamDoesNotSilenceTheErrorStreamOrCapture()
    {
        using var error=new StringWriter(); using var output=new BufferedConsoleOutput(TextWriter.Null,error,decorated:false);
        output.Write("captured"); output.ErrorOutput.Write("error");
        Assert.Equal(ConsoleVerbosity.Normal,output.Verbosity); Assert.Equal("captured",output.Fetch()); Assert.Equal("error",error.ToString());
    }
    private sealed class FailingWriter : StringWriter
    {
        public override void Write(string? value)=>throw new IOException("unavailable");
        public override Task WriteAsync(ReadOnlyMemory<char> value,CancellationToken cancellationToken=default)=>Task.FromException(new IOException("unavailable"));
    }
    [Fact]
    public async Task CapturesBeforeForwardingEvenWhenTheExternalWriteFails()
    {
        using var sink=new FailingWriter(); using var output=new BufferedConsoleOutput(sink,TextWriter.Null,decorated:false);
        Assert.Throws<IOException>(()=>output.Write("sync")); Assert.Equal("sync",output.Fetch());
        await Assert.ThrowsAsync<IOException>(()=>output.WriteAsync("async")); Assert.Equal("async",output.Fetch());
    }
}
