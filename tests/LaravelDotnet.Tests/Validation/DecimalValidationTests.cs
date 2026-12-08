using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public class DecimalValidationTests
{
    [Theory]
    [InlineData("\"asdad\"", "Decimal:2,3", false)]
    [InlineData("\"1.2345\"", "Decimal:2,3", false)]
    [InlineData("\"1.234\"", "Decimal:2,3", true)]
    [InlineData("\"-1.234\"", "Decimal:2,3", true)]
    [InlineData("\"1.23\"", "Decimal:2,3", true)]
    [InlineData("\"+1.23\"", "Decimal:2,3", true)]
    [InlineData("\"1.2\"", "Decimal:2,3", false)]
    [InlineData("\"1.23\"", "Decimal:2", true)]
    [InlineData("\"-1.23\"", "Decimal:2", true)]
    [InlineData("\"1.233\"", "Decimal:2", false)]
    [InlineData("\"1.2\"", "Decimal:2", false)]
    [InlineData("\"1\"", "Decimal:0,1", true)]
    [InlineData("\"1.2\"", "Decimal:0,1", true)]
    [InlineData("\"-1.2\"", "Decimal:0,1", true)]
    [InlineData("\"1.23\"", "Decimal:0,1", false)]
    [InlineData("\"1.8888888888\"", "Decimal:10", true)]
    [InlineData("\"1.88888888888888888888\"", "Decimal:20", true)]
    [InlineData("\"1.88888888888888888888\"", "Decimal:20|Min:1.88888888888888888889", false)]
    [InlineData("\"1.88888888888888888888\"", "Decimal:20|Min:1.88888888888888888888", true)]
    [InlineData("\"1.88888888888888888888\"", "Decimal:20|Max:1.88888888888888888888", true)]
    [InlineData("\"1.88888888888888888888\"", "Decimal:20|Max:1.88888888888888888887", false)]
    [InlineData("\"1.88888888888888888888\"", "Decimal:20|Size:1.88888888888888888889", false)]
    [InlineData("\"1.88888888888888888888\"", "Decimal:20|Size:1.88888888888888888888", true)]
    [InlineData("\"1.88888888888888888889\"", "Decimal:20|Between:1.88888888888888888886,1.88888888888888888888", false)]
    [InlineData("\"1.88888888888888888887\"", "Decimal:20|Between:1.88888888888888888886,1.88888888888888888888", true)]
    [InlineData("\"1.88888888888888888889\"", "Decimal:20|Max:1.88888888888888888888", false)]
    [InlineData("\"+\"", "Decimal:0,2", false)]
    [InlineData("\"-\"", "Decimal:0,2", false)]
    [InlineData("\"10@12\"", "Decimal:0,2", false)]
    [InlineData("\"+123\"", "Decimal:0,2", true)]
    [InlineData("\"-123\"", "Decimal:0,2", true)]
    [InlineData("\"+123.\"", "Decimal:0,2", true)]
    [InlineData("\"-123.\"", "Decimal:0,2", true)]
    [InlineData("\"123.\"", "Decimal:0,2", true)]
    [InlineData("\"123.34\"", "Decimal:0,2", true)]
    [InlineData("123", "Decimal:0", true)]
    [InlineData("1.23", "Decimal:0,3", true)]
    [InlineData("\"1e5\"", "Decimal:0", false)]
    [InlineData("\"1.5e3\"", "Decimal:0,3", false)]
    [InlineData("\"5.55e-1\"", "decimal:0,3", false)]
    [InlineData("\"0.555\"", "decimal:0,2", false)]
    [InlineData("\"0.555\"", "decimal:0,3", true)]
    [InlineData("\".050\"", "decimal:3", true)]
    public void ValidatesDecimalPlaces(string raw, string rule, bool passes)
    {
        using var document = JsonDocument.Parse("{\"foo\":" + raw + "}");
        var validator = new JsonValidator(new Dictionary<string, string> { ["foo"] = rule });
        Assert.Equal(passes, validator.Validate(document.RootElement).Count == 0);
    }
}
