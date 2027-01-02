using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleTable
{
    private static readonly Regex StyledCell = new(@"^<(\w+|(\w+=[\w,]+;?)*)>.+</(\w+|(\w+=\w+;?)*)?>$",RegexOptions.ECMAScript | RegexOptions.CultureInvariant,TimeSpan.FromSeconds(2));
    private static readonly Regex Conversion = new(@"%%|%(?:(?<position>[1-9][0-9]*)\$)?(?<flags>[-+ 0]*)(?<width>[0-9]*)(?:\.(?<precision>[0-9]+))?(?<type>[sdfFeEgGboxXuc])",RegexOptions.CultureInvariant,TimeSpan.FromSeconds(2));
    private static string Repeat(string value,int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count); if(value.Length == 0 || count == 0) return "";
        var result = new StringBuilder(checked(value.Length * count)); for(var index = 0; index < count; index++) result.Append(value); return result.ToString();
    }
    private static string Print(string format,object? value)
    {
        var argument = 0;
        return Conversion.Replace(format,match =>
        {
            if(match.Value == "%%") return "%";
            var position = match.Groups["position"].Success ? int.Parse(match.Groups["position"].Value,CultureInfo.InvariantCulture) - 1 : argument++;
            if(position != 0) throw new ArgumentException("The table format requires more than one value.");
            var text = Text(value); var type = match.Groups["type"].Value;
            int? precision = match.Groups["precision"].Success ? int.Parse(match.Groups["precision"].Value,CultureInfo.InvariantCulture) : null;
            if(type != "s")
            {
                var prefix = PhpNumber.NumericPrefix().Match(text); var number = prefix.Success ? double.Parse(prefix.Value,CultureInfo.InvariantCulture) : 0;
                var integer = double.IsFinite(number) ? unchecked((long)Math.Truncate(number)) : 0;
                text = type switch
                {
                    "d" => integer.ToString(CultureInfo.InvariantCulture), "u" => unchecked((ulong)integer).ToString(CultureInfo.InvariantCulture),
                    "b" => Convert.ToString(integer,2), "o" => Convert.ToString(integer,8), "x" => integer.ToString("x",CultureInfo.InvariantCulture), "X" => integer.ToString("X",CultureInfo.InvariantCulture),
                    "c" => ((char)(integer & 255)).ToString(),
                    "f" or "F" => number.ToString("F" + (precision ?? 6).ToString(CultureInfo.InvariantCulture),CultureInfo.InvariantCulture),
                    "e" or "E" => number.ToString(type + (precision ?? 6).ToString(CultureInfo.InvariantCulture),CultureInfo.InvariantCulture),
                    _ => number.ToString(type + (precision ?? 6).ToString(CultureInfo.InvariantCulture),CultureInfo.InvariantCulture),
                };
                if(number >= 0 && match.Groups["flags"].Value.Contains('+')) text = "+" + text;
            }
            else if(precision is { } limit && Encoding.UTF8.GetByteCount(text) > limit) text = Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text).AsSpan(0,limit));
            var width = match.Groups["width"].Length > 0 ? int.Parse(match.Groups["width"].Value,CultureInfo.InvariantCulture) : 0;
            return Pad(text,width,match.Groups["flags"].Value.Contains('0') ? "0" : " ",match.Groups["flags"].Value.Contains('-') ? ConsoleTablePadding.Right : ConsoleTablePadding.Left);
        });
    }
    private static string Pad(string content,int width,string pattern,ConsoleTablePadding padding)
    {
        var count = width - Encoding.UTF8.GetByteCount(content); if(count <= 0) return content;
        var left = padding == ConsoleTablePadding.Left ? count : padding == ConsoleTablePadding.Both ? count / 2 : 0;
        string Fill(int length)
        {
            if(length == 0) return ""; var bytes = Encoding.UTF8.GetBytes(pattern); var result = new byte[length];
            for(var index = 0; index < length; index++) result[index] = bytes[index % bytes.Length]; return Encoding.UTF8.GetString(result);
        }
        return Fill(left) + content + Fill(count - left);
    }
    private int SeparatorWidth() => ConsoleHelper.Width(Print(Style.BorderFormat,Style.BorderCharacters[3]));
    private string ColumnSeparator(bool inside) => Print(Style.BorderFormat,Style.BorderCharacters[inside ? 3 : 1]);
    private void RenderRow(List<object?> row,string cellFormat,string? firstCellFormat = null)
    {
        var result = new StringBuilder(ColumnSeparator(false)); var columns = RowColumns(row);
        for(var index = 0; index < columns.Count; index++) result.Append(RenderCell(row,columns[index],Arr.Truthy(firstCellFormat) && index == 0 ? firstCellFormat! : cellFormat)).Append(ColumnSeparator(index != columns.Count - 1));
        output.WriteLine(result.ToString());
    }
    private string RenderCell(List<object?> row,int column,string format)
    {
        var cell = column < row.Count ? row[column] : ""; var width = effectiveWidths[column];
        if(cell is ConsoleTableCell {ColumnSpan:>1} spanning) for(var next = column + 1; next < column + spanning.ColumnSpan; next++) width += SeparatorWidth() + effectiveWidths[next];
        width += Encoding.UTF8.GetByteCount(Text(cell)) - VisibleWidth(cell); var style = GetColumnStyle(column);
        if(cell is ConsoleTableSeparator) return Print(style.BorderFormat,Repeat(style.BorderCharacters[2],width));
        var content = Print(style.CellRowContentFormat,cell); var padding = style.Padding;
        if(cell is ConsoleTableCell {Style:not null} styled)
        {
            if(cellLines.Contains(styled) || !StyledCell.IsMatch(styled.ToString()))
            {
                format = styled.Style.CellFormat ?? "<" + string.Join(";",styled.Style.GetTagOptions().Select(pair => Encode(pair.Key) + "=" + Encode(pair.Value is bool boolean ? boolean ? "1" : "0" : Text(pair.Value)))) + ">%s</>";
            }
            padding = styled.Style.Padding;
        }
        return Print(format,ConsoleFormatter.EscapeTrailingBackslash(Pad(content,width,style.PaddingCharacter,padding)));
    }
    private static string Encode(string text) => Uri.EscapeDataString(text).Replace("%20","+",StringComparison.Ordinal).Replace("~","%7E",StringComparison.Ordinal);
    private void RenderSeparator(int kind,string? title = null,string? titleFormat = null,List<object?>? above = null,List<object?>? below = null)
    {
        if(numberOfColumns == 0) return;
        var borders = Style.BorderCharacters; if(!Arr.Truthy(borders[0]) && !Arr.Truthy(borders[2]) && !Arr.Truthy(Style.CrossingCharacter)) return;
        var cross = Style.CrossingCharacters;
        var (horizontal,left,middle,right) = kind switch
        {
            2 => (borders[2],cross[8],cross[0],cross[4]), 0 => (borders[0],cross[1],cross[2],cross[3]),
            1 => (borders[0],cross[9],cross[10],cross[11]), _ => (borders[0],cross[7],cross[6],cross[5]),
        };
        var aboveColumns = above is null ? null : RowColumns(above); var belowColumns = below is null ? null : RowColumns(below); var markup = new StringBuilder(left);
        for(var column = 0; column < numberOfColumns; column++)
        {
            markup.Append(Repeat(horizontal,effectiveWidths[column])); if(column == numberOfColumns - 1) { markup.Append(right); continue; }
            var borderAbove = kind != 0 && (aboveColumns is null || aboveColumns.Contains(column + 1)); var borderBelow = kind != 3 && (belowColumns is null || belowColumns.Contains(column + 1));
            markup.Append(borderAbove && borderBelow ? middle : borderBelow ? cross[2] : borderAbove ? cross[6] : horizontal);
        }
        var value = markup.ToString();
        if(title is not null)
        {
            var formatted = Print(titleFormat!,title); var titleLength = VisibleWidth(formatted); var length = ConsoleHelper.Width(value); var limit = length - 4;
            if(titleLength > limit) { var overhead = VisibleWidth(Print(titleFormat!,"")); formatted = Print(titleFormat!,ConsoleHelper.SubstringToWidth(title,limit - overhead - 3) + "..."); titleLength = VisibleWidth(formatted); }
            var start = (length - titleLength) / 2; value = Str.Substr(value,0,start) + formatted + Str.Substr(value,start + titleLength);
        }
        output.WriteLine(Print(Style.BorderFormat,value));
    }
}
