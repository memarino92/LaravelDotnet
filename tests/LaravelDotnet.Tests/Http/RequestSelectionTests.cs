using System.Text;
using LaravelDotnet.Http;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Http;

// Laravel TestsInteractsWithDataContract, shared by HttpRequestTest.
public class RequestSelectionTests
{
    [Fact]
    public async Task PresenceAndFilledChecksDistinguishNullBlankFalseAndEmptyArrays()
    {
        var data = await Input("""{"null":null,"blank":"  ","zero":0,"flag":false,"list":[],"user":{"id":"0"}}""");
        Assert.True(data.Has("null", "blank", "user.id"));
        Assert.True(data.HasAny("absent", "flag"));
        Assert.True(data.Missing("flag", "absent"));
        Assert.False(data.Filled("blank", "zero"));
        Assert.True(data.Filled("zero", "flag", "list", "user.id"));
        Assert.True(data.IsNotFilled("blank", "null", "absent"));
        Assert.False(data.IsNotFilled("blank", "flag"));
        Assert.True(data.AnyFilled("blank", "zero"));
        Assert.False(data.AnyFilled("absent", "null"));
    }

    [Fact]
    public async Task OnlyBuildsNestedResultsAndExceptPreservesOriginalFields()
    {
        var data = await Input("""{"developer":{"name":"Taylor","age":null},"page":2}""");
        var selected = data.Only("developer.name", "developer.age", "developer.missing");
        Assert.True(Arr.Has(selected, "developer.age"));
        Assert.False(Arr.Has(selected, "developer.missing"));
        Assert.Equal("Taylor", Arr.Get(selected, "developer.name"));
        Assert.False(selected.ContainsKey("page"));
        var rest = data.Except("developer.name");
        Assert.Equal(2L, rest["page"]);
        Assert.False(Arr.Has(rest, "developer.name"));
        Assert.Equal("Taylor", data.Input("developer.name"));
    }

    private static Task<RequestInput> Input(string json)
    {
        var request = new DefaultHttpContext().Request;
        request.ContentType = "application/json";
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return request.ReadLaravelInputAsync();
    }
}
