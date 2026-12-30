using System.Text;
using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class FileEncodingValidationTests
{
    [Fact]
    public void InvalidNamesAndMissingParametersMatchThePinnedExceptions()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "encoding-validation.json")));
        foreach (var row in fixture.RootElement.GetProperty("invalidNames").EnumerateArray())
        {
            var name = row.GetProperty("name").GetString()!;
            var validator = new FileValidator(new Dictionary<string, string> { ["x"] = "encoding:" + name });
            Assert.Equal(row.GetProperty("message").GetString(), Assert.Throws<ArgumentException>(() => validator.Validate(new Dictionary<string, object?> { ["x"] = Upload([]) })).Message);
        }
        var missing = new FileValidator(new Dictionary<string, string> { ["x"] = "encoding" });
        Assert.Equal("Validation rule encoding requires at least 1 parameters.", Assert.Throws<ArgumentException>(() => missing.Validate(new Dictionary<string, object?> { ["x"] = Upload([]) })).Message);
        Assert.Equal(0, missing.Validate(new Dictionary<string, object?>()).Count);
        var optional = new FileValidator(new Dictionary<string, string> { ["x"] = "nullable|encoding:FOOBAR" });
        Assert.Equal(0, optional.Validate(new Dictionary<string, object?> { ["x"] = null }).Count);
    }

    [Fact]
    public void PoliciesSnapshotNamesAndClearFalsyEncodingConstraints()
    {
        var policy = new FileValidationRule().Encoding("ascii").Max(1);
        var validator = new FileValidator(new Dictionary<string, FileValidationRule> { ["x"] = policy });
        policy.Encoding("utf-8");
        var file = Upload(Encoding.UTF8.GetBytes("✌️"));
        Assert.Equal("The x field must be encoded in ascii.", validator.Validate(new Dictionary<string, object?> { ["x"] = file }).First());
        Assert.True(policy.Passes(file));
        Assert.Equal("file|max:1|encoding:utf-8", policy.ToString());
        foreach (var clear in new string?[] { null, "", "0" }) Assert.Equal("file", new FileValidationRule().Encoding("UTF-8").Encoding(clear).ToString());
        Assert.Equal("file|max:1|encoding:ASCII|image", new FileValidationRule().Image().Encoding("ASCII").Max(1).ToString());
    }

    [Fact]
    public void MessagesUseRawEncodingSpellingAndWildcardLabels()
    {
        var validator = new FileValidator(new Dictionary<string, string> { ["files.*"] = "file|encoding:aScIi,ignored" }, options =>
        {
            options.Attributes["files.*"] = "Document :position";
            options.Messages["encoding"] = ":attribute requires :encoding; :Encoding :ENCODING :input";
        });
        var errors = validator.Validate(new Dictionary<string, object?> { ["files"] = new object[] { Upload("ordinary"u8.ToArray()), Upload(Encoding.UTF8.GetBytes("é")) } });
        Assert.Equal(new[] { "files.1" }, errors.ToDictionary().Keys);
        Assert.Equal("Document 2 requires aScIi; :Encoding :ENCODING :input", errors.First());
    }

    [Fact]
    public void ValidationReadsPastTheMimeInspectionLimitAndPreservesTheFile()
    {
        var bytes = new byte[7 * 1024 * 1024 + 1];
        Array.Fill(bytes, (byte)'a'); bytes[^1] = 0xff;
        using var backing = new MemoryStream(bytes);
        var file = new FormFile(backing, 0, bytes.Length, "x", "content.txt");
        Assert.False(new FileValidationRule().Encoding("UTF-8").Passes(file));
        Assert.True(backing.CanRead);
        using var lease = file.OpenReadStream();
        lease.Position = bytes.Length - 1;
        Assert.Equal(0xff, lease.ReadByte());
    }

    [Fact]
    public void NonseekableShortReadsAreConsumedAndTheLeaseIsDisposed()
    {
        using var backing = new MemoryStream(Encoding.UTF8.GetBytes("✌️"));
        Lease? lease = null;
        var file = new TestFile(() => lease = new Lease(backing, seekable: false), backing.Length);
        Assert.True(new FileValidationRule().Encoding("UTF-8").Passes(file));
        Assert.Equal(backing.Length, backing.Position);
        Assert.True(lease!.Disposed);
        Assert.True(backing.CanRead);
    }

    [Fact]
    public void ReadFailuresRestorePositionsAndDisposeLeases()
    {
        using var backing = new MemoryStream("ordinary content"u8.ToArray()); backing.Position = 3;
        Lease? lease = null;
        var file = new TestFile(() => lease = new Lease(backing, fail: true), backing.Length);
        Assert.Throws<IOException>(() => new FileValidationRule().Encoding("UTF-8").Passes(file));
        Assert.Equal(3, backing.Position);
        Assert.True(lease!.Disposed);
        Assert.True(backing.CanRead);
    }

    [Fact]
    public void BailAvoidsReadingOversizedFilesAndJsonValuesRetainPresenceSemantics()
    {
        var file = new TestFile(() => throw new InvalidOperationException("Size failure must bail before reading."), 1025);
        var policy = new FileValidationRule().Bail().Max(1).Encoding("UTF-8");
        Assert.False(policy.Passes(file));
        var optional = new FileValidator(new Dictionary<string, string> { ["x"] = "encoding:FOOBAR" });
        using var blank = JsonDocument.Parse("\" \"");
        Assert.Equal(0, optional.Validate(new Dictionary<string, object?> { ["x"] = blank.RootElement }).Count);
        var nullable = new FileValidator(new Dictionary<string, string> { ["x"] = "nullable|encoding:FOOBAR" });
        using var nil = JsonDocument.Parse("null");
        Assert.Equal(0, nullable.Validate(new Dictionary<string, object?> { ["x"] = nil.RootElement }).Count);
        var required = new FileValidator(new Dictionary<string, string> { ["x"] = "required|file|encoding:FOOBAR" });
        using var empty = JsonDocument.Parse("[]");
        Assert.Equal("The x field is required.", required.Validate(new Dictionary<string, object?> { ["x"] = empty.RootElement }).First());
    }

    private static IFormFile Upload(byte[] bytes) => new FormFile(new MemoryStream(bytes), 0, bytes.Length, "x", "content.txt");
    private sealed class TestFile(Func<Stream> open, long length) : IFormFile
    {
        public string ContentType => "application/octet-stream";
        public string ContentDisposition => "";
        public IHeaderDictionary Headers { get; } = new HeaderDictionary();
        public long Length => length;
        public string Name => "x";
        public string FileName => "content.txt";
        public Stream OpenReadStream() => open();
        public void CopyTo(Stream target) => throw new NotSupportedException();
        public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
    private sealed class Lease(Stream backing, bool seekable = true, bool fail = false) : Stream
    {
        public bool Disposed { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => seekable;
        public override bool CanWrite => false;
        public override long Length => backing.Length;
        public override long Position { get => backing.Position; set => backing.Position = value; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = backing.Read(buffer, offset, Math.Min(count, 1));
            if (fail) throw new IOException("Read failed.");
            return read;
        }
        public override long Seek(long offset, SeekOrigin origin) => backing.Seek(offset, origin);
        public override void Flush() => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { Disposed = true; base.Dispose(disposing); }
    }
}
