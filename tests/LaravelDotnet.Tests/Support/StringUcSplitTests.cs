using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringUcSplitTests
{
    [Theory]
    [InlineData("Laravel_p_h_p_framework", "Laravel_p_h_p_framework")]
    [InlineData("Laravel_P_h_p_framework", "Laravel_", "P_h_p_framework")]
    [InlineData("laravelPHPFramework", "laravel", "P", "H", "P", "Framework")]
    [InlineData("Laravel-phP-framework", "Laravel-ph", "P-framework")]
    [InlineData("ŻółtaŁódka", "Żółta", "Łódka")]
    [InlineData("sindÖdeUndSo", "sind", "Öde", "Und", "So")]
    [InlineData("ÖffentlicheÜberraschungen", "Öffentliche", "Überraschungen")]
    [InlineData("a𐐀b", "a", "𐐀b")]
    [InlineData("")]
    public void SplitsBeforeEachUppercaseCodePoint(string value, params string[] parts)
    {
        Assert.Equal(parts, Str.UcSplit(value));
    }
}
