using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleTableModelTests
{
    private static JsonDocument Fixture()=>JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","console-table-models.json")));
    public static IEnumerable<object[]> CellStyles() {using var doc=Fixture(); var index=0; foreach(var row in doc.RootElement.GetProperty("cellStyles").EnumerateArray()) yield return [index++,row.GetRawText()];}
    public static IEnumerable<object[]> Cells() {using var doc=Fixture(); var index=0; foreach(var row in doc.RootElement.GetProperty("cells").EnumerateArray()) yield return [index++,row.GetRawText()];}
    private static Dictionary<string,object?> Options(JsonElement element)=>element.EnumerateObject().ToDictionary(pair=>pair.Name,pair=>Value(pair.Value),StringComparer.Ordinal);
    private static object? Value(JsonElement element)=>element.ValueKind switch
    {
        JsonValueKind.Null=>null, JsonValueKind.String=>element.GetString(), JsonValueKind.True=>true, JsonValueKind.False=>false,
        JsonValueKind.Number=>element.TryGetInt64(out var integer)?integer:element.GetDouble(), JsonValueKind.Array=>element.EnumerateArray().Select(Value).ToArray(),
        JsonValueKind.Object when element.TryGetProperty("$style",out var style)=>ConsoleTableCellStyle.FromOptions(Options(style)),
        JsonValueKind.Object when element.GetProperty("kind").GetString()=="stringable-iterable"=>new IterableCell(element.GetProperty("text").GetString()!),
        JsonValueKind.Object=>new StringValue(element.GetProperty("text").GetString()!), _=>throw new InvalidOperationException(),
    };
    private sealed record StringValue(string Text) {public override string ToString()=>Text;}
    private sealed class IterableCell(string value):ConsoleTableCell(value),IEnumerable<int>
    {
        public IEnumerator<int> GetEnumerator() {yield return 1;}
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()=>GetEnumerator();
    }
    private static void EqualJson(JsonElement expected,object? actual)=>Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()),JsonSerializer.SerializeToNode(actual)),$"Expected {expected.GetRawText()}, received {JsonSerializer.Serialize(actual)}");
    private static object StyleState(ConsoleTableCellStyle style)
    {
        int? padding=null; string? error=null; try {padding=(int)style.Padding;} catch(InvalidOperationException failure) {error=failure.Message;}
        return new {options=style.GetOptions(),tags=style.GetTagOptions(),padding,cellFormat=style.CellFormat,paddingError=error};
    }
    private static void EqualStyle(JsonElement expected,ConsoleTableCellStyle style)
    {
        var node=JsonNode.Parse(expected.GetRawText())!.AsObject(); node.Remove("warnings"); using var document=JsonDocument.Parse(node.ToJsonString()); EqualJson(document.RootElement,StyleState(style));
    }
    [Theory,MemberData(nameof(CellStyles))]
    public void CellStyleConstructionMatchesSymfony(int index,string reference)
    {
        _=index; using var doc=JsonDocument.Parse(reference); var row=doc.RootElement; var options=Options(row.GetProperty("options"));
        if(row.GetProperty("error").ValueKind==JsonValueKind.String) {Assert.Equal(row.GetProperty("error").GetString(),Assert.Throws<ArgumentException>(()=>ConsoleTableCellStyle.FromOptions(options)).Message); return;}
        var style=ConsoleTableCellStyle.FromOptions(options); EqualStyle(row.GetProperty("result"),style);
        var snapshot=style.GetOptions(); snapshot["fg"]="changed"; Assert.NotEqual("changed",style.Foreground);
    }
    [Theory,MemberData(nameof(Cells))]
    public void CellsAndSeparatorsMatchSymfony(int index,string reference)
    {
        _=index; using var doc=JsonDocument.Parse(reference); var row=doc.RootElement; var options=Options(row.GetProperty("options")); var value=Value(row.GetProperty("value"))!;
        ConsoleTableCell Build()=>row.GetProperty("separator").GetBoolean()?ConsoleTableSeparator.FromOptions(options):ConsoleTableCell.FromOptions(value,options);
        if(row.GetProperty("error").ValueKind==JsonValueKind.String) {Assert.Equal(row.GetProperty("error").GetString(),Assert.Throws<ArgumentException>(()=>Build()).Message); return;}
        var cell=Build(); var expected=row.GetProperty("result"); Assert.Equal(expected.GetProperty("value").GetString(),cell.ToString()); Assert.Equal(expected.GetProperty("rows").GetInt32(),cell.RowSpan); Assert.Equal(expected.GetProperty("columns").GetInt32(),cell.ColumnSpan);
        Assert.Equal(expected.GetProperty("separator").GetBoolean(),cell is ConsoleTableSeparator);
        var formatter=new ConsoleFormatter(); Assert.Equal(expected.GetProperty("formatted").GetString(),formatter.Format(cell)); Assert.Equal(expected.GetProperty("formattedValue").GetString(),formatter.Format(value));
        if(expected.GetProperty("style").ValueKind==JsonValueKind.Null) Assert.Null(cell.Style); else {EqualStyle(expected.GetProperty("style"),cell.Style!); Assert.Same(options["style"],cell.Style);}
    }
    private static object TableState(ConsoleTableStyle style)=>new {padding=style.PaddingCharacter,padType=(int)style.Padding,borders=style.BorderCharacters,crossings=style.CrossingCharacters,cross=style.CrossingCharacter,header=style.CellHeaderFormat,row=style.CellRowFormat,content=style.CellRowContentFormat,border=style.BorderFormat,headerTitle=style.HeaderTitleFormat,footerTitle=style.FooterTitleFormat,outside=style.DisplayOutsideBorder};
    [Fact]
    public void TableStyleMutationAndClonesMatchSymfony()
    {
        using var doc=Fixture(); ConsoleTableStyle?[] styles=[new(),null];
        foreach(var frame in doc.RootElement.GetProperty("program").EnumerateArray())
        {
            var action=frame.GetProperty("action"); var style=styles[action[1].GetInt32()]; string? error=null;
            try {switch(action[0].GetString())
            {
                case "snapshot": break;
                case "padding": Assert.Same(style,style!.SetPaddingCharacter(action[2].GetString()!)); break;
                case "pad": Assert.Same(style,style!.SetPadding((ConsoleTablePadding)action[2].GetInt32())); break;
                case "horizontal": style!.SetHorizontalBorderCharacters(action[2].GetString()!,action[3].GetString()); break;
                case "vertical": style!.SetVerticalBorderCharacters(action[2].GetString()!,action[3].GetString()); break;
                case "default-cross": style!.SetDefaultCrossingCharacter(action[2].GetString()!); break;
                case "crossings": var values=action[2].EnumerateArray().Select(value=>value.GetString()!).ToArray(); style!.SetCrossingCharacters(values[0],values[1],values[2],values[3],values[4],values[5],values[6],values[7],values[8],values.Length>9?values[9]:null,values.Length>10?values[10]:null,values.Length>11?values[11]:null); break;
                case "clone": styles[1]=styles[0]!.Clone(); break;
                case "formats": style!.CellHeaderFormat="H:%s"; style.CellRowFormat="R:%s"; style.CellRowContentFormat="[%s]"; style.BorderFormat="B:%s"; style.HeaderTitleFormat="T:%s"; style.FooterTitleFormat="F:%s"; break;
                case "outside": style!.DisplayOutsideBorder=action[2].GetBoolean(); break;
            }} catch(Exception failure) when(failure is ArgumentException or InvalidOperationException) {error=failure.Message;}
            Assert.Equal(frame.GetProperty("error").GetString(),error);
            for(var index=0;index<styles.Length;index++) {if(styles[index] is null) Assert.Equal(JsonValueKind.Null,frame.GetProperty("styles")[index].ValueKind); else EqualJson(frame.GetProperty("styles")[index],TableState(styles[index]!));}
        }
    }
}
