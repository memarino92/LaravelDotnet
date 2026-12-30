using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeTimezoneValidationTests
{
    [Fact]
    public void NativeAndJsonTimezonesMatchTheCompletePinnedCatalog()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-timezones.json")));
        Assert.Equal("2026.6", fixture.RootElement.GetProperty("timezoneVersion").GetString());
        var catalog = fixture.RootElement.GetProperty("catalog");
        Assert.Equal(261, catalog.GetArrayLength());
        var identifiers = catalog.EnumerateArray().Single(row => row.GetProperty("rule").GetString() == "timezone:ALL_WITH_BC").GetProperty("identifiers").EnumerateArray().Select(id => id.GetString()!).ToArray();
        Assert.Equal(598, identifiers.Length);
        var inputs = identifiers.Concat(new[] { "utc", " UTC", "Imaginary/City", "Europe" }).Select(id => (Id: id, Native: new Dictionary<string, object?> { ["zone"] = id }, Json: JsonSerializer.SerializeToElement(new { zone = id }))).ToArray();
        foreach (var group in catalog.EnumerateArray())
        {
            var rule = group.GetProperty("rule").GetString()!;
            var expected = group.GetProperty("identifiers").EnumerateArray().Select(id => id.GetString()!).ToHashSet(StringComparer.Ordinal);
            var declaration = new Dictionary<string, string> { ["zone"] = rule };
            var native = new FileValidator(declaration); var json = new JsonValidator(declaration);
            foreach (var input in inputs)
            {
                var valid = expected.Contains(input.Id);
                Assert.True(valid == (native.Validate(input.Native).Count == 0), $"Native {rule}: {input.Id}");
                Assert.True(valid == (json.Validate(input.Json).Count == 0), $"JSON {rule}: {input.Id}");
            }
        }
    }

    [Theory]
    [InlineData("timezone:unknown")]
    [InlineData("timezone:\"\"")]
    [InlineData("timezone:per_country")]
    [InlineData("timezone:per_country,U")]
    [InlineData("timezone:per_country,USA")]
    public void InvalidNativeConfigurationsFailAtConstruction(string rule) => Assert.Throws<ArgumentException>(() => new FileValidator(new Dictionary<string, string> { ["zone"] = rule }));

    [Fact]
    public void NativeTimezoneValuesAreStringsWithoutImplicitObjectConversion()
    {
        var validator = new FileValidator(new Dictionary<string, string> { ["zone"] = "timezone" });
        foreach (var value in new object[] { new UnreadableZone(), TimeZoneInfo.Utc })
            Assert.Equal("The zone field must be a valid timezone.", validator.Validate(new Dictionary<string, object?> { ["zone"] = value }).First("zone"));
    }

    private sealed class UnreadableZone
    {
        public string Unreadable => throw new InvalidOperationException("Projection must not inspect properties.");
        public override string ToString() => throw new InvalidOperationException("Timezone must not cast objects.");
    }
}
