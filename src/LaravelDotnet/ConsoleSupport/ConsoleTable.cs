using System.Collections;
using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public enum ConsoleTableOrientation { Default, Horizontal, Vertical }

/// <summary>Formats tabular console output over a caller-owned writer.</summary>
public sealed partial class ConsoleTable
{
    private OutputStyle output;
    private List<List<object?>> headers = [];
    private readonly Dictionary<object, object> rows = [];
    private long nextRow;
    private readonly Dictionary<int, ConsoleTableStyle> columnStyles = [];
    private readonly Dictionary<int, int> columnWidths = [], configuredWidths = [], maxWidths = [];
    private int[] effectiveWidths = [];
    private readonly Dictionary<string, string?> tagStyles = new(StringComparer.Ordinal);
    private readonly HashSet<ConsoleTableCell> cellLines = new(ReferenceEqualityComparer.Instance);
    private List<string> renderedLines = [];
    private int numberOfColumns;
    private static readonly ConcurrentDictionary<string, ConsoleTableStyle> styles = CreateStyles();
    public ConsoleTable(TextWriter writer) { ArgumentNullException.ThrowIfNull(writer); output = writer as OutputStyle ?? new OutputStyle(writer); Style = GetStyleDefinition("default"); }
    public ConsoleTableStyle Style { get; private set; }
    public string? HeaderTitle { get; set; }
    public string? FooterTitle { get; set; }
    public ConsoleTableOrientation Orientation { get; set; }
    public static void SetStyleDefinition(string name, ConsoleTableStyle style) { ArgumentNullException.ThrowIfNull(style); styles[name] = style; }
    public static ConsoleTableStyle GetStyleDefinition(string name) => styles.TryGetValue(name, out var style) ? style : throw new ArgumentException($"Style \"{name}\" is not defined.");
    public ConsoleTable SetStyle(string name) => SetStyle(GetStyleDefinition(name));
    public ConsoleTable SetStyle(ConsoleTableStyle style) { Style = style ?? throw new ArgumentNullException(nameof(style)); return this; }
    public ConsoleTable SetColumnStyle(int column, string name) => SetColumnStyle(column, GetStyleDefinition(name));
    public ConsoleTable SetColumnStyle(int column, ConsoleTableStyle style) { columnStyles[column] = style ?? throw new ArgumentNullException(nameof(style)); return this; }
    public ConsoleTableStyle GetColumnStyle(int column) => columnStyles.GetValueOrDefault(column) ?? Style;
    public ConsoleTable SetColumnWidth(int column, int width) { columnWidths[column] = configuredWidths[column] = width; return this; }
    public ConsoleTable SetColumnWidths(IEnumerable<int> widths) { columnWidths.Clear(); configuredWidths.Clear(); var column = 0; foreach(var width in widths) SetColumnWidth(column++, width); return this; }
    public ConsoleTable SetColumnWidths(IReadOnlyDictionary<int,int> widths) { columnWidths.Clear(); configuredWidths.Clear(); foreach(var pair in widths) SetColumnWidth(pair.Key,pair.Value); return this; }
    public ConsoleTable SetColumnMaxWidth(int column, int width) { maxWidths[column] = width; return this; }
    public ConsoleTable SetHorizontal(bool enabled = true) { Orientation = enabled ? ConsoleTableOrientation.Horizontal : ConsoleTableOrientation.Default; return this; }
    public ConsoleTable SetVertical(bool enabled = true) { Orientation = enabled ? ConsoleTableOrientation.Vertical : ConsoleTableOrientation.Default; return this; }
    public ConsoleTable SetHeaderTitle(string? title) { HeaderTitle = title; return this; }
    public ConsoleTable SetFooterTitle(string? title) { FooterTitle = title; return this; }
    public ConsoleTable SetHeaders(IEnumerable values)
    {
        var items = Values(values); headers = items.Count > 0 && TryCells(items[0], out _) ? items.Select(item => Cells(item)).ToList() : items.Count == 0 ? [] : [items]; return this;
    }
    public ConsoleTable SetRows(IEnumerable values) { rows.Clear(); nextRow = 0; return AddRows(values); }
    public ConsoleTable AddRows(IEnumerable values) { foreach(var value in Values(values)) { if(value is ConsoleTableSeparator separator) AddRow(separator); else AddRow(Cells(value)); } return this; }
    public ConsoleTable AddRow(IEnumerable cells) { rows[nextRow++] = Values(cells); return this; }
    public ConsoleTable AddRow(ConsoleTableSeparator separator) { rows[nextRow++] = separator; return this; }
    public ConsoleTable SetRow(int index, IEnumerable cells) => SetRow((object)(long)index,cells);
    public ConsoleTable SetRow(string index, IEnumerable cells) => SetRow(Arr.TryNumericKey(index,out var integer)?integer:index,cells);
    private ConsoleTable SetRow(object key,IEnumerable cells) { rows[key] = Values(cells); if(key is long integer && integer >= nextRow) nextRow = checked(integer + 1); return this; }
    public ConsoleTable AppendRow(IEnumerable cells) => Append(Values(cells));
    public ConsoleTable AppendRow(ConsoleTableSeparator separator) => Append(separator);
    private ConsoleTable Append(object row)
    {
        if(output is not ConsoleSectionOutput section) throw new InvalidOperationException("Output should be an instance of \"Symfony\\Component\\Console\\Output\\ConsoleSectionOutput\" when calling \"Symfony\\Component\\Console\\Helper\\Table::appendRow\".");
        if(!section.Decorated) { rows[nextRow++] = row; Render(); return this; }
        var previous = renderedLines;
        if(previous.Count > 0 && !section.Content.EndsWith(string.Concat(previous),StringComparison.Ordinal)) previous = [];
        rows[nextRow++] = row; var lines = RenderLines(); var common = 0;
        while(common < Math.Min(previous.Count,lines.Count) && previous[common] == lines[common]) common++;
        if(previous.Count > common) section.Clear(previous.Count - common);
        output.WriteMessage(string.Concat(lines.Skip(common)),false,ConsoleOutputOptions.Raw); renderedLines = lines; return this;
    }
    private static List<object?> Values(IEnumerable values)
    {
        ArgumentNullException.ThrowIfNull(values); if(values is string) throw new ArgumentException("Table rows and headers must be collections.",nameof(values));
        return values is IDictionary dictionary ? dictionary.Values.Cast<object?>().ToList() : values.Cast<object?>().ToList();
    }
    private static bool TryCells(object? value,out List<object?> cells)
    {
        var declaring = value?.GetType().GetMethod(nameof(ToString),Type.EmptyTypes)?.DeclaringType;
        if(value is IEnumerable enumerable && value is not string and not ConsoleTableCell && (value is IList or IDictionary || declaring == typeof(object) || declaring == typeof(ValueType))) { cells = Values(enumerable); return true; } cells = []; return false;
    }
    private static List<object?> Cells(object? value) => TryCells(value,out var cells) ? cells : throw new ArgumentException("A table row must be a collection of cells or a separator.");
    private bool Markdown => ReferenceEquals(Style,GetStyleDefinition("markdown"));
    public void Render()
    {
        if(output is ConsoleSectionOutput && output.Decorated) { var lines = RenderLines(); output.WriteMessage(string.Concat(lines),false,ConsoleOutputOptions.Raw); renderedLines = lines; return; }
        var divider = new ConsoleTableSeparator(); var horizontal = Orientation == ConsoleTableOrientation.Horizontal; var vertical = Orientation == ConsoleTableOrientation.Vertical;
        var prepared = new List<object>();
        if(horizontal)
        {
            var head = headers.FirstOrDefault() ?? [];
            for(var index = 0; index < head.Count; index++)
            {
                var row = new List<object?> { CloseStyles(head[index]) };
                foreach(var data in rows.Values.OfType<List<object?>>()) { if(index < data.Count && data[index] is not null) row.Add(CloseStyles(data[index])); else if(row[0] is not ConsoleTableCell { ColumnSpan: >= 2 }) row.Add(null); }
                prepared.Add(row);
            }
        }
        else if(vertical)
        {
            var head = (headers.FirstOrDefault() ?? []).Select(cell => CloseStyles(cell)).ToList(); var length = head.Select(cell => VisibleWidth(cell)).DefaultIfEmpty().Max();
            foreach(var data in rows.Values.OfType<List<object?>>())
            {
                if(prepared.Count > 0) prepared.Add(new List<object?> { divider });
                var spans = data.Any(cell => cell is ConsoleTableCell { ColumnSpan: >= 2 });
                for(var index = 0; index < Math.Max(head.Count,data.Count); index++)
                {
                    var cell = Text(CloseStyles(index < data.Count ? data[index] : "")); var lines = SplitCellLines(cell);
                    for(var line = 0; line < lines.Length; line++)
                    {
                        if(head.Count > 0 && !spans)
                        {
                            var label = index < head.Count ? Text(head[index]) : "";
                            prepared.Add(new List<object?> { line == 0 ? "<comment>" + Repeat(" ",length - VisibleWidth(label)) + ConsoleFormatter.EscapeTrailingBackslash(label) + "</>: " + lines[line] : Repeat(" ",length) + "  " + lines[line] });
                        }
                        else if(cell.Length > 0) prepared.Add(new List<object?> { lines[line] });
                    }
                }
            }
        }
        else
        {
            prepared.AddRange(headers.Select(row => (object)row.Select(cell => CloseStyles(cell)).ToList())); prepared.Add(divider);
            prepared.AddRange(rows.Values.Select(row => row is ConsoleTableSeparator ? row : (object)((List<object?>)row).Select(cell => CloseStyles(cell)).ToList()));
        }
        numberOfColumns = prepared.OfType<List<object?>>().Select(NumberOfColumns).DefaultIfEmpty().Max();
        var groups = BuildRows(prepared); CalculateWidths(groups);
        var needsMarkdownHeader = Markdown && (horizontal || vertical || !headers.Any(row => row.Count > 0));
        var isHeader = !horizontal; var firstRow = horizontal; var hasTitle = Arr.Truthy(HeaderTitle) && !Markdown;
        List<object?>? previousRow = null; var pending = 0;
        foreach(var group in groups)
        {
            var headerSeparatorRendered = false;
            foreach(var item in group)
            {
                if(ReferenceEquals(divider,item)) { isHeader = false; firstRow = !Markdown; continue; }
                if(item is ConsoleTableSeparator) { pending++; continue; }
                var row = (List<object?>)item; if(row.Count == 0) continue;
                if(needsMarkdownHeader) { RenderRow(Enumerable.Repeat<object?>("",numberOfColumns).ToList(),Style.CellHeaderFormat); RenderSeparator(1); needsMarkdownHeader = false; firstRow = false; }
                while(pending > 0) { RenderSeparator(2,above:previousRow,below:row); pending--; }
                if(isHeader && !headerSeparatorRendered && Style.DisplayOutsideBorder) { RenderSeparator(0,hasTitle?HeaderTitle:null,hasTitle?Style.HeaderTitleFormat:null,below:row); hasTitle = false; headerSeparatorRendered = true; }
                if(firstRow) { RenderSeparator(horizontal || !headers.Any(value => value.Count > 0)?0:1,hasTitle?HeaderTitle:null,hasTitle?Style.HeaderTitleFormat:null,previousRow,row); firstRow = false; hasTitle = false; }
                if(vertical) { isHeader = false; firstRow = false; }
                RenderRow(row,horizontal?Style.CellRowFormat:isHeader?Style.CellHeaderFormat:Style.CellRowFormat,horizontal?Style.CellHeaderFormat:null);
                if(Markdown && isHeader) { RenderSeparator(1); isHeader = false; }
                previousRow = row;
            }
        }
        while(pending > 0) { RenderSeparator(2,above:previousRow); pending--; }
        if(Style.DisplayOutsideBorder) RenderSeparator(3,FooterTitle,Style.FooterTitleFormat,previousRow);
        effectiveWidths = []; tagStyles.Clear(); cellLines.Clear(); numberOfColumns = 0;
    }
    private List<string> RenderLines()
    {
        var previous = output; using var buffer = new StringWriter { NewLine = previous.NewLine }; using var writer = new OutputStyle(buffer) { Verbosity = previous.Verbosity, Formatter = previous.Formatter, Decorated = true }; output = writer;
        try { Render(); } finally { output = previous; }
        return Regex.Matches(buffer.ToString(),@"[^\n]*\n|[^\n]+$").Select(match => match.Value).ToList();
    }
    private static ConcurrentDictionary<string,ConsoleTableStyle> CreateStyles()
    {
        var markdown = new ConsoleTableStyle().SetDefaultCrossingCharacter("|"); markdown.DisplayOutsideBorder = false;
        var compact = new ConsoleTableStyle().SetHorizontalBorderCharacters("").SetVerticalBorderCharacters("").SetDefaultCrossingCharacter(""); compact.CellRowContentFormat = "%s ";
        var guide = new ConsoleTableStyle().SetHorizontalBorderCharacters("-").SetVerticalBorderCharacters(" ").SetDefaultCrossingCharacter(" "); guide.CellHeaderFormat = "%s";
        return new(new Dictionary<string,ConsoleTableStyle>(StringComparer.Ordinal)
        {
            ["default"] = new(), ["markdown"] = markdown, ["borderless"] = new ConsoleTableStyle().SetHorizontalBorderCharacters("=").SetVerticalBorderCharacters(" ").SetDefaultCrossingCharacter(" "),
            ["compact"] = compact, ["symfony-style-guide"] = guide,
            ["box"] = new ConsoleTableStyle().SetHorizontalBorderCharacters("─").SetVerticalBorderCharacters("│").SetCrossingCharacters("┼","┌","┬","┐","┤","┘","┴","└","├"),
            ["box-double"] = new ConsoleTableStyle().SetHorizontalBorderCharacters("═","─").SetVerticalBorderCharacters("║","│").SetCrossingCharacters("┼","╔","╤","╗","╢","╝","╧","╚","╟","╠","╪","╣"),
        },StringComparer.Ordinal);
    }
}
