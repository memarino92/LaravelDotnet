using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class AvifDimensionsTests
{
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "avif-dimensions.json")));
    public static IEnumerable<object[]> Samples()
    {
        using var fixture = Fixture();
        foreach (var row in fixture.RootElement.GetProperty("samples").EnumerateArray()) yield return [row.GetProperty("name").GetString()!, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(Samples))]
    public void HeaderPropertiesAndEveryRecordedPrefixMatchPinnedPhp(string name, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        Assert.Equal(name, row.GetProperty("name").GetString());
        var bytes = Convert.FromBase64String(row.GetProperty("content").GetString()!);
        foreach (var result in row.GetProperty("results").EnumerateArray())
        {
            var length = result[0].GetInt32();
            using var stream = new MemoryStream(bytes, 0, length, writable: false);
            ImageDimensions? expected = result[1].ValueKind == JsonValueKind.Null ? null : new(result[1].GetInt64(), result[2].GetInt64());
            var actual = ImageHeaderDimensionsReader.Instance.ReadDimensions(stream);
            Assert.True(expected == actual, $"AVIF sample {name}, prefix {length}: expected {expected}, got {actual}.");
            Assert.True(stream.CanRead);
        }
        using var shortReads = new ShortStream(bytes);
        ImageDimensions? complete = row.GetProperty("width").ValueKind == JsonValueKind.Null ? null : new(row.GetProperty("width").GetInt64(), row.GetProperty("height").GetInt64());
        Assert.Equal(complete, ImageHeaderDimensionsReader.Instance.ReadDimensions(shortReads));
        Assert.True(shortReads.CanRead);
    }
    [Theory]
    [MemberData(nameof(Samples))]
    public void NativeFilePoliciesMatchLaravelsAvifDimensionAndImageChecks(string name, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        Assert.Equal(name, row.GetProperty("name").GetString());
        var bytes = Convert.FromBase64String(row.GetProperty("content").GetString()!);
        using var content = new MemoryStream(bytes);
        var upload = new FormFile(content, 0, content.Length, "x", "image.avif");
        var dimensions = new DimensionsValidationRule().Width(31).Height(17);
        Assert.Equal(row.GetProperty("validDimensions").GetBoolean(), new FileValidationRule().Dimensions(dimensions).Passes(upload));
        Assert.Equal(row.GetProperty("validImage").GetBoolean(), new FileValidationRule().Image().Dimensions(dimensions).Passes(upload));
        Assert.True(content.CanRead);
        using var lease = upload.OpenReadStream(); using var original = new MemoryStream(); lease.CopyTo(original);
        Assert.Equal(bytes, original.ToArray());
    }
    [Fact]
    public void ParserIoFailuresPropagateAndDoNotCloseSuppliedStreams()
    {
        using var fixture = Fixture();
        var bytes = Convert.FromBase64String(fixture.RootElement.GetProperty("samples")[0].GetProperty("content").GetString()!);
        using var stream = new ShortStream(bytes, failAt: 64);
        Assert.Throws<IOException>(() => ImageHeaderDimensionsReader.Instance.ReadDimensions(stream));
        Assert.True(stream.CanRead);
    }
    private sealed class ShortStream(byte[] bytes, int failAt = int.MaxValue) : Stream
    {
        private readonly MemoryStream source = new(bytes);
        public override int Read(Span<byte> buffer)
        {
            if (source.Position >= failAt) throw new IOException("AVIF source read failed.");
            return source.Read(buffer[..Math.Min(buffer.Length, 1)]);
        }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override bool CanRead => source.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) source.Dispose(); base.Dispose(disposing); }
    }
}
