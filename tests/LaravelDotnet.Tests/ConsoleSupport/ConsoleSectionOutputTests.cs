using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleSectionOutputTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","console-sections.json")));
        var index=0; foreach(var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++,row.GetRawText()];
    }
    [Theory,MemberData(nameof(Cases))]
    public void SectionFramesAndContentMatchSymfony(int index,string reference)
    {
        _=index; using var document=JsonDocument.Parse(reference); var row=document.RootElement;
        using var buffer=new StringWriter {NewLine=row.GetProperty("newline").GetString()!};
        using var root=new OutputStyle(buffer) {Verbosity=(ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(),Decorated=row.GetProperty("decorated").GetBoolean()};
        var group=new ConsoleSections(root,()=>row.GetProperty("columns").GetInt32()); using var a=group.CreateSection(); using var b=group.CreateSection();
        foreach(var frame in row.GetProperty("frames").EnumerateArray())
        {
            var action=frame.GetProperty("action"); int? added=null;
            switch(action[0].GetString())
            {
                case "a-write": a.Write(action[1].GetString()); break;
                case "b-line": b.WriteLine(action[1].GetString()); break;
                case "b-overwrite": b.Overwrite(["<info>replacement</info>","日本"]); break;
                case "a-clear": a.Clear(action[1].GetInt32()); break;
                case "a-line": a.WriteLine(action[1].GetString()); break;
                case "a-height": a.MaxHeight=action[1].GetInt32(); break;
                case "a-lines": a.WriteLines(["一","二","三"]); break;
                case "b-clear": b.Clear(); break;
                case "b-add": added=b.AddContent(action[1].GetString()!,false); break;
                case "b-submit": b.AddNewLineOfInputSubmit(); break;
                case "b-last": b.Overwrite("last"); break;
            }
            Assert.Equal(frame.GetProperty("output").GetString(),buffer.ToString()); buffer.GetStringBuilder().Clear();
            Assert.Equal(frame.GetProperty("content")[0].GetString(),a.Content); Assert.Equal(frame.GetProperty("content")[1].GetString(),b.Content);
            Assert.Equal(frame.GetProperty("visible")[0].GetString(),a.VisibleContent); Assert.Equal(frame.GetProperty("visible")[1].GetString(),b.VisibleContent);
            Assert.Equal(frame.GetProperty("added").ValueKind == JsonValueKind.Null ? (int?)null : frame.GetProperty("added").GetInt32(),added);
        }
    }
    [Fact]
    public async Task AsyncSectionWritesPreserveHooksCancellationAndExternalOwnership()
    {
        using var sink=new AsyncSink(); using var root=new OutputStyle(sink) {Decorated=true}; var group=new ConsoleSections(root,()=>80);
        using(var section=group.CreateSection())
        {
            await section.WriteLineAsync("<info>green</info>"); await section.AsRawWriter().WriteAsync("<info>literal</info>"); await section.FlushAsync();
            Assert.Equal("\u001b[32mgreen\u001b[39m"+Environment.NewLine+"<info>literal</info>"+Environment.NewLine,sink.Value.ToString());
            var previous=section.Content; using var cancellation=new CancellationTokenSource(); cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async()=>await section.WriteAsync("cancel".AsMemory(),cancellation.Token));
            Assert.Equal(previous,section.Content); Assert.Equal(2,sink.Calls); Assert.Equal(1,sink.Flushes);
        }
        Assert.False(sink.Disposed);
    }
    private sealed class AsyncSink:StringWriter
    {
        public System.Text.StringBuilder Value=>GetStringBuilder();
        public int Calls {get;private set;}
        public int Flushes {get;private set;}
        public bool Disposed {get;private set;}
        public override void Write(string? value)=>throw new InvalidOperationException("The host requires asynchronous writes.");
        public override Task WriteAsync(ReadOnlyMemory<char> value,CancellationToken cancellationToken=default) {cancellationToken.ThrowIfCancellationRequested(); Calls++; Value.Append(value.Span); return Task.CompletedTask;}
        public override Task FlushAsync() {Flushes++; return Task.CompletedTask;}
        protected override void Dispose(bool disposing) {Disposed=true; base.Dispose(disposing);}
    }
}
