using System.Globalization;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Fluent terminal cursor controls over a caller-owned output.</summary>
public sealed class ConsoleCursor
{
    private readonly Func<(int Column, int Row)> position;
    public ConsoleCursor(TextWriter output, Func<(int Column, int Row)>? positionProvider = null)
    {
        ArgumentNullException.ThrowIfNull(output); Output = output as OutputStyle ?? new OutputStyle(output);
        position = positionProvider ?? ReadPosition;
    }
    public OutputStyle Output { get; }
    public ConsoleCursor MoveUp(int lines = 1) => Emit($"\u001b[{Number(lines)}A");
    public ConsoleCursor MoveDown(int lines = 1) => Emit($"\u001b[{Number(lines)}B");
    public ConsoleCursor MoveRight(int columns = 1) => Emit($"\u001b[{Number(columns)}C");
    public ConsoleCursor MoveLeft(int columns = 1) => Emit($"\u001b[{Number(columns)}D");
    public ConsoleCursor MoveToColumn(int column) => Emit($"\u001b[{Number(column)}G");
    public ConsoleCursor MoveToPosition(int column, int row) => Emit($"\u001b[{Number((long)row + 1)};{Number(column)}H");
    public ConsoleCursor SavePosition() => Emit("\u001b7");
    public ConsoleCursor RestorePosition() => Emit("\u001b8");
    public ConsoleCursor Hide() => Emit("\u001b[?25l");
    public ConsoleCursor Show() => Emit("\u001b[?25h\u001b[?0c");
    public ConsoleCursor ClearLine() => Emit("\u001b[2K");
    public ConsoleCursor ClearLineAfter() => Emit("\u001b[K");
    public ConsoleCursor ClearOutput() => Emit("\u001b[0J");
    public ConsoleCursor ClearScreen() => Emit("\u001b[2J");
    /// <summary>Returns one-based host coordinates, or (1, 1) when no supported terminal is available.</summary>
    public (int Column, int Row) GetCurrentPosition() => position();
    private ConsoleCursor Emit(string sequence) { Output.Write(sequence); return this; }
    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static (int Column, int Row) ReadPosition()
    {
        if (OperatingSystem.IsWindows() || Console.IsOutputRedirected) return (1, 1);
        try { var (left, top) = Console.GetCursorPosition(); return (left + 1, top + 1); }
        catch (IOException) { return (1, 1); }
        catch (PlatformNotSupportedException) { return (1, 1); }
    }
}
