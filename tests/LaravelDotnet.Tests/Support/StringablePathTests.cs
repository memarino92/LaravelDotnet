using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringablePathTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stringable-paths.json")));
        foreach (var row in fixture.RootElement.EnumerateArray())
            yield return [row.GetProperty("style").GetString()!, row.GetProperty("operation").GetString()!, row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PathResultsMatchThePinnedRuntimeAndUnixSource(string styleName, string operation, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var style = Enum.Parse<StringPathStyle>(styleName);
        var bytes = Convert.FromBase64String(row.GetProperty("raw").GetString()!);
        var original = new Stringable(bytes.AsSpan());
        if (operation == "parseCallback")
        {
            var fallback = row.GetProperty("default");
            var parsed = fallback.ValueKind == JsonValueKind.Null ? original.ParseCallbackUtf8() : original.ParseCallbackUtf8(Convert.FromBase64String(fallback.GetString()!));
            Assert.Equal(Convert.FromBase64String(row.GetProperty("result")[0].GetString()!), parsed.Target);
            var method = row.GetProperty("result")[1];
            if (method.ValueKind == JsonValueKind.Null) Assert.Null(parsed.Method);
            else Assert.Equal(Convert.FromBase64String(method.GetString()!), parsed.Method);
            Assert.Equal(bytes, original.ToBytes());
            return;
        }
        Stringable Apply() => operation switch
        {
            "basename" => original.Basename(Convert.FromBase64String(row.GetProperty("suffix").GetString()!).AsSpan(), style),
            "classBasename" => original.ClassBasename(style),
            _ => original.Dirname(long.Parse(row.GetProperty("levels").GetString()!, System.Globalization.CultureInfo.InvariantCulture), style)
        };
        if (row.GetProperty("error").ValueKind != JsonValueKind.Null) { Assert.Throws<ArgumentOutOfRangeException>(() => Apply()); return; }
        var result = Apply();
        Assert.NotSame(original, result);
        Assert.Equal(Convert.FromBase64String(row.GetProperty("result").GetString()!), result.ToBytes());
        Assert.Equal(bytes, original.ToBytes());
    }

    [Fact]
    public void WindowsDriveClassificationAndFallbackUsePinnedMetadata()
    {
        using var stream = typeof(Stringable).Assembly.GetManifestResourceStream("LaravelDotnet.Support.WindowsPathLetters")!;
        using var metadata = JsonDocument.Parse(stream);
        var ranges = metadata.RootElement.GetProperty("letterRanges").EnumerateArray().Select(row => (First: row[0].GetInt32(), Last: row[1].GetInt32())).ToArray();
        var range = 0;
        for (var point = 0; point <= 0xffff; point++)
        {
            if (point is >= 0xd800 and <= 0xdfff or 47 or 92) continue;
            while (range < ranges.Length && ranges[range].Last < point) range++;
            var letter = range < ranges.Length && point >= ranges[range].First;
            var input = Encoding.UTF8.GetBytes(char.ConvertFromUtf32(point) + ":file");
            var expected = letter ? input[..2].Concat(new[] { (byte)'.' }).ToArray() : "."u8.ToArray();
            Assert.Equal(expected, new Stringable(input.AsSpan()).Dirname(style: StringPathStyle.Windows).ToBytes());
        }
        var parents = metadata.RootElement.GetProperty("fallbackParents").EnumerateArray().ToArray();
        for (var value = 0; value < 256; value++)
            Assert.Equal(Convert.FromBase64String(parents[value].GetString()!), new Stringable(new byte[] { (byte)value, (byte)'x', (byte)'/', (byte)'t', (byte)'a', (byte)'i', (byte)'l' }.AsSpan()).Dirname(style: StringPathStyle.Windows).ToBytes());
    }

    [Fact]
    public void NativeStyleFactoriesAndRawCallbacksPreserveTheirContracts()
    {
        var source = new DerivedStringable("a/b/file.php"u8);
        Assert.IsType<DerivedStringable>(source.Basename());
        Assert.Equal("file", source.Basename(".php").Value());
        Assert.Equal("file.php", source.Basename("file.php").Value());
        Assert.Equal("a/b", source.Dirname().Value());
        Assert.Equal("/", Str.Of("/a").Dirname(style: StringPathStyle.Unix).Value());
        Assert.Equal("\\", Str.Of("/a").Dirname(style: StringPathStyle.Windows).Value());
        Assert.Equal(OperatingSystem.IsWindows() ? "\\" : "/", Str.Of("/a").Dirname().Value());
        Assert.Equal("Thing", Str.Of("Vendor\\Package\\Thing").ClassBasename().Value());
        Assert.Throws<ArgumentOutOfRangeException>(() => source.Basename(style: (StringPathStyle)123));
        var raw = new Stringable(new byte[] { 0xff, (byte)'@', 0xfe }.AsSpan());
        var parsed = raw.ParseCallbackUtf8();
        Assert.Equal(new byte[] { 0xff }, parsed.Target);
        Assert.Equal(new byte[] { 0xfe }, parsed.Method);
        Assert.Throws<DecoderFallbackException>(() => raw.ParseCallback());
        Assert.Null(Str.Of("Class").ParseCallbackUtf8().Method);
        Assert.Empty(Str.Of("Class").ParseCallbackUtf8([]).Method!);
        Assert.Equal(("Class", "method"), Str.Of("Class@method").ParseCallback());
        Assert.Equal(("Class", "fallback"), Str.Of("Class").ParseCallback("fallback"));
        Assert.Equal("a/b/file.php", source.Value());
    }

    private sealed class DerivedStringable(ReadOnlySpan<byte> bytes) : Stringable(bytes)
    {
        protected override Stringable New(ReadOnlySpan<byte> bytes) => new DerivedStringable(bytes);
    }
}
