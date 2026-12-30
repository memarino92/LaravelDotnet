using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class EncodingByteValidationTests
{
    public static IEnumerable<object[]> ImplementedNames() => EncodingByteValidator.ImplementedNames.Select(name => new object[] { name });
    [Theory]
    [MemberData(nameof(ImplementedNames))]
    public void ImplementedFamiliesMatchPinnedLaravelEncodingChecks(string name)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "encoding-validation.json")));
        var row = fixture.RootElement.GetProperty("encodings").EnumerateArray().Single(value => value.GetProperty("name").GetString() == name);
        var expected = row.GetProperty("valid").GetBytesFromBase64();
        var validator = EncodingByteValidator.Create(name);
        var files = new FileValidator(new Dictionary<string, string> { ["value"] = "file|encoding:" + name }, options => options.Messages["encoding"] = "validation.encoding");
        var index = 0;
        foreach (var value in fixture.RootElement.GetProperty("samples").EnumerateArray())
        {
            var bytes = value.GetBytesFromBase64();
            Assert.True(Bit(expected, index) == validator.Check(bytes), $"{name}, vector {index}, bytes {Convert.ToHexString(bytes)}");
            using var content = new MemoryStream(bytes);
            var file = new FormFile(content, 0, bytes.Length, "value", "file.bin");
            var errors = files.Validate(new Dictionary<string, object?> { ["value"] = file });
            Assert.True(Bit(expected, index) == (errors.Count == 0), $"File {name}, vector {index}");
            if (errors.Count > 0) Assert.Equal("validation.encoding", errors.First());
            index++;
        }
        var modeRow = fixture.RootElement.GetProperty("modeEncodings").EnumerateArray().FirstOrDefault(value => value.GetProperty("name").GetString() == name);
        if (modeRow.ValueKind == JsonValueKind.Undefined) return;
        var modeExpected = modeRow.GetProperty("valid").GetBytesFromBase64();
        index = 0;
        foreach (var value in fixture.RootElement.GetProperty("modeSamples").EnumerateArray())
        {
            var bytes = value.GetBytesFromBase64();
            if (Bit(modeExpected, index) != validator.Check(bytes)) Assert.Fail($"{name}, mode combination {index}, bytes {Convert.ToHexString(bytes)}");
            index++;
        }
    }

    [Theory]
    [MemberData(nameof(ImplementedNames))]
    public void EveryOneAndTwoByteInputMatchesThePinnedOracle(string name)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "encoding-byte-validity.json")));
        var row = fixture.RootElement.GetProperty(name);
        var single = row.GetProperty("single").GetBytesFromBase64();
        var pairs = row.GetProperty("pairs").ValueKind == JsonValueKind.Null ? null : row.GetProperty("pairs").GetBytesFromBase64();
        var validator = EncodingByteValidator.Create(name);
        Span<byte> bytes = stackalloc byte[2];
        for (var first = 0; first < 256; first++)
        {
            bytes[0] = (byte)first;
            Assert.Equal(Bit(single, first), validator.Check(bytes[..1]));
            for (var second = 0; second < 256; second++)
            {
                bytes[1] = (byte)second;
                var expected = pairs is null ? Bit(single, first) && Bit(single, second) : Bit(pairs, first * 256 + second);
                Assert.True(expected == validator.Check(bytes), $"{name}, pair {first:x2}{second:x2}");
            }
        }
    }
    private static bool Bit(byte[] bits, int index) => (bits[index >> 3] & (1 << (index & 7))) != 0;

    [Theory]
    [InlineData("SJIS-Mobile#SOFTBANK")]
    [InlineData("JIS")]
    [InlineData("ISO-2022-JP")]
    [InlineData("ISO-2022-JP-MS")]
    [InlineData("ISO-2022-KR")]
    [InlineData("ISO-2022-JP-2004")]
    [InlineData("ISO-2022-JP-MOBILE#KDDI")]
    [InlineData("CP50220")]
    [InlineData("CP50221")]
    [InlineData("CP50222")]
    public void EveryModeAndOneAndTwoByteUnitMatchesThePinnedOracle(string name)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "encoding-byte-validity.json")));
        var validator = EncodingByteValidator.Create(name);
        foreach (var mode in fixture.RootElement.GetProperty(name).GetProperty("modes").EnumerateArray())
        {
            var prefix = mode.GetProperty("prefix").GetBytesFromBase64();
            var exit = mode.GetProperty("exit").GetBytesFromBase64();
            var singles = mode.GetProperty("single").GetBytesFromBase64();
            var pairs = mode.GetProperty("pairs").GetBytesFromBase64();
            Assert.Equal(mode.GetProperty("end").GetBoolean(), validator.Check(prefix));
            var singleInput = new byte[prefix.Length + 1 + exit.Length];
            var pairInput = new byte[prefix.Length + 2 + exit.Length];
            prefix.CopyTo(singleInput, 0); prefix.CopyTo(pairInput, 0);
            exit.CopyTo(singleInput, prefix.Length + 1); exit.CopyTo(pairInput, prefix.Length + 2);
            for (var first = 0; first < 256; first++)
            {
                singleInput[prefix.Length] = (byte)first;
                if (Bit(singles, first) != validator.Check(singleInput)) Assert.Fail($"{name}, mode {Convert.ToHexString(prefix)}, single {first:x2}");
                pairInput[prefix.Length] = (byte)first;
                for (var second = 0; second < 256; second++)
                {
                    pairInput[prefix.Length + 1] = (byte)second;
                    if (Bit(pairs, first * 256 + second) != validator.Check(pairInput)) Assert.Fail($"{name}, mode {Convert.ToHexString(prefix)}, pair {first:x2}{second:x2}");
                }
            }
        }
    }

    [Fact]
    public void EveryHzShiftedOneAndTwoByteInputMatchesThePinnedOracle()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "encoding-byte-validity.json")));
        var row = fixture.RootElement.GetProperty("HZ");
        var singles = row.GetProperty("shiftedSingle").GetBytesFromBase64();
        var pairs = row.GetProperty("shiftedPairs").GetBytesFromBase64();
        var validator = EncodingByteValidator.Create("HZ");
        Span<byte> single = stackalloc byte[5]; single[0] = (byte)'~'; single[1] = (byte)'{'; single[3] = (byte)'~'; single[4] = (byte)'}';
        Span<byte> pair = stackalloc byte[6]; pair[0] = (byte)'~'; pair[1] = (byte)'{'; pair[4] = (byte)'~'; pair[5] = (byte)'}';
        for (var first = 0; first < 256; first++)
        {
            single[2] = (byte)first;
            Assert.Equal(Bit(singles, first), validator.Check(single));
            pair[2] = (byte)first;
            for (var second = 0; second < 256; second++)
            {
                pair[3] = (byte)second;
                if (Bit(pairs, first * 256 + second) != validator.Check(pair)) Assert.Fail($"HZ, shifted pair {first:x2}{second:x2}");
            }
        }
    }

    [Theory]
    [InlineData("UTF-7")]
    [InlineData("UTF7-IMAP")]
    public void EveryShiftedUtf16CodeUnitMatchesThePinnedOracle(string name)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "encoding-byte-validity.json")));
        var expected = fixture.RootElement.GetProperty(name).GetProperty("shiftedUnits").GetBytesFromBase64();
        var validator = EncodingByteValidator.Create(name);
        Span<byte> unit = stackalloc byte[2];
        for (var point = 0; point < 65536; point++)
        {
            unit[0] = (byte)(point >> 8); unit[1] = (byte)point;
            var base64 = Convert.ToBase64String(unit).TrimEnd('=');
            var text = name == "UTF-7" ? "+" + base64 + "-" : "&" + base64.Replace('/', ',') + "-";
            var bytes = System.Text.Encoding.ASCII.GetBytes(text);
            if (Bit(expected, point) != validator.Check(bytes)) Assert.Fail($"{name}, shifted code unit {point:x4}");
        }
    }

    [Theory]
    [InlineData("EUC-JP")]
    [InlineData("eucJP-win")]
    [InlineData("EUC-JP-2004")]
    [InlineData("CP51932")]
    public void EveryJapaneseThreeByteUnitMatchesThePinnedOracle(string name)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "encoding-byte-validity.json")));
        var triples = fixture.RootElement.GetProperty(name).GetProperty("triples").GetBytesFromBase64();
        var validator = EncodingByteValidator.Create(name);
        Span<byte> bytes = stackalloc byte[3];
        bytes[0] = 0x8f;
        for (var index = 0; index < 65536; index++)
        {
            bytes[1] = (byte)(index >> 8); bytes[2] = (byte)index;
            if (Bit(triples, index) != validator.Check(bytes)) Assert.Fail($"{name}, triple {Convert.ToHexString(bytes)}");
        }
    }

    [Theory]
    [InlineData("GB18030")]
    [InlineData("GB18030-2022")]
    public void EveryChineseFourByteUnitMatchesThePinnedOracle(string name)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "encoding-byte-validity.json")));
        var ranges = fixture.RootElement.GetProperty(name).GetProperty("quadRanges").Deserialize<int[][]>()!;
        var validator = EncodingByteValidator.Create(name);
        Span<byte> bytes = stackalloc byte[4];
        var index = 0;
        for (var first = 0x81; first <= 0xfe; first++)
            for (var second = 0x30; second <= 0x39; second++)
                for (var third = 0x81; third <= 0xfe; third++)
                    for (var fourth = 0x30; fourth <= 0x39; fourth++, index++)
                    {
                        bytes[0] = (byte)first; bytes[1] = (byte)second; bytes[2] = (byte)third; bytes[3] = (byte)fourth;
                        var expected = ranges.Any(range => index >= range[0] && index < range[1]);
                        if (expected != validator.Check(bytes)) Assert.Fail($"{name}, quadruple {Convert.ToHexString(bytes)}");
                    }
    }

    [Fact]
    public void EveryTaiwaneseFourByteUnitMatchesThePinnedOracle()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "encoding-byte-validity.json")));
        var quads = fixture.RootElement.GetProperty("EUC-TW").GetProperty("quads").GetBytesFromBase64();
        var validator = EncodingByteValidator.Create("EUC-TW");
        Span<byte> bytes = stackalloc byte[4];
        bytes[0] = 0x8e;
        var index = 0;
        for (var plane = 0xa1; plane <= 0xb0; plane++)
            for (var first = 0xa1; first <= 0xfe; first++)
                for (var second = 0xa1; second <= 0xfe; second++, index++)
                {
                    bytes[1] = (byte)plane; bytes[2] = (byte)first; bytes[3] = (byte)second;
                    if (Bit(quads, index) != validator.Check(bytes)) Assert.Fail($"EUC-TW, quadruple {Convert.ToHexString(bytes)}");
                }
    }
}
