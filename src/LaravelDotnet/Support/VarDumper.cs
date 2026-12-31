using System.Text.Json;
using System.Text.Json.Serialization;

namespace LaravelDotnet.Support;

// Symfony VarDumper handler conventions; see LICENSE.symfony.md.
// CLR formatting and execution-flow storage are original MIT-licensed adaptations.
public delegate object? DumpHandler(object? value, string? label);

public static class VarDumper
{
    private static readonly AsyncLocal<DumpHandler?> Handler = new();
    private static readonly JsonSerializerOptions ConsoleOptions = new()
    {
        WriteIndented = true,
        IncludeFields = true,
        ReferenceHandler = ReferenceHandler.IgnoreCycles,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };
    public static DumpHandler? SetHandler(DumpHandler? handler)
    {
        var previous = Handler.Value;
        Handler.Value = handler;
        return previous;
    }
    public static object? Dump(object? value, string? label = null)
    {
        var handler = Handler.Value ??= WriteConsole;
        return handler(value, label);
    }
    public static DumpHandler CreateConsoleHandler(TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        return (value, label) => WriteConsole(writer, value, label);
    }
    private static object? WriteConsole(object? value, string? label) => WriteConsole(Console.Out, value, label);
    private static object? WriteConsole(TextWriter writer, object? value, string? label)
    {
        string formatted;
        try { formatted = JsonSerializer.Serialize(value, value?.GetType() ?? typeof(object), ConsoleOptions); }
        catch (Exception error) when (error is JsonException or NotSupportedException)
        {
            formatted = value?.ToString() ?? "null";
        }
        writer.WriteLine(label is null ? formatted : label + ": " + formatted);
        return null;
    }
}
