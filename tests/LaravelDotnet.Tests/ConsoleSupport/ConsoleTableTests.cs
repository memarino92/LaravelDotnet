using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

[Collection("Console tables")]
public sealed class ConsoleTableTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","console-tables.json")));
        var index=0; foreach(var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++,row.GetRawText()];
    }
    private static object? Value(JsonElement value)=>value.ValueKind switch
    {
        JsonValueKind.Null=>null,JsonValueKind.String=>value.GetString(),JsonValueKind.True=>true,JsonValueKind.False=>false,
        JsonValueKind.Number=>value.TryGetInt64(out var integer)?(object)integer:value.GetDouble(),
        JsonValueKind.Array=>value.EnumerateArray().Select(Value).ToArray(),
        JsonValueKind.Object when value.GetProperty("kind").GetString()=="iterableText"=>new IterableText(value.GetProperty("value").GetString()!),
        JsonValueKind.Object=>Cell(value),_=>throw new InvalidOperationException(),
    };
    private sealed class IterableText(string text):IEnumerable<int>
    {
        public override string ToString()=>text;
        public IEnumerator<int> GetEnumerator() {yield return 1;}
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()=>GetEnumerator();
    }
    private static ConsoleTableCell Cell(JsonElement value)
    {
        var style=value.GetProperty("style").ValueKind==JsonValueKind.Null?null:ConsoleTableCellStyle.FromOptions(value.GetProperty("style").EnumerateObject().ToDictionary(pair=>pair.Name,pair=>Value(pair.Value),StringComparer.Ordinal));
        var rows=value.GetProperty("rowSpan").GetInt32(); var columns=value.GetProperty("columnSpan").GetInt32();
        return value.GetProperty("kind").GetString()=="separator"?new ConsoleTableSeparator(rows,columns,style):new ConsoleTableCell(value.GetProperty("value").GetString()!,rows,columns,style);
    }
    private static ConsoleTableStyle Style(JsonElement value)
    {
        if(value.ValueKind==JsonValueKind.String) return ConsoleTable.GetStyleDefinition(value.GetString()!);
        var style=new ConsoleTableStyle {PaddingCharacter=value.GetProperty("padding").GetString()!,Padding=(ConsoleTablePadding)value.GetProperty("padType").GetInt32(),CellHeaderFormat=value.GetProperty("header").GetString()!,CellRowFormat=value.GetProperty("row").GetString()!,CellRowContentFormat=value.GetProperty("content").GetString()!,BorderFormat=value.GetProperty("border").GetString()!,HeaderTitleFormat=value.GetProperty("headerTitle").GetString()!,FooterTitleFormat=value.GetProperty("footerTitle").GetString()!,DisplayOutsideBorder=value.GetProperty("outside").GetBoolean()};
        var borders=value.GetProperty("borders").EnumerateArray().Select(item=>item.GetString()!).ToArray(); style.SetHorizontalBorderCharacters(borders[0],borders[2]).SetVerticalBorderCharacters(borders[1],borders[3]);
        var cross=value.GetProperty("crossings").EnumerateArray().Select(item=>item.GetString()!).ToArray(); style.SetCrossingCharacters(cross[0],cross[1],cross[2],cross[3],cross[4],cross[5],cross[6],cross[7],cross[8],cross[9],cross[10],cross[11]); return style;
    }
    [Theory,MemberData(nameof(Cases))]
    public void RenderingMatchesPinnedProvidersAndNativeScenarios(int index,string reference)
    {
        _=index; using var document=JsonDocument.Parse(reference); var row=document.RootElement;
        using var buffer=new StringWriter {NewLine=row.GetProperty("newline").GetString()!}; using var output=new OutputStyle(buffer);
        output.Formatter=new ConsoleFormatter(row.GetProperty("decorated").GetBoolean(),colorMode:ConsoleColorMode.Ansi4,supportsHyperlinks:true);
        var table=new ConsoleTable(output).SetHeaders((object?[])Value(row.GetProperty("headers"))!).SetStyle(Style(row.GetProperty("style")));
        var rows=(object?[])Value(row.GetProperty("rows"))!;
        switch(row.GetProperty("entry").GetString())
        {
            case "command":
            case "set": table.SetRows(rows); break;
            case "add": table.AddRows(rows); break;
            case "each": foreach(var value in rows) {if(value is ConsoleTableSeparator separator) table.AddRow(separator); else table.AddRow((object?[])value!);} break;
        }
        table.Orientation=row.GetProperty("orientation").GetString() switch {"horizontal"=>ConsoleTableOrientation.Horizontal,"vertical"=>ConsoleTableOrientation.Vertical,_=>ConsoleTableOrientation.Default};
        var extra=row.GetProperty("extra");
        if(extra.TryGetProperty("headerTitle",out var header)) table.HeaderTitle=header.GetString();
        if(extra.TryGetProperty("footerTitle",out var footer)) table.FooterTitle=footer.GetString();
        if(extra.TryGetProperty("columnStyles",out var columnStyles)) foreach(var pair in columnStyles.EnumerateObject()) table.SetColumnStyle(int.Parse(pair.Name,System.Globalization.CultureInfo.InvariantCulture),Style(pair.Value));
        foreach(var property in new[]{"widths","maxWidths"}) if(extra.TryGetProperty(property,out var widths))
        {
            var pairs=widths.ValueKind==JsonValueKind.Array?widths.EnumerateArray().Select((value,column)=>(column,value.GetInt32())):widths.EnumerateObject().Select(pair=>(int.Parse(pair.Name,System.Globalization.CultureInfo.InvariantCulture),pair.Value.GetInt32()));
            foreach(var (column,width) in pairs) {if(property=="widths") table.SetColumnWidth(column,width); else table.SetColumnMaxWidth(column,width);}
        }
        if(row.GetProperty("error").ValueKind==JsonValueKind.String) {Assert.Equal(row.GetProperty("error").GetString(),Assert.ThrowsAny<Exception>(()=>table.Render()).Message); return;}
        if(row.GetProperty("entry").GetString()=="command")
        {
            var command=new Command(); command.SetOutput(output); command.Table((object?[])Value(row.GetProperty("headers"))!,rows,Style(row.GetProperty("style")),extra.TryGetProperty("columnStyles",out var configured)?configured.EnumerateObject().ToDictionary(pair=>int.Parse(pair.Name,System.Globalization.CultureInfo.InvariantCulture),pair=>Style(pair.Value)):null);
        }
        else table.Render();
        Assert.Equal(row.GetProperty("output").GetString(),buffer.ToString());
    }
    public static IEnumerable<object[]> Programs()
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","console-tables.json")));
        var index=0; foreach(var row in document.RootElement.GetProperty("programs").EnumerateArray()) yield return [index++,row.GetRawText()];
    }
    [Theory,MemberData(nameof(Programs))]
    public void RepeatedRenderingAndSectionAppendsMatchNative(int index,string reference)
    {
        _=index; using var document=JsonDocument.Parse(reference); var row=document.RootElement; using var buffer=new StringWriter {NewLine=row.GetProperty("newline").GetString()!};
        using var root=new OutputStyle(buffer); root.Formatter=new ConsoleFormatter(row.GetProperty("decorated").GetBoolean(),colorMode:ConsoleColorMode.Ansi4,supportsHyperlinks:true);
        var sectionMode=row.GetProperty("sectionMode").GetBoolean(); var group=new ConsoleSections(root,()=>80); using var section=sectionMode?group.CreateSection():null; using var other=sectionMode?group.CreateSection():null;
        var output=(OutputStyle?)section??root; var table=new ConsoleTable(output).SetStyle(row.GetProperty("style").GetString()!).SetHeaders(new[]{"A","B"}).SetRows(new[]{new[]{"one","two"}});
        foreach(var frame in row.GetProperty("frames").EnumerateArray())
        {
            var action=frame.GetProperty("action"); string? error=null;
            try {switch(action[0].GetString())
            {
                case "render": table.Render(); break;
                case "other": other!.WriteLine(action[1].GetString()); break;
                case "append": table.AppendRow((object?[])Value(action[1])!); break;
                case "clear": section!.Clear(); break;
                case "prefix": section!.Write("prefix"); break;
                case "row": if(action[1].ValueKind==JsonValueKind.String) table.SetRow(action[1].GetString()!,(object?[])Value(action[2])!); else table.SetRow(action[1].GetInt32(),(object?[])Value(action[2])!); break;
                case "width": table.SetColumnWidth(action[1].GetInt32(),action[2].GetInt32()); break;
                case "max": table.SetColumnMaxWidth(action[1].GetInt32(),action[2].GetInt32()); break;
                case "widths": table.SetColumnWidths(action[1].EnumerateArray().Select(item=>item.GetInt32())); break;
                case "rows": table.SetRows((object?[])Value(action[1])!); break;
            }} catch(Exception failure) {error=failure.Message;}
            Assert.Equal(frame.GetProperty("error").GetString(),error); Assert.Equal(frame.GetProperty("output").GetString(),buffer.ToString()); buffer.GetStringBuilder().Clear();
            if(sectionMode) {Assert.Equal(frame.GetProperty("content")[0].GetString(),section!.Content); Assert.Equal(frame.GetProperty("content")[1].GetString(),other!.Content);}
        }
    }
    [Fact]
    public void StylesAndErrorsPreserveTheirNativeContracts()
    {
        using var buffer=new StringWriter(); var table=new ConsoleTable(buffer);
        Assert.Same(ConsoleTable.GetStyleDefinition("default"),table.Style); Assert.Same(table.Style,table.GetColumnStyle(12));
        var custom=new ConsoleTableStyle().SetPaddingCharacter("0"); ConsoleTable.SetStyleDefinition("native-custom",custom);
        Assert.Same(table,table.SetStyle("native-custom")); Assert.Same(custom,table.Style);
        Assert.Equal("Style \"absent\" is not defined.",Assert.Throws<ArgumentException>(()=>table.SetStyle("absent")).Message);
        Assert.Throws<InvalidOperationException>(()=>table.AppendRow(new[]{"row"}));
        table.SetHeaders(new[]{"A"}).SetRows(new[]{new[]{"value"}}).Render(); table.Render(); buffer.Write("open"); Assert.EndsWith("open",buffer.ToString());
    }
    public static IEnumerable<object[]> HelperCases()
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","console-tables.json")));
        foreach(var row in document.RootElement.GetProperty("helperCases").EnumerateArray()) yield return [row.GetRawText()];
    }
    private sealed class ArrayableRows(object rows):IArrayable,System.Collections.IEnumerable
    {
        public int Conversions {get;private set;}
        public object ToArrayValue() {Conversions++; return rows;}
        public System.Collections.IEnumerator GetEnumerator()=>throw new InvalidOperationException("Array conversion must precede iteration.");
    }
    [Theory,MemberData(nameof(HelperCases))]
    public void CommandConvertsArrayableRowsBeforeIteration(string reference)
    {
        using var document=JsonDocument.Parse(reference); var row=document.RootElement;
        var values=new Dictionary<string,object?> {
            ["first"]=new Dictionary<string,object?> {["left"]="<info>日本</info>",["right"]="one"},
            ["second"]=new Dictionary<string,object?> {["left"]="😀",["right"]="two"}
        };
        object rows=row.GetProperty("kind").GetString() switch {
            "arrayable"=>new ArrayableRows(values),
            "collection"=>new Collection(values),
            "nestedCollection"=>new Collection(values.ToDictionary(pair=>pair.Key,pair=>(object?)new Collection(pair.Value))),
            _=>values
        };
        using var buffer=new StringWriter {NewLine=row.GetProperty("newline").GetString()!};
        using var output=new OutputStyle(buffer) {Formatter=new ConsoleFormatter(row.GetProperty("decorated").GetBoolean(),colorMode:ConsoleColorMode.Ansi4,supportsHyperlinks:true)};
        var command=new Command(); command.SetOutput(output); var columns=new Dictionary<int,string> {[0]="compact"}; var style=row.GetProperty("style").GetString()!;
        if(rows is Collection collection)
        {
            command.Table(new[]{"Name","Value"},collection,row.GetProperty("objectStyle").GetBoolean()?ConsoleTable.GetStyleDefinition(style).Clone():ConsoleTable.GetStyleDefinition(style),new Dictionary<int,ConsoleTableStyle> {[0]=ConsoleTable.GetStyleDefinition("compact")});
            Assert.Equal(row.GetProperty("output").GetString(),buffer.ToString()); buffer.GetStringBuilder().Clear();
        }
        if(row.GetProperty("objectStyle").GetBoolean()) command.Table(new[]{"Name","Value"},rows,ConsoleTable.GetStyleDefinition(style).Clone(),columns);
        else command.Table(new[]{"Name","Value"},rows,style,columns);
        Assert.Equal(row.GetProperty("output").GetString(),buffer.ToString());
        if(rows is ArrayableRows converted) Assert.Equal(1,converted.Conversions);
    }
}
[CollectionDefinition("Console tables",DisableParallelization=true)]
public sealed class ConsoleTableCollection { }
