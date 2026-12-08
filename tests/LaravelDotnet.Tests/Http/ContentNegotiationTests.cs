using System.Text.Json;
using LaravelDotnet.Http;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Http;

public class ContentNegotiationTests
{
    public static IEnumerable<object?[]> PrefersCases()
    {
        using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "content-negotiation.json")));
        foreach (var row in data.RootElement.EnumerateArray())
        {
            var options = row[1].ValueKind == JsonValueKind.String ? [row[1].GetString()!] :
                row[1].EnumerateArray().Select(item => item.GetString()!).ToArray();
            yield return [row[0].GetString(), options, row[2].GetString()];
        }
    }

    [Theory]
    [MemberData(nameof(PrefersCases))]
    public void UsesLaravelContentPreferenceProvider(string accept, string[] options, string? expected)
    {
        var request = new DefaultHttpContext().Request;
        request.Headers.Accept = accept;
        Assert.Equal(expected, request.Prefers(options));
    }

    [Fact]
    public void ReadsCurrentHeadersAndSeparatesRequestBodyFromResponsePreference()
    {
        var request = new DefaultHttpContext().Request;
        request.ContentType = "Application/Vnd.Example+Json";
        request.Headers.Accept = "text/html, text/markdown";
        Assert.True(request.IsJson());
        Assert.True(request.AcceptsMarkdown());
        Assert.False(request.WantsMarkdown());
        Assert.False(request.ExpectsJson());
        request.Headers.Accept = "APPLICATION/JSON";
        Assert.True(request.ExpectsJson());
        Assert.True(request.AcceptsJson());
        request.Headers.Accept = "application/atom+xml";
        Assert.Equal("atom", request.Format());
        request.Headers.Accept = "(/(";
        Assert.False(request.AcceptsHtml());
        Assert.Equal("other", request.Format("other"));
    }

    [Fact]
    public void AjaxWildcardExpectsJsonUnlessPjaxIsEnabled()
    {
        var request = new DefaultHttpContext().Request;
        request.Headers.Accept = "*/*";
        Assert.False(request.ExpectsJson());
        request.Headers["X-Requested-With"] = "XMLHttpRequest";
        Assert.True(request.ExpectsJson());
        request.Headers.Remove("Accept");
        Assert.True(request.ExpectsJson());
        request.Headers["X-PJAX"] = "true";
        Assert.False(request.ExpectsJson());
        request.Headers.Accept = "application/problem+json";
        Assert.True(request.ExpectsJson());
    }
}
