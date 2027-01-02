using System.Collections;
using System.Globalization;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public enum ConsoleTableAlignment { Left, Center, Right }
public enum ConsoleTablePadding { Left = 0, Right = 1, Both = 2 }

public class ConsoleTableCell
{
    private readonly string value;
    public ConsoleTableCell(string value = "", int rowSpan = 1, int columnSpan = 1, ConsoleTableCellStyle? style = null)
    {
        this.value = value ?? throw new ArgumentNullException(nameof(value)); RowSpan = rowSpan; ColumnSpan = columnSpan; Style = style;
    }
    public ConsoleTableCell(object value, int rowSpan = 1, int columnSpan = 1, ConsoleTableCellStyle? style = null) : this(ConsoleCellValue.Text(value) ?? throw new ArgumentNullException(nameof(value)), rowSpan, columnSpan, style) { }
    public int RowSpan { get; }
    public int ColumnSpan { get; }
    public ConsoleTableCellStyle? Style { get; }
    public override string ToString() => value;
    public static ConsoleTableCell FromOptions(object value, IReadOnlyDictionary<string, object?> options)
    {
        ArgumentNullException.ThrowIfNull(options); ConsoleCellValue.CheckKeys(options, ["rowspan", "colspan", "style"], "TableCell");
        options.TryGetValue("style", out var style);
        if(style is not null and not ConsoleTableCellStyle) throw new ArgumentException("The style option must be an instance of \"TableCellStyle\".");
        return new(value, options.TryGetValue("rowspan", out var rows) ? ConsoleCellValue.Integer(rows) : 1,
            options.TryGetValue("colspan", out var columns) ? ConsoleCellValue.Integer(columns) : 1, (ConsoleTableCellStyle?)style);
    }
}

public sealed class ConsoleTableSeparator(int rowSpan = 1, int columnSpan = 1, ConsoleTableCellStyle? style = null) : ConsoleTableCell("", rowSpan, columnSpan, style)
{
    public static ConsoleTableSeparator FromOptions(IReadOnlyDictionary<string, object?> options)
    {
        var cell = ConsoleTableCell.FromOptions("", options); return new(cell.RowSpan, cell.ColumnSpan, cell.Style);
    }
}

public sealed class ConsoleTableCellStyle
{
    private readonly Dictionary<string, object?> options = new(StringComparer.Ordinal)
    {
        ["fg"] = "default", ["bg"] = "default", ["options"] = null, ["align"] = "left", ["cellFormat"] = null,
    };
    public ConsoleTableCellStyle(string? foreground = "default", string? background = "default", string? textOptions = null,
        ConsoleTableAlignment alignment = ConsoleTableAlignment.Left, string? cellFormat = null)
    {
        options["fg"] = foreground; options["bg"] = background; options["options"] = textOptions;
        options["align"] = alignment switch { ConsoleTableAlignment.Left => "left", ConsoleTableAlignment.Center => "center", ConsoleTableAlignment.Right => "right", _ => throw WrongAlignment() };
        options["cellFormat"] = cellFormat;
    }
    private ConsoleTableCellStyle(IReadOnlyDictionary<string, object?> supplied)
    {
        ConsoleCellValue.CheckKeys(supplied, options.Keys, "TableCellStyle");
        if(supplied.TryGetValue("align", out var align) && align is not null && align is not ("left" or "center" or "right")) throw WrongAlignment();
        foreach(var pair in supplied) options[pair.Key] = pair.Value;
    }
    public static ConsoleTableCellStyle FromOptions(IReadOnlyDictionary<string, object?> options) { ArgumentNullException.ThrowIfNull(options); return new(options); }
    private static ArgumentException WrongAlignment() => new("Wrong align value. Value must be following: 'left', 'center', 'right'.");
    public string? Foreground => ConsoleCellValue.Text(options["fg"]);
    public string? Background => ConsoleCellValue.Text(options["bg"]);
    public string? TextOptions => ConsoleCellValue.Text(options["options"]);
    public string? CellFormat => ConsoleCellValue.Text(options["cellFormat"]);
    public ConsoleTableAlignment Alignment => options["align"] switch
    {
        "left" => ConsoleTableAlignment.Left, "center" => ConsoleTableAlignment.Center, "right" => ConsoleTableAlignment.Right,
        _ => throw new InvalidOperationException("Symfony\\Component\\Console\\Helper\\TableCellStyle::getPadByAlign(): Return value must be of type int, null returned"),
    };
    public ConsoleTablePadding Padding => Alignment switch { ConsoleTableAlignment.Left => ConsoleTablePadding.Right, ConsoleTableAlignment.Center => ConsoleTablePadding.Both, _ => ConsoleTablePadding.Left };
    public Dictionary<string, object?> GetOptions() => new(options, StringComparer.Ordinal);
    public Dictionary<string, object?> GetTagOptions() => options.Where(pair => pair.Key is "fg" or "bg" or "options" && pair.Value is not null).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
}

internal static class ConsoleCellValue
{
    internal static void CheckKeys(IReadOnlyDictionary<string, object?> supplied, IEnumerable<string> allowed, string type)
    {
        var unknown = supplied.Keys.Except(allowed, StringComparer.Ordinal).ToArray();
        if(unknown.Length > 0) throw new ArgumentException($"The {type} does not support the following options: '{string.Join("', '", unknown)}'.");
    }
    internal static string? Text(object? value)
    {
        return ConsoleTextValue.Read(value, "The cell value must be a scalar or string-convertible value.");
    }
    internal static int Integer(object? value)
    {
        if(value is null) return 0; if(value is bool boolean) return boolean ? 1 : 0;
        if(value is ICollection collection) return collection.Count > 0 ? 1 : 0;
        var text = Text(value) ?? ""; var prefix = PhpNumber.NumericPrefix().Match(text);
        if(!prefix.Success || !double.TryParse(prefix.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number)) return 0;
        return (int)Math.Clamp(Math.Truncate(number), int.MinValue, int.MaxValue);
    }
}
