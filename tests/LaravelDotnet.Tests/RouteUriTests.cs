using System.Text.Json;
using LaravelDotnet.Routing;
using Xunit;

namespace LaravelDotnet.Tests;

public class RouteUriTests
{
    public static IEnumerable<object[]> LaravelCases()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "route-uri.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var rowNumber = 0;
        foreach (var row in document.RootElement.EnumerateArray())
        {
            // The provider includes a duplicate. Its row number keeps both cases discoverable.
            yield return [++rowNumber, row.GetProperty("input").GetString()!,
                row.GetProperty("template").GetString()!, row.GetProperty("fields").GetRawText()];
        }
    }

    [Theory]
    [MemberData(nameof(LaravelCases))]
    public void ParsesLaravelRouteUri(int rowNumber, string input, string template, string fieldsJson)
    {
        var route = RouteUri.Parse(input);
        var fields = JsonSerializer.Deserialize<Dictionary<string, string>>(fieldsJson)!;
        Assert.True(route.Template == template, $"Upstream row {rowNumber}: expected {template}, got {route.Template}");
        Assert.Equal(fields.Count, route.BindingFields.Count);
        foreach (var (name, field) in fields)
            Assert.Equal(field, route.BindingFields[name]);
    }
}
