using System.Collections;

namespace LaravelDotnet.ConsoleSupport;

public partial class Command
{
    public void Table(IEnumerable headers,IEnumerable rows,string tableStyle = "default",IReadOnlyDictionary<int,ConsoleTableStyle>? columnStyles = null) =>
        RenderTable(headers,rows,ConsoleTable.GetStyleDefinition(tableStyle),columnStyles);
    public void Table(IEnumerable headers,IEnumerable rows,ConsoleTableStyle tableStyle,IReadOnlyDictionary<int,ConsoleTableStyle>? columnStyles = null) =>
        RenderTable(headers,rows,tableStyle,columnStyles);
    public void Table(IEnumerable headers,IEnumerable rows,string tableStyle,IReadOnlyDictionary<int,string> columnStyles) =>
        RenderTable(headers,rows,ConsoleTable.GetStyleDefinition(tableStyle),columnStyles.ToDictionary(pair=>pair.Key,pair=>ConsoleTable.GetStyleDefinition(pair.Value)));
    private void RenderTable(IEnumerable headers,IEnumerable rows,ConsoleTableStyle style,IReadOnlyDictionary<int,ConsoleTableStyle>? columns)
    {
        var table = new ConsoleTable(GetOutput()).SetHeaders(headers).SetRows(rows).SetStyle(style);
        if(columns is not null) foreach(var pair in columns) table.SetColumnStyle(pair.Key,pair.Value);
        table.Render();
    }
}
