using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.ConsoleSupport;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleHelpAuditTests
{
    private static IEnumerable<object[]> Rows(string name)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-application.json")));
        foreach (var row in fixture.RootElement.GetProperty(name).EnumerateArray()) yield return [row.GetRawText()];
    }
    public static IEnumerable<object[]> HelpCases() => Rows("helpAudit");
    public static IEnumerable<object[]> FindCases() => Rows("findAudit");

    [Theory, MemberData(nameof(HelpCases))]
    public async Task NamespacePathsPartialInputsAndDiagnosticsMatchNative(string reference)
    {
        using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        using var services = new ServiceCollection().BuildServiceProvider(); await using var application = new ConsoleApplication(services, version: "testing") { Invocation = "php artisan", Shell = "" };
        ConsoleApplicationInvocationTests.RegisterTree(application);
        int? status = null;
        var failure = await Record.ExceptionAsync(async () =>
        {
            if (row.GetProperty("kind").GetString() == "line") status = await application.CallAsync(row.GetProperty("input").GetString()!);
            else
            {
                var source = row.GetProperty("input");
                var values = source.ValueKind == JsonValueKind.Object ? source.EnumerateObject().ToDictionary(value => value.Name, value => Value(value.Value)) : source.EnumerateArray().Select((value, index) => new KeyValuePair<string, object?>(index.ToString(System.Globalization.CultureInfo.InvariantCulture), Value(value))).ToDictionary();
                status = await application.CallValuesAsync("help", values);
            }
        });
        Error(row.GetProperty("error"), failure);
        if (failure is null) Assert.Equal(row.GetProperty("status").GetInt32(), status);
        var actual = application.Output().Replace("\r\n", "\n", StringComparison.Ordinal); var expected = row.GetProperty("output").GetString();
        Assert.True(expected == actual, "Input: " + row.GetProperty("input").GetRawText() + "\nExpected: " + JsonSerializer.Serialize(expected) + "\nActual: " + JsonSerializer.Serialize(actual));
    }

    [Fact]
    public async Task FailedDescriptorRetainsTheNativePendingTargetUntilASuccessfulHelpCall()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-application.json")));
        using var services = new ServiceCollection().BuildServiceProvider(); using var application = new ConsoleApplication(services, version: "testing") { Invocation = "php artisan", Shell = "" };
        ConsoleApplicationInvocationTests.RegisterTree(application);
        foreach (var row in fixture.RootElement.GetProperty("helpFailureSequence").EnumerateArray())
        {
            int? status = null;
            var failure = await Record.ExceptionAsync(async () => { status = await application.CallAsync(row.GetProperty("input").GetString()!); });
            Error(row.GetProperty("error"), failure);
            if (failure is null) Assert.Equal(row.GetProperty("status").GetInt32(), status);
            Assert.Equal(row.GetProperty("output").GetString(), application.Output().Replace("\r\n", "\n", StringComparison.Ordinal));
        }
    }
    private static object? Value(JsonElement value) => value.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.Null => null, _ => value.GetString() };

    [Theory, MemberData(nameof(FindCases))]
    public void ExactNamesAliasesAbbreviationsAndErrorsMatchNativeFind(string reference)
    {
        using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement;
        using var services = new ServiceCollection().BuildServiceProvider(); using var application = new ConsoleApplication(services, version: "testing") { Invocation = "php artisan", Shell = "" };
        ConsoleApplicationInvocationTests.RegisterTree(application); IConsoleCommand? found = null;
        var failure = Record.Exception(() => found = application.Find(row.GetProperty("input").GetString()!));
        Error(row.GetProperty("error"), failure);
        Assert.Equal(row.GetProperty("name").GetString(), found?.Definition.Name);
    }

    [Fact]
    public async Task ExecutedAliasesNormalizeTheCommandArgumentToItsCanonicalName()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-application.json")));
        var row = fixture.RootElement.GetProperty("aliasExecution");
        using var services = new ServiceCollection().BuildServiceProvider(); using var application = new ConsoleApplication(services);
        var command = new ConsoleApplicationInvocationTests.DescriptorCommand(); application.Add(command);
        Assert.Equal(row.GetProperty("status").GetInt32(), await application.CallValuesAsync("sample:alias", new Dictionary<string, object?> { ["name"] = "bound" }));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("arguments").GetRawText()), JsonSerializer.SerializeToNode(command.SeenArguments)));
    }
    private static void Error(JsonElement expected, Exception? actual)
    {
        if (expected.ValueKind == JsonValueKind.Null) { Assert.Null(actual); return; }
        if (expected.GetProperty("type").GetString() == "NamespaceNotFoundException") Assert.IsType<NamespaceNotFoundException>(actual);
        else if (expected.GetProperty("type").GetString() == "CommandNotFoundException") Assert.IsType<CommandNotFoundException>(actual);
        else Assert.IsType<ArgumentException>(actual);
        Assert.Equal(expected.GetProperty("message").GetString(), actual!.Message);
        if (actual is CommandNotFoundException missing) Assert.Equal(expected.GetProperty("alternatives").EnumerateArray().Select(value => value.GetString()), missing.Alternatives);
    }
}
