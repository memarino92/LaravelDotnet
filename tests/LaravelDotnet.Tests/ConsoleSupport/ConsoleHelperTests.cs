using System.Text;
using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleHelperTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-helper.json")));
        var index=0; foreach(var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void HelperMatchesPinnedSymfony(int index, string reference)
    {
        _=index; using var document=JsonDocument.Parse(reference); var row=document.RootElement;
        var operation=row.GetProperty("operation").GetString(); var expected=row.GetProperty("result");
        if(operation == "time") { Assert.Equal(expected.GetString(), ConsoleHelper.FormatTime(row.GetProperty("seconds").GetDouble(), row.GetProperty("precision").GetInt32())); return; }
        if(operation == "memory") { Assert.Equal(expected.GetString(), ConsoleHelper.FormatMemory(row.GetProperty("memory").GetInt64())); return; }
        var bytes=Convert.FromBase64String(row.GetProperty("input").GetString()!);
        if(operation == "decoration")
        {
            var formatter=new ConsoleFormatter(true); Assert.Equal(expected.GetString(), ConsoleHelper.RemoveDecoration(formatter, Encoding.UTF8.GetString(bytes))); Assert.True(formatter.Decorated); return;
        }
        var legacy=row.GetProperty("encoding").ValueKind == JsonValueKind.String ? CodePagesEncodingProvider.Instance.GetEncoding(932) : null;
        var utf8=row.GetProperty("utf8").GetBoolean(); var text=utf8 ? Encoding.UTF8.GetString(bytes) : null;
        switch(operation)
        {
            case "length": Assert.Equal(expected.GetInt32(),ConsoleHelper.Length(bytes,legacy)); if(utf8) Assert.Equal(expected.GetInt32(),ConsoleHelper.Length(text)); break;
            case "width": Assert.Equal(expected.GetInt32(),ConsoleHelper.Width(bytes,legacy)); if(utf8) Assert.Equal(expected.GetInt32(),ConsoleHelper.Width(text)); break;
            case "substring":
                var from=row.GetProperty("from").GetInt32(); int? length=row.GetProperty("length").ValueKind == JsonValueKind.Null ? null : row.GetProperty("length").GetInt32();
                var result=Convert.FromBase64String(expected.GetString()!); Assert.Equal(result,ConsoleHelper.Substring(bytes,from,length,legacy));
                if(utf8) Assert.Equal(Encoding.UTF8.GetString(result),ConsoleHelper.Substring(text,from,length)); break;
            case "prefix": Assert.Equal(Encoding.UTF8.GetString(Convert.FromBase64String(expected.GetString()!)), ConsoleHelper.SubstringToWidth(text,row.GetProperty("width").GetInt32())); break;
        }
    }
    [Fact]
    public void DecorationRestoresFormatterStateOnFailureAndNullIsEmpty()
    {
        var formatter=new ConsoleFormatter(true); Assert.Throws<ArgumentException>(()=>ConsoleHelper.RemoveDecoration(formatter,"<info>text</error>")); Assert.True(formatter.Decorated);
        Assert.Equal(0,ConsoleHelper.Length((string?)null)); Assert.Equal(0,ConsoleHelper.Width((string?)null)); Assert.Equal("",ConsoleHelper.Substring((string?)null,0));
    }
}
