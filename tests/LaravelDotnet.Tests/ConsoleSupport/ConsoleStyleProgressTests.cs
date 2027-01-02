using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

[Collection("Console progress")]
public sealed class ConsoleStyleProgressTests
{
    [Fact]
    public void CoreProgressBarsSelectTheConsoleErrorChannel()
    {
        using var stdout = new StringWriter(); using var stderr = new StringWriter(); using var channel = new ConsoleOutput(stdout, stderr, decorated: false);
        using var bar = new ConsoleProgressBar(channel, 3, 0); bar.SetFormat("%current%/%max%"); bar.Start(); bar.Advance(3); bar.Finish();
        Assert.Equal("", stdout.ToString()); Assert.Contains("3/3", stderr.ToString()); Assert.Same(channel.ErrorOutput, bar.Output);
    }

    [Fact]
    public void IterationIsLazyAndPreservesDictionaryEntries()
    {
        using var buffer = new StringWriter { NewLine = "\n" }; using var output = new Style(buffer);
        var values = new Dictionary<string, int> { ["one"] = 1, ["two"] = 2 };
        var sequence = output.ProgressIterate(values, format: "%current%/%max%"); Assert.Null(output.Last);
        using var iterator = sequence.GetEnumerator(); Assert.Null(output.Last);
        Assert.True(iterator.MoveNext()); Assert.Equal(values.First(), iterator.Current); Assert.Equal(0, output.Last!.Progress);
        Assert.True(iterator.MoveNext()); Assert.Equal(values.Last(), iterator.Current); Assert.Equal(1, output.Last.Progress);
        Assert.False(iterator.MoveNext()); Assert.Equal(2, output.Last.Progress); Assert.EndsWith("\n\n", buffer.ToString());
        Assert.Throws<InvalidOperationException>(() => output.ProgressAdvance());
    }

    [Fact]
    public void EarlyDisposalDoesNotFinishOrAddStyleNewlines()
    {
        using var buffer = new StringWriter { NewLine = "\n" }; using var output = new Style(buffer);
        var iterator = output.ProgressIterate(new[] { 1, 2, 3 }, format: "%current%/%max%").GetEnumerator();
        Assert.True(iterator.MoveNext()); var before = buffer.ToString(); iterator.Dispose();
        Assert.Equal(before, buffer.ToString()); Assert.Equal(0, output.Last!.Progress); Assert.DoesNotContain("\n\n", before);
    }

    [Fact]
    public void FailedEnumerationPreservesThePartialProgressAndOriginalException()
    {
        var failure = new IOException("enumeration failed");
        IEnumerable<int> Values() { yield return 1; throw failure; }
        using var buffer = new StringWriter { NewLine = "\n" }; using var output = new Style(buffer);
        using var iterator = output.ProgressIterate(Values(), 3, "%current%/%max%").GetEnumerator(); Assert.True(iterator.MoveNext());
        Assert.Same(failure, Assert.Throws<IOException>(() => iterator.MoveNext())); Assert.Equal(1, output.Last!.Progress); Assert.DoesNotContain("\n\n", buffer.ToString());
    }

    [Fact]
    public void FinishReleasesCachedStateAndDisposalLeavesTheWriterOpen()
    {
        using var buffer = new StringWriter { NewLine = "\n" }; var output = new Style(buffer);
        output.ProgressStart(2, "%current%/%max%"); output.ProgressAdvance(); output.ProgressFinish();
        Assert.Throws<InvalidOperationException>(output.ProgressFinish); Assert.EndsWith("\n\n", buffer.ToString());
        output.ProgressStart(3); output.Dispose(); buffer.Write("open"); Assert.EndsWith("open", buffer.ToString());
        Assert.Throws<ArgumentNullException>(() => output.ProgressIterate<int>(null!));
    }
    private sealed class Style(TextWriter writer) : OutputStyle(writer, () => 80)
    {
        internal ConsoleProgressBar? Last { get; private set; }
        public override ConsoleProgressBar CreateProgressBar(int maximum = 0, string? format = null)
        {
            var bar = base.CreateProgressBar(maximum, format); bar.MinSecondsBetweenRedraws = bar.MaxSecondsBetweenRedraws = 0; bar.RedrawFrequency = 1;
            foreach (var pair in new Dictionary<string, string> { ["elapsed"] = "1 s", ["remaining"] = "2 s", ["estimated"] = "3 s", ["memory"] = "16.0 MiB" }) bar.SetPlaceholderFormatter(pair.Key, (_, _) => pair.Value);
            return Last = bar;
        }
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-style-progress.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static IEnumerable<int> LazyValues(IEnumerable<int> values) { foreach (var value in values) yield return value; }

    [Theory, MemberData(nameof(Cases))]
    public void StyleHelpersMatchPinnedProgressProtocols(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var stdout = new StringWriter { NewLine = row.GetProperty("newline").GetString()! }; using var stderr = new StringWriter { NewLine = stdout.NewLine };
        var verbosity = (ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(); var decorated = row.GetProperty("decorated").GetBoolean();
        using var channel = new ConsoleOutput(stdout, stderr, verbosity, decorated, new ConsoleFormatter(colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false), () => 80);
        using var output = new Style(row.GetProperty("channel").GetBoolean() ? channel : stdout)
        { Formatter = new ConsoleFormatter(decorated, colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false), Verbosity = verbosity, UseShadedProgressCharacters = row.GetProperty("shaded").GetBoolean() };
        var maximum = row.GetProperty("maximum").GetInt32(); var format = row.GetProperty("format").GetString();
        ConsoleProgressBar? direct = null; IEnumerator<int>? iterator = null;
        try
        {
            foreach (var frame in row.GetProperty("frames").EnumerateArray())
            {
                string? error = null; object? result = null;
                try
                {
                    switch (frame.GetProperty("action").GetString())
                    {
                        case "start": output.ProgressStart(maximum, format); break;
                        case "advance": output.ProgressAdvance(); break;
                        case "finish": output.ProgressFinish(); break;
                        case "create": direct = output.CreateProgressBar(maximum, format); break;
                        case "directStart": direct!.Start(); break;
                        case "directAdvance": direct!.Advance(); break;
                        case "directFinish": direct!.Finish(); break;
                        case "iterate":
                            IEnumerable<int> values = Enumerable.Range(1, row.GetProperty("size").GetInt32()).ToArray();
                            if (row.GetProperty("generator").GetBoolean()) values = LazyValues(values);
                            iterator = output.ProgressIterate(values, maximum == -1 ? null : maximum, format).GetEnumerator(); break;
                        case "move":
                            if (iterator is not null) { var valid = iterator.MoveNext(); result = valid ? new { valid, key = iterator.Current - 1, value = iterator.Current } : (object)new { valid }; }
                            break;
                        case "disposeIterator": iterator?.Dispose(); iterator = null; break;
                    }
                }
                catch (Exception failure) { error = failure.Message; }
                Assert.Equal(frame.GetProperty("error").GetString(), error);
                Assert.Equal(frame.GetProperty("out").GetString(), stdout.ToString()); stdout.GetStringBuilder().Clear();
                Assert.Equal(frame.GetProperty("err").GetString(), stderr.ToString()); stderr.GetStringBuilder().Clear();
                Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("value").GetRawText()), JsonSerializer.SerializeToNode(result)));
                if (output.Last is { } bar)
                {
                    var state = frame.GetProperty("state"); Assert.Equal(state.GetProperty("progress").GetInt32(), bar.Progress); Assert.Equal(state.GetProperty("maximum").GetInt32(), bar.MaxSteps);
                    Assert.Equal(state.GetProperty("percent").GetDouble(), bar.ProgressPercent); Assert.Equal(state.GetProperty("bar").GetString(), bar.BarCharacter); Assert.Equal(state.GetProperty("empty").GetString(), bar.EmptyBarCharacter); Assert.Equal(state.GetProperty("cursor").GetString(), bar.ProgressCharacter);
                }
                else Assert.Equal(JsonValueKind.Null, frame.GetProperty("state").ValueKind);
                Assert.Equal(frame.GetProperty("count").GetInt32(), output.NewLinesWritten); Assert.Equal(frame.GetProperty("written").GetBoolean(), output.NewLineWritten);
            }
        }
        finally { iterator?.Dispose(); direct?.Dispose(); }
    }
}
