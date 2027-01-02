using System.Collections;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public partial class Command
{
    public void Table(IEnumerable headers,IEnumerable rows,string tableStyle = "default",IReadOnlyDictionary<int,ConsoleTableStyle>? columnStyles = null) =>
        Table(headers,(object)rows,tableStyle,columnStyles);
    public void Table(IEnumerable headers,IEnumerable rows,ConsoleTableStyle tableStyle,IReadOnlyDictionary<int,ConsoleTableStyle>? columnStyles = null) =>
        Table(headers,(object)rows,tableStyle,columnStyles);
    public void Table(IEnumerable headers,IEnumerable rows,string tableStyle,IReadOnlyDictionary<int,string> columnStyles) =>
        Table(headers,(object)rows,tableStyle,columnStyles);
    public void Table(IEnumerable headers,object rows,string tableStyle = "default",IReadOnlyDictionary<int,ConsoleTableStyle>? columnStyles = null) =>
        RenderTable(headers,rows,ConsoleTable.GetStyleDefinition(tableStyle),columnStyles);
    public void Table(IEnumerable headers,object rows,ConsoleTableStyle tableStyle,IReadOnlyDictionary<int,ConsoleTableStyle>? columnStyles = null) =>
        RenderTable(headers,rows,tableStyle,columnStyles);
    public void Table(IEnumerable headers,object rows,string tableStyle,IReadOnlyDictionary<int,string> columnStyles) =>
        RenderTable(headers,rows,ConsoleTable.GetStyleDefinition(tableStyle),columnStyles.ToDictionary(pair=>pair.Key,pair=>ConsoleTable.GetStyleDefinition(pair.Value)));
    public void Table(IEnumerable headers,object rows,ConsoleTableStyle tableStyle,IReadOnlyDictionary<int,string> columnStyles) =>
        RenderTable(headers,rows,tableStyle,columnStyles.ToDictionary(pair=>pair.Key,pair=>ConsoleTable.GetStyleDefinition(pair.Value)));
    private void RenderTable(IEnumerable headers,object rows,ConsoleTableStyle style,IReadOnlyDictionary<int,ConsoleTableStyle>? columns)
    {
        var values = rows is IArrayable arrayable ? arrayable.ToArrayValue() : rows;
        if(values is not IEnumerable sequence || values is string)
            throw new ArgumentException("Table rows must be a collection or supply an array representation.",nameof(rows));
        var table = new ConsoleTable(GetOutput()).SetHeaders(headers).SetRows(sequence).SetStyle(style);
        if(columns is not null) foreach(var pair in columns) table.SetColumnStyle(pair.Key,pair.Value);
        table.Render();
    }
}
