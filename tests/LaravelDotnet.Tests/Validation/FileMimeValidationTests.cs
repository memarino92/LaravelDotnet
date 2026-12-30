using System.Text;
using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class FileMimeValidationTests
{
    [Fact]
    public void InspectionStopsAtTheNativeByteLimit()
    {
        using var stream = new LongContentStream();
        Assert.Equal("application/pdf", LibmagicFileMimeTypeGuesser.Instance.GuessMimeType(stream));
        Assert.Equal(7 * 1024 * 1024, stream.BytesRead);
    }

    [Fact]
    public async Task ConcurrentDetectionsHaveIndependentNativeCookies()
    {
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            using var stream = new MemoryStream("Hello World!"u8.ToArray());
            Assert.Equal("text/plain", LibmagicFileMimeTypeGuesser.Instance.GuessMimeType(stream));
        })));
    }

    [Fact]
    public void BundledDetectorMatchesEveryPinnedContentTypeAndLeavesStreamsOpen()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "file-validation.json")));
        var contents = document.RootElement.GetProperty("contents");
        var cases = document.RootElement.GetProperty("cases").EnumerateArray().Where(row => row.TryGetProperty("content", out _) && row.TryGetProperty("mimeType", out _) && !row.TryGetProperty("reportedMimeType", out _)).DistinctBy(row => row.GetProperty("content").GetString());
        foreach (var row in cases)
        {
            var bytes = Convert.FromBase64String(contents.GetProperty(row.GetProperty("content").GetString()!).GetString()!);
            using var stream = new ShortReadStream(bytes);
            Assert.Equal(row.GetProperty("mimeType").GetString(), LibmagicFileMimeTypeGuesser.Instance.GuessMimeType(stream));
            Assert.True(stream.CanRead);
        }
    }

    [Fact]
    public void EveryPinnedPreferredExtensionIsUsedInsteadOfTheClientNameOrContentType()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "mime-extensions.json")));
        foreach (var entry in document.RootElement.EnumerateObject())
        {
            var detector = new Detector(_ => entry.Name);
            var policy = new FileValidationRule().Types(entry.Value.GetString()!);
            var validator = new FileValidator(new Dictionary<string, FileValidationRule> { ["x"] = policy }, options => options.MimeTypeGuesser = detector);
            Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["x"] = Upload("unrelated.filename") }).Count);
            Assert.Equal(1, detector.Calls);
        }
    }

    [Fact]
    public void MixedConstraintsUseOneDetectionAndSnapshotTheirOptions()
    {
        var original = new Detector(_ => "image/png");
        var replacement = new Detector(_ => throw new InvalidOperationException("Options must snapshot."));
        FileValidationOptions? captured = null;
        var policy = new FileValidationRule().Types("png", "image/*").Extensions("PNG");
        var validator = new FileValidator(new Dictionary<string, FileValidationRule> { ["x"] = policy }, options =>
        {
            captured = options;
            options.MimeTypeGuesser = original;
        });
        captured!.MimeTypeGuesser = replacement;
        policy.Types("txt");
        var input = new Dictionary<string, object?> { ["x"] = Upload("image.png") };
        Assert.Equal(0, validator.Validate(input).Count);
        Assert.Equal(1, original.Calls);
        Assert.Equal(0, validator.Validate(input).Count);
        Assert.Equal(2, original.Calls);
        Assert.Equal(0, replacement.Calls);
        Assert.Equal("file", new FileValidationRule().Types("png").Types([]).ToString());
        Assert.Throws<ArgumentNullException>(() => new FileValidationRule().Types(null!));
        Assert.Throws<ArgumentException>(() => new FileValidationRule().Types([null!]));
        Assert.Throws<ArgumentNullException>(() => new FileValidator(new Dictionary<string, string>(), options => options.MimeTypeGuesser = null!));
    }

    [Fact]
    public void InvalidBlockedAndBailedFilesDoNotInvokeTheDetector()
    {
        var detector = new Detector(_ => throw new InvalidOperationException("No content should be inspected."));
        foreach (var declaration in new[] { "file|mimes:png", "file|mimetypes:image/*", "bail|file|extensions:jpg|mimes:png" })
        {
            var validator = new FileValidator(new Dictionary<string, string> { ["x"] = declaration }, options => options.MimeTypeGuesser = detector);
            Assert.True(validator.Validate(new Dictionary<string, object?> { ["x"] = Upload("upload.php ") }).Count > 0);
            Assert.True(validator.Validate(new Dictionary<string, object?> { ["x"] = "filename.png" }).Count > 0);
            Assert.Equal(0, validator.Validate(new Dictionary<string, object?>()).Count);
        }
        Assert.Equal(0, detector.Calls);
    }

    [Fact]
    public void UnknownContentTypesAndJpegAliasesFollowLaravelComparisons()
    {
        foreach (var (type, declaration, valid) in new (string?, string, bool)[]
        {
            ("image/jpeg", "mimes:jpeg", true), ("image/jpeg", "mimes:jpg", true), ("image/jpeg", "mimes:JPEG", false),
            ("image/png", "mimetypes:image/*", true), ("IMAGE/PNG", "mimetypes:image/*", false), ("IMAGE/PNG", "mimes:png", true),
            ("application/x-unknown-port-test", "mimes:", true), (null, "mimes:", true), (null, "mimetypes:", true), (null, "mimetypes:/*", true),
            (null, "mimes:png", false), ("image/png", "mimetypes:*/*", false)
        })
        {
            var validator = new FileValidator(new Dictionary<string, string> { ["x"] = declaration }, options => options.MimeTypeGuesser = new Detector(_ => type));
            Assert.Equal(valid, validator.Validate(new Dictionary<string, object?> { ["x"] = Upload("unrelated.txt") }).Count == 0);
        }
    }

    [Fact]
    public void StreamPositionIsRestoredAndTheReadLeaseIsDisposedEvenWhenDetectionThrows()
    {
        using var backing = new MemoryStream(Encoding.UTF8.GetBytes("Hello World!"));
        backing.Position = 3;
        LeaseStream? lease = null;
        var file = new StreamFile(() => lease = new LeaseStream(backing), "document.txt");
        var detector = new Detector(stream =>
        {
            Assert.Equal(0, stream.Position);
            Assert.Equal('H', stream.ReadByte());
            throw new IOException("Detector failed.");
        });
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = "mimes:txt" }, options => options.MimeTypeGuesser = detector);
        Assert.Throws<IOException>(() => validator.Validate(new Dictionary<string, object?> { ["x"] = file }));
        Assert.Equal(3, backing.Position);
        Assert.True(backing.CanRead);
        Assert.True(lease!.Disposed);
    }

    [Fact]
    public void MultipartStyleFileRemainsReadableAfterContentValidation()
    {
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("Hello World!"));
        var file = new FormFile(content, 0, content.Length, "x", "misleading.png") { Headers = new HeaderDictionary(), ContentType = "image/png" };
        Assert.True(new FileValidationRule().Types("txt", "text/plain").Passes(file));
        using var reader = new StreamReader(file.OpenReadStream());
        Assert.Equal("Hello World!", reader.ReadToEnd());
    }

    [Fact]
    public void NestedMimeFailuresExpandLabelsAndValuesThroughTheSharedMessageEngine()
    {
        var validator = new FileValidator(new Dictionary<string, string> { ["documents.*"] = "mimes:png,jpg|mimetypes:image/*" }, options =>
        {
            options.Attributes["documents.*"] = "Document :position";
            options.Messages["mimes"] = ":attribute needs :values.";
            options.MimeTypeGuesser = new Detector(_ => "text/plain");
        });
        var errors = validator.Validate(new Dictionary<string, object?> { ["documents"] = new object[] { Upload("x.txt") } });
        Assert.Equal(new[] { "Document 1 needs png, jpg.", "The Document 1 field must be a file of type: image/*." }, errors.All());
    }

    private sealed class Detector(Func<Stream, string?> callback) : IFileMimeTypeGuesser
    {
        public int Calls { get; private set; }
        public string? GuessMimeType(Stream stream) { Calls++; return callback(stream); }
    }
    private static IFormFile Upload(string name) => new StreamFile(() => new MemoryStream("content"u8.ToArray()), name);
    private sealed class StreamFile(Func<Stream> open, string name) : IFormFile
    {
        public string ContentType => "application/octet-stream";
        public string ContentDisposition => "";
        public IHeaderDictionary Headers { get; } = new HeaderDictionary();
        public long Length => 7;
        public string Name => "x";
        public string FileName => name;
        public Stream OpenReadStream() => open();
        public void CopyTo(Stream target) => throw new NotSupportedException();
        public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
    private sealed class ShortReadStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 3));
    }
    private sealed class LongContentStream : Stream
    {
        public int BytesRead { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (BytesRead >= 7 * 1024 * 1024) throw new InvalidOperationException("Reading past the native inspection limit.");
            buffer.AsSpan(offset, count).Fill((byte)'a');
            if (BytesRead == 0) "%PDF-1.4\n"u8.CopyTo(buffer.AsSpan(offset, count));
            BytesRead += count;
            return count;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
    private sealed class LeaseStream(Stream backing) : Stream
    {
        public bool Disposed { get; private set; }
        public override bool CanRead => backing.CanRead;
        public override bool CanSeek => backing.CanSeek;
        public override bool CanWrite => false;
        public override long Length => backing.Length;
        public override long Position { get => backing.Position; set => backing.Position = value; }
        public override int Read(byte[] buffer, int offset, int count) => backing.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => backing.Seek(offset, origin);
        public override void Flush() => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { Disposed = true; base.Dispose(disposing); }
    }
}
