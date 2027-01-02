using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleOutputTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-output.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OutputAndTrackingMatchNative(int index, string reference)
    {
        _ = index;
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var buffer = new StringWriter { NewLine = row.GetProperty("newline").GetString()! };
        using var inner = new OutputStyle(buffer) { Verbosity = (ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(), Decorated = row.GetProperty("decorated").GetBoolean() };
        inner.Formatter = new ConsoleFormatter(inner.Decorated, colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false);
        using var outer = new OutputStyle(inner);
        var target = row.GetProperty("nested").GetBoolean() ? outer : inner;
        var options = (ConsoleOutputOptions)row.GetProperty("options").GetInt32(); var message = row.GetProperty("message").GetString()!;
        switch (row.GetProperty("operation").GetString())
        {
            case "write": target.WriteMessage(message, false, options); break;
            case "writeln": target.WriteLine(message, options); break;
            case "iterable-write": target.WriteMessages(["start", message], true, options); break;
            case "iterable-writeln": target.WriteLines(["start", message], options); break;
        }
        Assert.Equal(row.GetProperty("output").GetString(), buffer.ToString());
        Assert.Equal(row.GetProperty("count").GetInt32(), target.NewLinesWritten);
        Assert.Equal(row.GetProperty("written").GetBoolean(), target.NewLineWritten);
    }
    [Fact]
    public void FormatterAndDecorationAreSharedAndRawBypassesMarkup()
    {
        using var buffer = new StringWriter { NewLine = "\n" }; using var inner = new OutputStyle(buffer); using var outer = new OutputStyle(inner);
        var formatter = new ConsoleFormatter(true, colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false);
        formatter.SetStyle("FOO", new ConsoleFormatStyle("yellow", "red", ["blink"], ConsoleColorMode.Ansi4));
        outer.Formatter = formatter; Assert.Same(formatter, inner.Formatter); Assert.True(inner.Decorated);
        outer.WriteLine("<foo>foo</foo>"); Assert.Equal("\u001b[33;41;5mfoo\u001b[39;49;25m\n", buffer.ToString());
        buffer.GetStringBuilder().Clear(); outer.Decorated = false;
        outer.WriteLine("<info>foo</info>"); outer.AsRawWriter().Write("<info>raw</info>");
        Assert.Equal("foo\n<info>raw</info>", buffer.ToString());
        Assert.False(inner.Decorated);
    }
    [Fact]
    public async Task AsyncNormalAndRawPreserveHostHooksCancellationAndOwnership()
    {
        using var sink = new AsyncSink(); using var inner = new OutputStyle(sink); using var outer = new OutputStyle(inner);
        await outer.WriteAsync("<info>normal</info>");
        using(var raw = outer.AsRawWriter()) { await raw.WriteAsync("<info>raw</info>"); await raw.FlushAsync(); }
        Assert.Equal("normal<info>raw</info>", sink.Value.ToString()); Assert.Equal(2, sink.AsyncCalls); Assert.Equal(1, sink.Flushes);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await outer.AsRawWriter().WriteAsync("cancel".AsMemory(), cancellation.Token));
        Assert.Equal(2, sink.AsyncCalls); Assert.False(sink.Disposed);
        outer.Verbosity = ConsoleVerbosity.Quiet; await outer.WriteLineAsync("suppressed"); Assert.True(outer.NewLineWritten);
    }
    private sealed class AsyncSink : StringWriter
    {
        public System.Text.StringBuilder Value => GetStringBuilder();
        public int AsyncCalls { get; private set; }
        public int Flushes { get; private set; }
        public bool Disposed { get; private set; }
        public override Task WriteAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); AsyncCalls++; Value.Append(buffer.Span); return Task.CompletedTask; }
        public override Task FlushAsync() { Flushes++; return Task.CompletedTask; }
        protected override void Dispose(bool disposing) { Disposed = true; base.Dispose(disposing); }
    }
    [Theory]
    [InlineData("styled --ansi", true)]
    [InlineData("styled --no-ansi", false)]
    [InlineData("styled --ansi --no-ansi", true)]
    [InlineData("styled -- --ansi", false)]
    public async Task ApplicationConfiguresAnsiFromRawFlags(string commandLine, bool decorated)
    {
        using var services = new ServiceCollection().BuildServiceProvider(); using var app = new ConsoleApplication(services) { ShellVerbosity = 0 };
        app.Add(new StyledCommand()); using var buffer = new StringWriter();
        Assert.Equal(0, await app.CallAsync(commandLine, output: buffer));
        Assert.Equal((decorated ? "\u001b[32mgreen\u001b[39m" : "green") + Environment.NewLine, buffer.ToString());
    }
    [Fact]
    public async Task StructuredFlagsPreserveNativePresenceRulesAndRawDescriptors()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); using var app = new ConsoleApplication(services) { ShellVerbosity = 0 };
        app.Add(new StyledCommand()); using var buffer = new StringWriter(); using var output = new OutputStyle(buffer);
        Assert.Equal(0, await app.CallAsync("styled", new Dictionary<string, object?> { ["--ansi"] = false }, output));
        Assert.True(output.Decorated); Assert.Contains("\u001b[32mgreen", buffer.ToString());
        buffer.GetStringBuilder().Clear();
        Assert.Equal(0, await app.CallAsync("help styled --format=json --ansi", output: output));
        using var json = JsonDocument.Parse(buffer.ToString());
        Assert.Equal("<info>metadata</info>", json.RootElement.GetProperty("description").GetString());
    }
    [Fact]
    public async Task RawAnsiPresenceConfiguresOutputBeforeBindingRejectsAFlagValue()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); using var app = new ConsoleApplication(services) { ShellVerbosity = 0 };
        app.Add(new StyledCommand()); using var buffer = new StringWriter(); using var output = new OutputStyle(buffer);
        await Assert.ThrowsAsync<CommandInputException>(() => app.CallAsync("styled --ansi=0", output: output).AsTask());
        Assert.True(output.Decorated); Assert.Equal("", buffer.ToString());
    }
    private sealed class StyledCommand : Command
    {
        protected override string Signature => "styled {args?*}";
        protected override string CommandDescription => "<info>metadata</info>";
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) { Info("green"); return ValueTask.FromResult(0); }
    }
}
