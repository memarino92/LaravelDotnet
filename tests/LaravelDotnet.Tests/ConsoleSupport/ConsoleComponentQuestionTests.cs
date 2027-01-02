using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleComponentQuestionTests
{
    [Fact]
    public async Task SuccessiveQuestionsShareSpacingAndLeaveInputOpen()
    {
        using var input = new StringReader("one\ntwo\nremaining");
        using var buffer = new StringWriter { NewLine = "\n" };
        var components = new ConsoleComponents(buffer) { Input = input };
        Assert.Equal("one", await components.AskAsync("First"));
        Assert.Equal("two", await components.AskAsync("Second"));
        Assert.Equal("\n  First:\n❯ \n  Second:\n❯ \n", buffer.ToString());
        Assert.Equal("remaining", input.ReadToEnd());
        buffer.Write("open");
    }

    [Fact]
    public async Task EofDisablesFurtherQuestionsAndDoesNotInvokeCompletion()
    {
        using var input = new StringReader("");
        using var buffer = new StringWriter();
        var components = new ConsoleComponents(buffer) { Input = input };
        Assert.Equal("fallback", await components.AskAsync("First", "fallback"));
        Assert.False(components.InputState.IsInteractive);
        var written = buffer.ToString();
        Assert.Equal("second", await components.AskWithCompletionAsync("Second", _ => throw new Exception("unexpected completion"), "second"));
        Assert.Equal(written, buffer.ToString());
    }

    private sealed class HostInput(Func<bool, bool, bool, Func<string, IEnumerable<string>>?, CancellationToken, ValueTask<string?>> read) : IConsoleComponentQuestionInput
    {
        public ValueTask<string?> ReadAsync(bool multiline, bool hidden, bool hiddenFallback, Func<string, IEnumerable<string>>? completion, CancellationToken cancellationToken)
            => read(multiline, hidden, hiddenFallback, completion, cancellationToken);
    }

    [Fact]
    public async Task HostReceivesCompletionAndHiddenPolicyWithoutWritingAnswers()
    {
        using var buffer = new StringWriter();
        var components = new ConsoleComponents(buffer);
        components.QuestionInput = new HostInput((multiline, hidden, fallback, completion, token) =>
        {
            Assert.False(multiline); Assert.False(hidden); Assert.True(fallback);
            Assert.Equal(new[] { "apple", "apricot" }, completion!("ap"));
            return ValueTask.FromResult<string?>("apple");
        });
        Assert.Equal("apple", await components.AskWithCompletionAsync("Fruit", new[] { "apple", "apricot" }));
        components.QuestionInput = new HostInput((multiline, hidden, fallback, completion, token) =>
        {
            Assert.False(multiline); Assert.True(hidden); Assert.False(fallback); Assert.Null(completion);
            return ValueTask.FromResult<string?>("private-answer");
        });
        Assert.Equal("private-answer", await components.SecretAsync("Password", fallback: false));
        Assert.DoesNotContain("private-answer", buffer.ToString());
        Assert.DoesNotContain("apple", buffer.ToString());
    }

    [Fact]
    public async Task HostFailureAndCancellationReleaseTheQuestionGuard()
    {
        using var buffer = new StringWriter();
        var components = new ConsoleComponents(buffer);
        var sentinel = new IOException("input failed");
        components.QuestionInput = new HostInput((a, b, c, d, token) => throw sentinel);
        Assert.Same(sentinel, await Assert.ThrowsAsync<IOException>(() => components.AskAsync("First").AsTask()));
        using var cancellation = new CancellationTokenSource();
        components.QuestionInput = new HostInput(async (a, b, c, d, token) =>
        {
            Assert.Equal(cancellation.Token, token);
            cancellation.Cancel();
            await Task.Delay(Timeout.Infinite, token);
            return null;
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => components.AskAsync("Second", cancellationToken: cancellation.Token).AsTask());
        components.QuestionInput = null; components.Input = new StringReader("third\n");
        Assert.Equal("third", await components.AskAsync("Third"));
        components.Input.Dispose();
    }

    [Fact]
    public async Task SimultaneousQuestionCannotConsumeAnotherAnswer()
    {
        using var buffer = new StringWriter();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var components = new ConsoleComponents(buffer) { QuestionInput = new HostInput((a, b, c, d, token) => { entered.SetResult(); return new ValueTask<string?>(answer.Task); }) };
        var first = components.AskAsync("First").AsTask();
        await entered.Task;
        try { await Assert.ThrowsAsync<InvalidOperationException>(() => components.AskAsync("Second").AsTask()); }
        finally { answer.SetResult("one"); }
        Assert.Equal("one", await first);
    }

    private sealed class AskingCommand : Command
    {
        protected override string Signature => "component-question";
        public string? Answer { get; private set; }
        protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        {
            Answer = await OutputComponents().AskAsync("Name", "default");
            return 0;
        }
    }

    private sealed class CancelledQuestionCommand(CancellationTokenSource source) : Command
    {
        protected override string Signature => "cancel-component-question";
        protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        {
            source.Cancel();
            await OutputComponents().AskAsync("Should not read");
            return 0;
        }
    }

    [Fact]
    public async Task CommandQuestionInheritsInvocationCancellationBeforeReading()
    {
        using var source = new CancellationTokenSource();
        using var services = new ServiceCollection().AddLaravelConsole().BuildServiceProvider();
        using var input = new StringReader("untouched\n"); using var buffer = new StringWriter();
        var command = new CancelledQuestionCommand(source);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => services.GetRequiredService<CommandRunner>().RunAsync(command, [], buffer, input, source.Token).AsTask());
        Assert.Equal("untouched\n", input.ReadToEnd()); Assert.Equal("", buffer.ToString());
    }

    [Fact]
    public async Task CommandFactorySharesBoundInputAndRespectsNoninteractiveMode()
    {
        using var services = new ServiceCollection().AddLaravelConsole().BuildServiceProvider();
        using var input = new StringReader("Ada\nremaining"); using var buffer = new StringWriter();
        var command = new AskingCommand(); using var application = new ConsoleApplication(services) { ShellVerbosity = 0 }; application.Add(command);
        Assert.Equal(0, await application.CallAsync("component-question", output: buffer, input: input));
        Assert.Equal("Ada", command.Answer); Assert.Equal("remaining", input.ReadToEnd());
        var previous = command.OutputComponents();
        Assert.Equal(0, await application.CallAsync("component-question --no-interaction", output: buffer, input: input));
        Assert.Equal("default", command.Answer); Assert.NotSame(previous, command.OutputComponents());
    }

    public static IEnumerable<object[]> Cases()
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","console-component-questions.json")));
        var index=0;foreach(var item in document.RootElement.GetProperty("cases").EnumerateArray())yield return [index++,item.GetRawText()];
    }
    private static object? Value(JsonElement value)=>value.ValueKind switch {JsonValueKind.Null=>null,JsonValueKind.True=>true,JsonValueKind.False=>false,JsonValueKind.Number=>value.GetInt64(),JsonValueKind.Array=>value.EnumerateArray().Select(Value).ToArray(),JsonValueKind.Object=>value.EnumerateObject().ToDictionary(pair=>pair.Name,pair=>Value(pair.Value)),_=>value.GetString()};
    private static string Canonical(object? value)=>JsonSerializer.Serialize(value);
    [Theory,MemberData(nameof(Cases))]
    public async Task ComponentQuestionProtocolMatchesPinnedHelpers(int index,string reference)
    {
        _=index;using var document=JsonDocument.Parse(reference);var row=document.RootElement;using var input=new StringReader(row.GetProperty("answer").GetString()!);using var buffer=new StringWriter {NewLine=row.GetProperty("newline").GetString()!};
        using var output=new OutputStyle(buffer) {Verbosity=(ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(),Formatter=new ConsoleFormatter(row.GetProperty("decorated").GetBoolean(),colorMode:ConsoleColorMode.Ansi4,supportsHyperlinks:false)};
        var state=new CommandInput {IsInteractive=row.GetProperty("interactive").GetBoolean()};var components=new ConsoleComponents(output,()=>80) {Input=input,InputState=state,WindowsQuestionPlatform=row.GetProperty("windows").GetBoolean()};
        var prefix=row.GetProperty("prefix").GetString()!;if(prefix.Length>0)output.Write(prefix);var question=row.GetProperty("text").GetString()!;var fallback=Value(row.GetProperty("default"));var extra=row.GetProperty("extra");var calls=0;object? result=null;string? error=null;
        try {result=row.GetProperty("method").GetString() switch {
            "ask"=>await components.AskAsync(question,(string?)fallback,extra.TryGetProperty("multiline",out var multi)&&multi.GetBoolean()),
            "confirm"=>await components.ConfirmAsync(question,(bool)fallback!),
            "secret"=>await components.SecretAsync(question,!extra.TryGetProperty("fallback",out var hidden)||hidden.GetBoolean()),
            "completionValues"=>await components.AskWithCompletionAsync(question,new[]{"apple","apricot"},(string?)fallback),
            "completionCallback"=>await components.AskWithCompletionAsync(question,_=>{calls++;return new[]{"apple","apricot"};},(string?)fallback),
            "choice"=>await components.ChoiceAsync(question,Value(extra.GetProperty("choices"))!,fallback,extra.TryGetProperty("attempts",out var attempts)?attempts.GetInt32():null,extra.TryGetProperty("multiple",out var multiple)&&multiple.GetBoolean()),
            _=>throw new InvalidOperationException()
        };} catch(Exception failure) {error=failure.Message;}
        Assert.Equal(row.GetProperty("error").GetString(),error);Assert.Equal(Canonical(Value(row.GetProperty("result"))),Canonical(result));
        Assert.Equal(row.GetProperty("output").GetString(),buffer.ToString());Assert.Equal(row.GetProperty("afterInteractive").GetBoolean(),state.IsInteractive);
        Assert.Equal(row.GetProperty("count").GetInt32(),output.NewLinesWritten);Assert.Equal(row.GetProperty("calls").GetInt32(),calls);Assert.Equal(row.GetProperty("remaining").GetString(),input.ReadToEnd());
    }
}
