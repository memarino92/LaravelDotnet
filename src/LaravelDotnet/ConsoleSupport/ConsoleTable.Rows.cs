using System.Collections;
using System.Text.RegularExpressions;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleTable
{
    private static readonly Regex CellTags = new(@"(?<!\\)<(?:[A-Za-z](?>(?:[^\\<>]+|\\.))*|/(?:[A-Za-z][^<>]*)?)>",RegexOptions.CultureInvariant,TimeSpan.FromSeconds(2));
    private static string Text(object? cell) => ConsoleCellValue.Text(cell) ?? "";
    private int VisibleWidth(object? cell) => ConsoleHelper.Width(ConsoleHelper.RemoveDecoration(output.Formatter,Text(cell)));
    private static int NumberOfColumns(List<object?> row) => row.Sum(cell => cell is ConsoleTableCell tableCell ? tableCell.ColumnSpan : 1);
    private static int CellPosition(List<object?> row,int column)
    {
        var position = 0; foreach(var cell in row) { if(column <= 0) break; column -= cell is ConsoleTableCell tableCell ? tableCell.ColumnSpan : 1; position++; } return position;
    }
    private List<int> RowColumns(List<object?> row)
    {
        var columns = Enumerable.Range(0,numberOfColumns).ToList();
        for(var index = 0; index < row.Count; index++) if(row[index] is ConsoleTableCell {ColumnSpan:>1} cell) columns.RemoveAll(column => column > index && column < index + cell.ColumnSpan);
        return columns;
    }
    private static List<object?> CopyRow(List<object?> row) => row.Select(cell => cell is ConsoleTableCell tableCell ? (object?)new ConsoleTableCell("",columnSpan:tableCell.ColumnSpan) : "").ToList();
    private string[] SplitCellLines(string value) => Text(CloseStyles(value.Replace("\r\n","\n",StringComparison.Ordinal),"\n")).Split('\n');
    private object? CloseStyles(object? cell,string? eol = null)
    {
        if(cell is null || cell is not string && cell.GetType().GetMethod(nameof(ToString),Type.EmptyTypes)?.DeclaringType is var declaring && (declaring == typeof(object) || declaring == typeof(ValueType))) return cell;
        var value = Text(cell); if(!value.Contains('<') || eol is not null && !value.Contains(eol,StringComparison.Ordinal)) return cell;
        var lines = eol is null ? [value] : value.Split(eol,StringSplitOptions.None);
        List<List<(string Tag,string Style,string Close)>> open = [[]];
        foreach(var line in lines)
        {
            var tags = new List<(string Tag,string Style,string Close)>(open[^1]);
            foreach(Match match in CellTags.Matches(line))
            {
                var tag = match.Value; string? codes = null;
                if(tag != "</>")
                {
                    var name = tag[1..].TrimStart('/');
                    if(!tagStyles.TryGetValue(name,out codes))
                    {
                        codes = output.Formatter.Format("<" + name).Length == 0 ? output.Formatter.StyleStack.Pop().Apply("") : null; tagStyles[name] = codes;
                    }
                    if(codes is null) continue;
                    if(tag[1] != '/') { tags.Add((tag,codes,tag[1..^1].IndexOfAny(['<','>']) >= 0 ? "</>" : "</" + tag[1..])); continue; }
                }
                if(tags.Count == 0) continue;
                if(tag == "</>") tags.RemoveAt(tags.Count - 1);
                else for(var index = tags.Count - 1; index >= 0; index--) if(tags[index].Style == codes) { tags.RemoveRange(index,tags.Count - index); break; }
            }
            open.Add(tags);
        }
        if(!open.Skip(1).Take(eol is null ? open.Count : open.Count - 2).Any(tags => tags.Count > 0)) return cell;
        for(var index = 0; index < lines.Length; index++)
        {
            var text = lines[index].TrimEnd('\\'); lines[index] = string.Concat(open[index].Select(tag => tag.Tag)) + text + string.Concat(open[index + 1].AsEnumerable().Reverse().Select(tag => tag.Close)) + lines[index][text.Length..];
        }
        value = string.Join(eol ?? "",lines);
        return cell is ConsoleTableCell tableCell ? new ConsoleTableCell(value,tableCell.RowSpan,tableCell.ColumnSpan,tableCell.Style) : value;
    }
    private void FillNextRows(List<object> data,int line)
    {
        if(data[line] is not List<object?> row) return;
        var pending = new Dictionary<int,ConsoleTableCell>(); var column = 0;
        for(var index = 0; index < row.Count; index++)
        {
            var cell = row[index];
            if(cell is not null)
            {
                try { _ = Text(cell); }
                catch(ArgumentException) { throw new ArgumentException($"A cell must be a TableCell, a scalar or an object implementing \"__toString()\", \"{(cell is IEnumerable ? "array" : cell.GetType().Name)}\" given."); }
            }
            if(cell is ConsoleTableCell {RowSpan:>1} spanning)
            {
                var remaining = spanning.RowSpan - 1; var value = ""; var original = spanning.ToString();
                if(original.Contains('\n'))
                {
                    var eol = original.Contains("\r\n",StringComparison.Ordinal) ? "\r\n" : "\n"; var lines = SplitCellLines(original);
                    var first = new ConsoleTableCell(lines[0],columnSpan:spanning.ColumnSpan,style:spanning.Style); row[index] = first; cellLines.Add(first);
                    remaining = Math.Max(remaining,lines.Length - 1); value = string.Join(eol,lines.Skip(1));
                }
                var next = new ConsoleTableCell(value,remaining,spanning.ColumnSpan,spanning.Style); pending[column] = next; cellLines.Add(next);
            }
            column += cell is ConsoleTableCell tableCell ? tableCell.ColumnSpan : 1;
        }
        if(pending.Count == 0) return;
        if(line + 1 < data.Count && data[line + 1] is List<object?> target && NumberOfColumns(target) + pending.Values.Sum(cell => cell.ColumnSpan) <= numberOfColumns)
        {
            foreach(var pair in pending) target.Insert(CellPosition(target,pair.Key),pair.Value);
        }
        else
        {
            var copy = CopyRow(row);
            foreach(var pair in pending) { var position = CellPosition(copy,pair.Key); if(position < copy.Count) copy.RemoveAt(position); copy.Insert(position,pair.Value); }
            data.Insert(line + 1,copy);
        }
    }
    private List<object?> FillCells(List<object?> row)
    {
        var result = new List<object?>();
        foreach(var cell in row)
        {
            result.Add(cell);
            if(cell is ConsoleTableCell {ColumnSpan:>1} spanning)
            {
                if(Markdown) result[^1] = new ConsoleTableCell(spanning.ToString(),style:spanning.Style);
                for(var index = 1; index < spanning.ColumnSpan; index++) result.Add("");
            }
        }
        return result.Count == 0 ? row : result;
    }
    private List<List<object>> BuildRows(List<object> data)
    {
        var extra = new Dictionary<int,SortedDictionary<int,List<object?>>>();
        for(var rowIndex = 0; rowIndex < data.Count; rowIndex++)
        {
            FillNextRows(data,rowIndex); if(data[rowIndex] is not List<object?> row) continue;
            var firstColumn = 0; var previousSpan = 0;
            for(var column = 0; column < row.Count; column++)
            {
                var cell = row[column]; firstColumn += previousSpan; var span = previousSpan = cell is ConsoleTableCell tableCell ? tableCell.ColumnSpan : 1;
                var wrappedWidth = 0; var applied = new List<(bool Max,int Column)>(); var borderWidth = SeparatorWidth() + ConsoleHelper.Width(Style.CellRowContentFormat) - 2;
                for(var index = firstColumn; index < firstColumn + span; index++)
                {
                    if(maxWidths.TryGetValue(index,out var maximum)) { wrappedWidth += maximum; applied.Add((true,index)); }
                    else if(columnWidths.GetValueOrDefault(index) > 0 && span > 1) { wrappedWidth += columnWidths[index]; applied.Add((false,index)); }
                }
                if(applied.Count == 1 && span > 1) wrappedWidth *= span; else if(applied.Count > 1) wrappedWidth += (applied.Count - 1) * borderWidth;
                var cellStyle = (cell as ConsoleTableCell)?.Style; var cellWidth = VisibleWidth(cell); var wrapped = wrappedWidth != 0 && cellWidth > wrappedWidth;
                object? content = wrapped ? output.Formatter.FormatAndWrap(Text(cell),wrappedWidth).Replace("<","\\<",StringComparison.Ordinal).Replace(">","\\>",StringComparison.Ordinal) : cell;
                if(span > 1 && wrappedWidth > 0)
                {
                    var processed = new HashSet<int>(); cellWidth = Math.Min(cellWidth,wrappedWidth);
                    foreach(var item in applied)
                    {
                        if(item.Max && cellWidth >= maxWidths[item.Column]) { var width = maxWidths[item.Column]; columnWidths[item.Column] = width; processed.Add(item.Column); cellWidth -= width + borderWidth; }
                        else if(!item.Max && configuredWidths.GetValueOrDefault(item.Column) > 0) { processed.Add(item.Column); cellWidth -= configuredWidths[item.Column] + borderWidth; }
                    }
                    for(var index = firstColumn; index < firstColumn + span; index++) if(!processed.Contains(index)) columnWidths[index] = Math.Max(configuredWidths.GetValueOrDefault(index),cellWidth + borderWidth);
                }
                if(Markdown && content is not ConsoleTableSeparator)
                {
                    var escaped = Text(content).Replace("|","\\|",StringComparison.Ordinal);
                    escaped = Regex.Replace(escaped,@"\\+(?=[\r\n])",match => match.Value + match.Value + "\\"); escaped = Regex.Replace(escaped,@"\r\n?|\n","<br>");
                    row[column] = content is ConsoleTableCell || span > 1 || cellStyle is not null ? new ConsoleTableCell(escaped,columnSpan:span,style:cellStyle) : escaped; continue;
                }
                if(!wrapped && !Text(content).Contains('\n')) continue;
                var normalized = wrapped ? Text(content) : Text(CloseStyles(Text(content).Replace("\r\n","\n",StringComparison.Ordinal),"\n"));
                var escapedLines = string.Join("\n",Regex.Split(normalized,@"\r?\n").Select(ConsoleFormatter.EscapeTrailingBackslash));
                var lines = escapedLines.Replace("\n","<fg=default;bg=default></>\n",StringComparison.Ordinal).Split('\n');
                for(var line = 0; line < lines.Length; line++)
                {
                    object? value = lines[line]; if(span > 1 || cellStyle is not null) { var styled = new ConsoleTableCell(lines[line],columnSpan:span,style:cellStyle); value = styled; cellLines.Add(styled); }
                    if(line == 0) row[column] = value;
                    else
                    {
                        if(!extra.TryGetValue(rowIndex,out var group)) extra[rowIndex] = group = [];
                        if(!group.TryGetValue(line,out var copy)) group[line] = copy = CopyRow(row);
                        copy[column] = value;
                    }
                }
            }
        }
        var result = new List<List<object>>();
        for(var index = 0; index < data.Count; index++)
        {
            var group = new List<object> { data[index] is ConsoleTableSeparator ? data[index] : FillCells((List<object?>)data[index]) };
            if(extra.TryGetValue(index,out var additions)) group.AddRange(additions.Values.Select(row => (object)FillCells(row))); result.Add(group);
        }
        return result;
    }
    private void CalculateWidths(List<List<object>> groups)
    {
        var widths = new int[numberOfColumns];
        foreach(var original in groups.SelectMany(group => group).OfType<List<object?>>())
        {
            var row = original.ToList();
            for(var index = 0; index < original.Count; index++)
            {
                if(original[index] is not ConsoleTableCell {ColumnSpan:>1} cell) continue;
                var length = VisibleWidth(cell); if(length <= 0) continue; var chunk = (int)Math.Ceiling(length / (double)cell.ColumnSpan);
                for(var position = 0; length > 0; position++) { while(row.Count <= index + position) row.Add(""); row[index + position] = Repeat(" ",Math.Min(chunk,length)); length -= chunk; }
            }
            for(var column = 0; column < numberOfColumns; column++)
            {
                var width = Math.Max(column < row.Count && row[column] is not null ? VisibleWidth(row[column]) : 0,columnWidths.GetValueOrDefault(column));
                if(maxWidths.TryGetValue(column,out var maximum) && !Markdown) width = Math.Min(maximum,width); widths[column] = Math.Max(widths[column],width);
            }
        }
        effectiveWidths = Enumerable.Range(0,numberOfColumns).Select(column => widths[column] + ConsoleHelper.Width(GetColumnStyle(column).CellRowContentFormat) - 2).ToArray();
    }
}
