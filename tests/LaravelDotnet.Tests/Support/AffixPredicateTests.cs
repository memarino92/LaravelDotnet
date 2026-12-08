using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class AffixPredicateTests
{
    public static IEnumerable<object?[]> Cases()
    {
        yield return new object?[] { true, "jason", "jas", true };
        yield return new object?[] { true, "jason", "jason", true };
        yield return new object?[] { true, "jason", new object?[] { "jas" }, true };
        yield return new object?[] { true, "jason", new object?[] { "day", "jas" }, true };
        yield return new object?[] { true, "jason", new List<object?> { "day", "jas" }, true };
        yield return new object?[] { true, "jason", "day", false };
        yield return new object?[] { true, "jason", new object?[] { "day" }, false };
        yield return new object?[] { true, "jason", null, false };
        yield return new object?[] { true, "jason", new object?[] { null }, false };
        yield return new object?[] { true, "0123", new object?[] { null }, false };
        yield return new object?[] { true, "0123", 0, true };
        yield return new object?[] { true, "jason", "J", false };
        yield return new object?[] { true, "jason", "", false };
        yield return new object?[] { true, "", "", false };
        yield return new object?[] { true, "7", " 7", false };
        yield return new object?[] { true, "7a", "7", true };
        yield return new object?[] { true, "7a", 7, true };
        yield return new object?[] { true, "7.12a", 7.12, true };
        yield return new object?[] { true, "7.12a", 7.13, false };
        yield return new object?[] { true, 7.123, "7", true };
        yield return new object?[] { true, 7.123, "7.12", true };
        yield return new object?[] { true, 7.123, "7.13", false };
        yield return new object?[] { true, null, "Marc", false };
        yield return new object?[] { true, "Jönköping", "Jö", true };
        yield return new object?[] { true, "Malmö", "Malmö", true };
        yield return new object?[] { true, "Jönköping", "Jonko", false };
        yield return new object?[] { true, "Malmö", "Malmo", false };
        yield return new object?[] { true, "你好", "你", true };
        yield return new object?[] { true, "你好", "好", false };
        yield return new object?[] { true, "你好", "a", false };
        yield return new object?[] { false, "jason", "on", true };
        yield return new object?[] { false, "jason", "jason", true };
        yield return new object?[] { false, "jason", new object?[] { "on" }, true };
        yield return new object?[] { false, "jason", new object?[] { "no", "on" }, true };
        yield return new object?[] { false, "jason", new List<object?> { "no", "on" }, true };
        yield return new object?[] { false, "jason", "no", false };
        yield return new object?[] { false, "jason", new object?[] { "no" }, false };
        yield return new object?[] { false, "jason", "", false };
        yield return new object?[] { false, "", "", false };
        yield return new object?[] { false, "jason", new object?[] { null }, false };
        yield return new object?[] { false, "jason", null, false };
        yield return new object?[] { false, "jason", "N", false };
        yield return new object?[] { false, "7", " 7", false };
        yield return new object?[] { false, "a7", "7", true };
        yield return new object?[] { false, "a7", 7, true };
        yield return new object?[] { false, "a7.12", 7.12, true };
        yield return new object?[] { false, "a7.12", 7.13, false };
        yield return new object?[] { false, 0.27, "7", true };
        yield return new object?[] { false, 0.27, "0.27", true };
        yield return new object?[] { false, 0.27, "8", false };
        yield return new object?[] { false, null, "Marc", false };
        yield return new object?[] { false, "Jönköping", "öping", true };
        yield return new object?[] { false, "Malmö", "mö", true };
        yield return new object?[] { false, "Jönköping", "oping", false };
        yield return new object?[] { false, "Malmö", "mo", false };
        yield return new object?[] { false, "你好", "好", true };
        yield return new object?[] { false, "你好", "你", false };
        yield return new object?[] { false, "你好", "a", false };
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ChecksEitherEnd(bool prefix, object? value, object? needles, bool expected)
    {
        Assert.Equal(expected, prefix ? Str.StartsWith(value, needles) : Str.EndsWith(value, needles));
        Assert.Equal(!expected, prefix ? Str.DoesntStartWith(value, needles) : Str.DoesntEndWith(value, needles));
    }
}
