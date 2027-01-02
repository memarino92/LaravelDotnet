using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleTerminalQuestionTests
{
    [Theory]
    [InlineData(ConsoleKey.UpArrow, false, false, false, "\u001b[A")]
    [InlineData(ConsoleKey.UpArrow, true, false, false, "\u001b[1;2A")]
    [InlineData(ConsoleKey.LeftArrow, false, false, true, "\u001b[1;5D")]
    [InlineData(ConsoleKey.Delete, false, false, true, "\u001b[3;5~")]
    [InlineData(ConsoleKey.Tab, true, false, false, "\u001b[Z")]
    [InlineData(ConsoleKey.DownArrow, true, true, true, "\u001b[1;8B")]
    public void KeyboardTranslationRetainsCsiModifiers(ConsoleKey key, bool shift, bool alt, bool control, string expected)
        => Assert.Equal(expected, ConsoleTerminalQuestionInput.EncodeKey(new ConsoleKeyInfo('\0', key, shift, alt, control)));

    [Fact]
    public async Task ComponentCompletionUsesTheFactoryOutputAndPreservesRemainingKeys()
    {
        using var keys = new StringReader("ap\t\nremaining"); using var output = new StringWriter { NewLine = "\n" };
        var components = new ConsoleComponents(output) { QuestionInput = new ConsoleTerminalQuestionInput(keys, output) };
        Assert.Equal("apple", await components.AskWithCompletionAsync("Fruit", new[] { "apple", "apricot" }));
        Assert.StartsWith("\n  Fruit:\n❯ a", output.ToString());
        Assert.EndsWith("\n\n", output.ToString()); Assert.Equal("remaining", keys.ReadToEnd()); output.Write("open");
    }

    [Fact]
    public async Task ComponentAssociativeKeysAndMultiselectUseQuestionContext()
    {
        using var output = new StringWriter(); using var keys = new StringReader("\u001b[B\nF\t,A\t\n");
        var components = new ConsoleComponents(output) { QuestionInput = new ConsoleTerminalQuestionInput(keys, output) };
        Assert.Equal("one", await components.ChoiceAsync("Key", new Dictionary<string, object?> { ["one"] = "First", ["two"] = "Second" }));
        var answers = Assert.IsType<object?[]>(await components.ChoiceAsync("Many", new[] { "Acme", "Foo" }, multiple: true));
        Assert.Equal(new object?[] { "Foo", "Acme" }, answers);
    }

    [Fact]
    public async Task DefaultedTerminalEofRetainsInteractiveState()
    {
        using var output = new StringWriter(); using var keys = new StringReader("");
        var components = new ConsoleComponents(output) { QuestionInput = new ConsoleTerminalQuestionInput(keys, output) };
        Assert.Equal("fallback", await components.AskWithCompletionAsync("Name", new[] { "value" }, "fallback"));
        Assert.True(components.InputState.IsInteractive);
        var failure = await Assert.ThrowsAsync<ConsoleQuestionAbortedException>(() => components.AskWithCompletionAsync("Required", new[] { "value" }).AsTask());
        Assert.Equal("Aborted while asking: Required", failure.Message);
        Assert.False(components.InputState.IsInteractive);
    }

    [Fact]
    public async Task NoninteractiveCompletionDoesNotEnumerateLazyValues()
    {
        var enumerations = 0;
        IEnumerable<string> Values() { enumerations++; yield return "value"; }
        using var output = new StringWriter(); var components = new ConsoleComponents(output) { InputState = new CommandInput { IsInteractive = false } };
        Assert.Equal("default", await components.AskWithCompletionAsync("Name", Values(), "default"));
        Assert.Equal(0, enumerations); Assert.Equal("", output.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PlainAndHiddenEditingRespectEchoPolicy(bool hidden)
    {
        using var keys = new StringReader("a日\u007fb\u001b[3~\nremaining"); using var output = new StringWriter { NewLine = "\n" };
        var editor = new ConsoleTerminalQuestionInput(keys, output);
        Assert.Equal("ab", await editor.ReadAsync(new(Hidden: hidden, HiddenFallback: false)));
        Assert.Equal(hidden ? "" : "a日\u001b[2D\u001b[Kb\n", output.ToString()); Assert.Equal("remaining", keys.ReadToEnd());
    }

    [Fact]
    public async Task MultilineEditingRetainsNewlinesAndStopsBeforeRemainingKeys()
    {
        using var keys = new StringReader("one\ntwo\u0004remaining"); using var output = new StringWriter { NewLine = "\n" };
        var editor = new ConsoleTerminalQuestionInput(keys, output);
        Assert.Equal("one\ntwo", await editor.ReadAsync(new(Multiline: true)));
        Assert.Equal("one\ntwo", output.ToString()); Assert.Equal("remaining", keys.ReadToEnd());
    }

    [Fact]
    public async Task CallbackFailureReleasesEditorAndDoesNotDisposeStreams()
    {
        using var keys = new StringReader("next\n"); using var output = new StringWriter();
        var editor = new ConsoleTerminalQuestionInput(keys, output); var failure = new IOException("provider failed");
        Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => editor.ReadAsync(new(Completion: _ => throw failure)).AsTask()));
        Assert.Equal("next", await editor.ReadAsync(new())); output.Write("still open"); Assert.Equal("", keys.ReadToEnd());
    }

    private sealed class WaitingReader : TextReader
    {
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
        {
            Entered.TrySetResult(); await Task.Delay(Timeout.Infinite, cancellationToken); return 0;
        }
    }

    [Fact]
    public async Task CancellationAndConcurrentReadReleaseTheEditorGuard()
    {
        using var keys = new WaitingReader(); using var output = new StringWriter(); using var source = new CancellationTokenSource();
        var editor = new ConsoleTerminalQuestionInput(keys, output); var pending = editor.ReadAsync(new(), source.Token).AsTask();
        await keys.Entered.Task;
        try { await Assert.ThrowsAsync<InvalidOperationException>(() => editor.ReadAsync(new()).AsTask()); }
        finally { source.Cancel(); }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => editor.ReadAsync(new(), source.Token).AsTask());
    }

    [Fact]
    public async Task HiddenCompletionIsRejectedBeforeReading()
    {
        using var keys = new StringReader("untouched"); using var output = new StringWriter(); var editor = new ConsoleTerminalQuestionInput(keys, output);
        await Assert.ThrowsAsync<InvalidOperationException>(() => editor.ReadAsync(new(Hidden: true, Completion: _ => [])).AsTask());
        Assert.Equal("untouched", keys.ReadToEnd()); Assert.Equal("", output.ToString());
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-terminal-questions.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }

    [Theory, MemberData(nameof(Cases))]
    public async Task EditorMatchesThePinnedNativeKeyProtocol(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var input = new StringReader(row.GetProperty("input").GetString()!); using var buffer = new StringWriter();
        using var output = new OutputStyle(buffer) { Formatter = new ConsoleFormatter(row.GetProperty("decorated").GetBoolean(), colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false) };
        var calls = new List<string>(); var values = row.GetProperty("values").EnumerateArray().Select(value => value.GetString()!).ToArray();
        IEnumerable<string> Complete(string prefix)
        {
            calls.Add(prefix);
            if (row.GetProperty("provider").GetString() != "words") return values;
            var parts = prefix.Split(' '); var start = parts.Length == 1 ? "" : string.Join(' ', parts[..^1]) + " ";
            return new[] { "Carrot", "Creme", "Curry", "Parsnip", "Pie", "Potato", "Tart" }.Select(word => start + word + " ");
        }
        var editor = new ConsoleTerminalQuestionInput(input, output);
        string? result = null; string? error = null;
        try { result = await editor.ReadAsync(new(Completion: Complete, HasDefault: row.GetProperty("hasDefault").GetBoolean(), Multiple: row.GetProperty("multiple").GetBoolean(), Question: row.GetProperty("question").GetString()!)); }
        catch (ConsoleQuestionAbortedException failure) { error = failure.Message; }
        Assert.Equal(row.GetProperty("error").GetString(), error);
        Assert.Equal(row.GetProperty("result").GetString(), result);
        Assert.Equal(row.GetProperty("output").GetString(), buffer.ToString());
        Assert.Equal(row.GetProperty("calls").EnumerateArray().Select(value => value.GetString()), calls);
        Assert.Equal(row.GetProperty("remaining").GetString(), input.ReadToEnd());
    }
}
