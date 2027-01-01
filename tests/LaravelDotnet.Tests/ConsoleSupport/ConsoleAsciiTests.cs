using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleAsciiTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-application.json")));
        foreach (var row in fixture.RootElement.GetProperty("asciiObservations").EnumerateArray()) yield return [row.GetProperty("input").GetString()!, row.GetProperty("output").GetString()!];
    }
    [Theory, MemberData(nameof(Cases))]
    public void UnicodeOptionDescriptionsMatchPinnedSymfonyAscii(string input, string expected) => Assert.Equal(expected, ConsoleAscii.Transform(input));
}
