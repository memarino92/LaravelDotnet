using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class UriHooksTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "uri-hooks.json")));
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("kind").GetString()!, row.GetRawText()];
    }
    private static string Text(JsonElement row, string name) => Encoding.UTF8.GetString(Convert.FromBase64String(row.GetProperty(name).GetString()!));
    [Theory, MemberData(nameof(Cases))]
    public async Task HooksMatchPinnedLaravel(string kind, string json)
    {
        using var fixture = JsonDocument.Parse(json); var row = fixture.RootElement;
        if (kind == "macro")
        {
            var steps = row.GetProperty("events").EnumerateArray().ToArray();
            var original = new UriValue(Text(steps[0], "input"));
            var change = steps.Single(step => step.TryGetProperty("method", out var method) && method.GetString() == "withPath");
            var path = (string)UriValueTests.Decode(change.GetProperty("arguments")[0])!;
            UriValue.FlushMacros();
            try
            {
                UriValue.Macro("myMacro", (MacroCallback)((context, _) => context.Target<UriValue>().WithPath(path)));
                var result = Assert.IsType<UriValue>(original.InvokeMacro("myMacro"));
                UriValueTests.Compare(change.GetProperty("result"), result, "original URI macro");
                UriValueTests.Compare(row.GetProperty("assertions")[0].GetProperty("expected"), result.Value(), "original assertion");
            }
            finally { UriValue.FlushMacros(); }
            return;
        }
        var uri = new UriValue(Convert.FromBase64String(row.GetProperty("input").GetString()!).AsSpan());
        if (kind == "macro-path")
        {
            UriValue.FlushMacros();
            try
            {
                UriValue.Macro("pathMacro", (MacroCallback)((context, arguments) => context.Target<UriValue>().WithPath((string)arguments[0]!)));
                var result = Assert.IsType<UriValue>(uri.InvokeMacro("pathMacro", Text(row, "path")));
                Assert.Equal(Text(row, "value"), result.Value()); Assert.Equal(Text(row, "original"), uri.Value());
            }
            finally { UriValue.FlushMacros(); }
            return;
        }
        if (kind == "dump")
        {
            var calls = row.GetProperty("calls").EnumerateArray().ToArray(); var index = 0;
            var previous = VarDumper.SetHandler((value, label) =>
            {
                var call = calls[index++]; Assert.Equal(call.GetProperty("label").GetString(), label);
                UriValueTests.Compare(call.GetProperty("value"), value, "URI dump"); return "ignored";
            });
            try
            {
                Assert.True(row.GetProperty("same").GetBoolean());
                Assert.Same(uri, uri.Dump(row.GetProperty("arguments").EnumerateArray().Select(UriValueTests.Decode).ToArray()));
                Assert.Equal(calls.Length, index);
            }
            finally { VarDumper.SetHandler(previous); }
            return;
        }
        Assert.Equal("response", kind);
        if (row.TryGetProperty("error", out var error))
        {
            Assert.Equal("InvalidArgumentException", error.GetString()); Assert.Throws<ArgumentException>(() => uri.ToResponse()); return;
        }
        var response = uri.ToResponse(); Assert.Equal(Text(row, "location"), response.TargetUrl);
        Assert.Equal(row.GetProperty("status").GetInt32(), response.StatusCode); Assert.Equal(Text(row, "content"), response.Content);
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services }; using var body = new MemoryStream(); context.Response.Body = body;
        await ((IResult)uri).ExecuteAsync(context);
        Assert.Equal(response.StatusCode, context.Response.StatusCode); Assert.Equal(response.TargetUrl, context.Response.Headers.Location.ToString());
        Assert.Equal(row.GetProperty("contentType").GetString(), context.Response.ContentType);
        Assert.Equal(row.GetProperty("cacheControl").GetString(), context.Response.Headers.CacheControl.ToString());
        Assert.Equal(Convert.FromBase64String(row.GetProperty("content").GetString()!), body.ToArray());
    }
    [Fact]
    public void DumpUsesTheEncodedValueAndObservesHandlerChangesAndFailures()
    {
        var uri = new UriValue("https://example.com/?x=%FF"); var labels = new List<string?>();
        var previous = VarDumper.SetHandler((value, label) =>
        {
            Assert.Equal(uri.Value(), value); labels.Add(label);
            VarDumper.SetHandler((_, nextLabel) => { labels.Add(nextLabel); throw new InvalidOperationException("stop"); });
            return null;
        });
        try
        {
            Assert.Throws<InvalidOperationException>(() => uri.Dump("first", "unreached"));
            Assert.Equal(new[] { "1", "2" }, labels); Assert.Equal("https://example.com/?x=%FF", uri.Value());
        }
        finally { VarDumper.SetHandler(previous); }
    }
    [Fact]
    public async Task UriResultsRedirectFromMinimalEndpoints()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0"); builder.Logging.ClearProviders();
        await using var app = builder.Build(); app.MapGet("/redirect", () => new UriValue("/destination?x=1&y=two#fragment"));
        await app.StartAsync();
        try
        {
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(app.Urls.Single()) };
            using var response = await client.GetAsync("/redirect");
            Assert.Equal(System.Net.HttpStatusCode.Found, response.StatusCode); Assert.Equal("/destination?x=1&y=two#fragment", response.Headers.Location!.OriginalString);
            Assert.Contains("x=1&amp;y=two", await response.Content.ReadAsStringAsync());
        }
        finally { await app.StopAsync(); }
    }
    [Fact]
    public void UriMacrosKeepRuntimeReceiversAndFluentExtensionsKeepTheirContracts()
    {
        UriValue original = new DerivedUri("https://example.com/a");
        UriValue.FlushMacros();
        try
        {
            UriValue.Macro("receiver", (MacroCallback)((context, _) => { Assert.Equal(typeof(DerivedUri), context.HostType); return context.Target<UriValue>(); }));
            Assert.Same(original, original.InvokeMacro("receiver")); Assert.True(UriValue.HasMacro("receiver"));
            Assert.Equal("/b", original.When(true, (uri, _) => uri.WithPath("b")).RawPath);
            Assert.Same(original, original.Unless(true, (uri, _) => uri.WithPath("unreached")));
            Assert.Same(original, original.Tap(uri => uri.WithPath("ignored")));
            Assert.Equal("/a", original.RawPath);
        }
        finally { UriValue.FlushMacros(); }
    }
    private sealed class DerivedUri(string value) : UriValue(value);
}
