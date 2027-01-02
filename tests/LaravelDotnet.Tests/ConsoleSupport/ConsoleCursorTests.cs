using System.Globalization;
using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleCursorTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-cursor.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void CursorSequencesMatchPinnedOutputAndFluentIdentity(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var stdout = new StringWriter(); using var stderr = new StringWriter();
        var decorated = row.GetProperty("decorated").GetBoolean(); var verbosity = (ConsoleVerbosity)row.GetProperty("verbosity").GetInt32();
        using var plain = new OutputStyle(stdout) { Verbosity = verbosity, Decorated = decorated };
        using var channel = new ConsoleOutput(stdout, stderr, verbosity, decorated);
        var cursor = new ConsoleCursor(row.GetProperty("channel").GetBoolean() ? channel : plain);
        foreach (var frame in row.GetProperty("frames").EnumerateArray())
        {
            var arguments = frame.GetProperty("arguments"); var value = arguments.GetArrayLength() == 0 ? 1 : arguments[0].GetInt32();
            var result = frame.GetProperty("method").GetString() switch
            {
                "moveUp" => cursor.MoveUp(value), "moveDown" => cursor.MoveDown(value), "moveRight" => cursor.MoveRight(value), "moveLeft" => cursor.MoveLeft(value),
                "moveToColumn" => cursor.MoveToColumn(value), "moveToPosition" => cursor.MoveToPosition(value, arguments[1].GetInt32()),
                "savePosition" => cursor.SavePosition(), "restorePosition" => cursor.RestorePosition(), "hide" => cursor.Hide(), "show" => cursor.Show(),
                "clearLine" => cursor.ClearLine(), "clearLineAfter" => cursor.ClearLineAfter(), "clearOutput" => cursor.ClearOutput(), "clearScreen" => cursor.ClearScreen(),
                _ => throw new InvalidOperationException("Unexpected native cursor operation."),
            };
            Assert.True(frame.GetProperty("same").GetBoolean()); Assert.Same(cursor, result);
            Assert.Equal(frame.GetProperty("out").GetString(), stdout.ToString()); Assert.Equal(frame.GetProperty("err").GetString(), stderr.ToString());
            stdout.GetStringBuilder().Clear(); stderr.GetStringBuilder().Clear();
        }
    }
    [Fact]
    public void HostPositionProviderIsLazyAndDoesNotTouchOutput()
    {
        using var writer = new StringWriter(); var calls = 0;
        var cursor = new ConsoleCursor(writer, () => { calls++; return (18, 17); });
        cursor.MoveToPosition(18, 16); Assert.Equal(0, calls); Assert.Equal((18, 17), cursor.GetCurrentPosition()); Assert.Equal(1, calls);
        Assert.Equal("\u001b[17;18H", writer.ToString()); writer.Write("open"); Assert.EndsWith("open", writer.ToString());
    }
    [Fact]
    public void CoordinatesUseInvariantDigitsAndDoNotOverflowAtIntegerBoundaries()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone(); culture.NumberFormat.NegativeSign = "negative"; CultureInfo.CurrentCulture = culture;
            using var writer = new StringWriter(); new ConsoleCursor(writer).MoveUp(-12).MoveToPosition(6, int.MaxValue);
            Assert.Equal("\u001b[-12A\u001b[2147483648;6H", writer.ToString());
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }
    [Fact]
    public void WindowsPositionLookupKeepsNativeFallback()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var writer = new StringWriter(); Assert.Equal((1, 1), new ConsoleCursor(writer).GetCurrentPosition()); Assert.Equal("", writer.ToString());
    }
}
