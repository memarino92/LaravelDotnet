using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class DimensionsValidationTests
{
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "dimensions-validation.json")));
    public static IEnumerable<object[]> LaravelCases()
    {
        using var fixture = Fixture();
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }
    public static IEnumerable<object[]> HeaderCases()
    {
        using var fixture = Fixture();
        foreach (var row in fixture.RootElement.GetProperty("headers").EnumerateArray()) yield return [row.GetProperty("name").GetString()!, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(LaravelCases))]
    public void MatchesPinnedRasterDimensionCases(int number, string json)
    {
        using var document = JsonDocument.Parse(json);
        var row = document.RootElement;
        var input = new Dictionary<string, object?> { ["x"] = row.GetProperty("file").GetBoolean() ? Upload(Convert.FromBase64String(row.GetProperty("content").GetString()!)) : row.GetProperty("value").Clone() };
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = row.GetProperty("rule").GetString()! }, options =>
        {
            if (row.TryGetProperty("messageTemplate", out var template)) options.Messages["dimensions"] = template.GetString()!;
        });
        if (row.TryGetProperty("exception", out _)) { Assert.Throws<ArgumentException>(() => validator.Validate(input)); return; }
        var errors = validator.Validate(input);
        Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Dimension case {number}: {row.GetProperty("rule")}");
        if (row.TryGetProperty("message", out var message)) Assert.Equal(message.GetString(), errors.First());
    }
    [Theory]
    [MemberData(nameof(HeaderCases))]
    public void HeadersAndTruncationsMatchPinnedPhpImageSize(string name, string json)
    {
        using var document = JsonDocument.Parse(json);
        var row = document.RootElement;
        Assert.Equal(name, row.GetProperty("name").GetString());
        using var stream = new MemoryStream(Convert.FromBase64String(row.GetProperty("content").GetString()!));
        var actual = ImageHeaderDimensionsReader.Instance.ReadDimensions(stream);
        if (row.GetProperty("width").ValueKind == JsonValueKind.Null) Assert.Null(actual);
        else Assert.Equal(new ImageDimensions(row.GetProperty("width").GetInt64(), row.GetProperty("height").GetInt64()), actual);
        Assert.True(stream.CanRead);
    }
    [Fact]
    public void BuildersMatchAllPinnedFormattingAssertions()
    {
        DimensionsValidationRule[] rules =
        [
            new(new Dictionary<string, object?> { ["min_width"] = 100, ["min_height"] = 100 }),
            new DimensionsValidationRule().Width(200).Height(100),
            new DimensionsValidationRule().MaxWidth(1000).MaxHeight(500).Ratio(3d / 2),
            new(new Dictionary<string, object?> { ["ratio"] = "2/3" }),
            new DimensionsValidationRule().MinWidth(300).MinHeight(400),
            new DimensionsValidationRule().When(true, r => r.Height("100")).Unless(true, r => r.Width("200")),
            new DimensionsValidationRule().MinRatio(1d / 2).MaxRatio(1d / 3),
            new DimensionsValidationRule().RatioBetween(1d / 2, 1d / 3),
            new(), new DimensionsValidationRule().Width(-100).Height(-200),
            new DimensionsValidationRule().Width("300").Height("400"),
            new DimensionsValidationRule().MinWidth(100).Width(200).MaxWidth(300),
            new DimensionsValidationRule().Width(100).Width(500),
            new DimensionsValidationRule().MinRatio(0.5).MaxRatio(2.0).RatioBetween(1, 1.5)
        ];
        using var fixture = Fixture();
        Assert.Equal(fixture.RootElement.GetProperty("builders").EnumerateArray().Select(r => r.GetProperty("declaration").GetString()), rules.Select(r => r.ToString()));
        Assert.Equal("dimensions:width=1,height=2", new DimensionsValidationRule().When(false, _ => throw new Exception(), r => r.Width(1)).Unless(false, r => r.Height(2)).ToString());
        Assert.Throws<ArgumentNullException>(() => new DimensionsValidationRule().When(true, null!));
    }
    [Fact]
    public void FluentFilePoliciesSnapshotDimensionsAndFormatWildcardMessages()
    {
        var dimension = new DimensionsValidationRule().Width(3).Height(2).RatioBetween(0.5, 0.4);
        var policy = new FileValidationRule().Image().Dimensions(dimension);
        dimension.Width(5);
        Assert.Equal("file|image|dimensions:width=3,height=2,min_ratio=0.5,max_ratio=0.4", policy.ToString());
        var validator = new FileValidator(new Dictionary<string, FileValidationRule> { ["images.*"] = policy }, options =>
        {
            options.Attributes["images.*"] = "Image :position";
            options.Messages["dimensions"] = ":attribute :width :height :min_ratio :max_ratio";
        });
        var errors = validator.Validate(new Dictionary<string, object?> { ["images"] = new[] { Upload(Png()) } });
        Assert.Equal("Image 1 3 2 0.5 0.4", errors.First());
        Assert.Throws<ArgumentNullException>(() => new FileValidationRule().Dimensions(null!));
        Assert.Throws<ArgumentException>(() => new FileValidator(new Dictionary<string, string> { ["x"] = "dimensions" }).Validate(new Dictionary<string, object?> { ["x"] = Upload(Png()) }));
        Assert.False(new FileValidationRule().Dimensions(new DimensionsValidationRule().Width(1)).Passes(Upload(Png())));
        Assert.True(new FileValidationRule().Dimensions(new DimensionsValidationRule().Width(3)).Passes(Upload(Png())));
        using var fixture = Fixture();
        var messageValidator = new FileValidator(new Dictionary<string, string> { ["x"] = new DimensionsValidationRule().Width(100).Height(100).RatioBetween(0.5, 0.4).ToString() }, options => options.Messages["dimensions"] = "validation.dimensions");
        Assert.All(fixture.RootElement.GetProperty("builderMessages").EnumerateArray(), r => Assert.Equal(r.GetString(), messageValidator.Validate(new Dictionary<string, object?> { ["x"] = new object() }).First()));
        Assert.Equal("file|dimensions:width=1|dimensions:height=2", new FileValidationRule().Dimensions(new DimensionsValidationRule().Width(1)).Dimensions(new DimensionsValidationRule().Height(2)).ToString());
    }
    [Fact]
    public void CustomReadersRunOnceAndRequestStreamsRemainReadable()
    {
        var reader = new CountingReader();
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = "dimensions:width=3|dimensions:height=2" }, options => options.ImageDimensionsReader = reader);
        using var backing = new MemoryStream(Png());
        var file = new FormFile(backing, 0, backing.Length, "x", "image.png");
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["x"] = file }).Count);
        Assert.Equal(1, reader.Calls);
        using var lease = file.OpenReadStream(); using var output = new MemoryStream(); lease.CopyTo(output);
        Assert.Equal(Png(), output.ToArray());
        reader.Fail = true;
        Assert.Throws<IOException>(() => validator.Validate(new Dictionary<string, object?> { ["x"] = file }));
        Assert.True(backing.CanRead);
        Assert.Throws<ArgumentNullException>(() => new FileValidator(new Dictionary<string, string> { ["x"] = "dimensions:width=3" }, options => options.ImageDimensionsReader = null!));
    }
    [Fact]
    public void AdditionalRasterHeadersValidateWithoutExpandingLaravelsImageAllowlist()
    {
        using var fixture = Fixture();
        foreach (var name in new[] { "psd", "ico", "tiff-little-type-4", "tiff-big-type-3", "jpc", "jp2", "iff", "wbmp", "xbm", "swf", "swc", "swc-fixed-huffman", "swc-dynamic-huffman" })
        {
            var row = fixture.RootElement.GetProperty("headers").EnumerateArray().Single(r => r.GetProperty("name").GetString() == name);
            var file = Upload(Convert.FromBase64String(row.GetProperty("content").GetString()!));
            var dimensions = new DimensionsValidationRule().Width(31).Height(17);
            Assert.True(new FileValidationRule().Dimensions(dimensions).Passes(file));
            Assert.False(new FileValidationRule().Image().Dimensions(dimensions).Passes(file));
        }
    }
    [Fact]
    public void HeadersHandleNonseekableOneByteReadsWithoutClosingStreams()
    {
        using var fixture = Fixture();
        foreach (var row in fixture.RootElement.GetProperty("headers").EnumerateArray().Where(r => !r.GetProperty("name").GetString()!.Contains("prefix", StringComparison.Ordinal) && r.GetProperty("width").ValueKind != JsonValueKind.Null))
        {
            using var stream = new ShortStream(Convert.FromBase64String(row.GetProperty("content").GetString()!));
            Assert.Equal(new ImageDimensions(row.GetProperty("width").GetInt64(), row.GetProperty("height").GetInt64()), ImageHeaderDimensionsReader.Instance.ReadDimensions(stream));
            Assert.True(stream.CanRead);
        }
        Assert.Throws<ArgumentNullException>(() => ImageHeaderDimensionsReader.Instance.ReadDimensions(null!));
    }
    private sealed class CountingReader : IImageDimensionsReader
    {
        public int Calls { get; private set; }
        public bool Fail { get; set; }
        public ImageDimensions? ReadDimensions(Stream stream)
        { Calls++; if (Fail) throw new IOException("Reader failed."); return ImageHeaderDimensionsReader.Instance.ReadDimensions(stream); }
    }
    private sealed class ShortStream(byte[] bytes) : Stream
    {
        private readonly MemoryStream backing = new(bytes);
        public override bool CanRead => backing.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => backing.Read(buffer, offset, Math.Min(count, 1));
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) backing.Dispose(); base.Dispose(disposing); }
    }
    private static byte[] Png()
    {
        using var fixture = Fixture();
        return Convert.FromBase64String(fixture.RootElement.GetProperty("headers")[0].GetProperty("content").GetString()!);
    }
    private static IFormFile Upload(byte[] content) => new FormFile(new MemoryStream(content), 0, content.Length, "x", "image") { Headers = new HeaderDictionary() };
}
