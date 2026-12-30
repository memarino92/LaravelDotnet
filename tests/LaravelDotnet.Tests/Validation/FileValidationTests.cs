using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class FileValidationTests
{
    public static IEnumerable<object[]> LaravelCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "file-validation.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(LaravelCases))]
    public void MatchesPinnedFileValidationCases(int number, string json)
    {
        using var document = JsonDocument.Parse(json);
        var row = document.RootElement;
        var input = new Dictionary<string, object?>();
        if (!row.GetProperty("missing").GetBoolean()) input["my_file"] = row.GetProperty("file").GetBoolean()
            ? ReferenceUpload(row) : Native(row.GetProperty("value"));
        var declaration = row.GetProperty("declaration").GetString()!;
        var validator = new FileValidator(new Dictionary<string, string> { ["my_file"] = declaration }, options =>
        {
            if (row.TryGetProperty("applicationRules", out _))
            {
                options.CustomRules["name_prefix"] = new JsonValidationRule(context =>
                {
                    if (context.NativeValue is not IFormFile file || !file.FileName.StartsWith(context.Parameters[0]!, StringComparison.Ordinal)) context.Fail("Invalid filename.");
                });
                options.CustomRules["always_fail"] = new JsonValidationRule(context => context.Fail("Application rule failed."), implicitRule: true);
                options.Messages["name_prefix"] = "validation.name_prefix";
                options.Messages["always_fail"] = "validation.always_fail";
            }
            if (row.TryGetProperty("reportedMimeType", out var mimeType)) options.MimeTypeGuesser = new ReportedMimeType(mimeType.GetString());
            foreach (var name in new[] { "file", "required", "extensions", "mimes", "mimetypes", "image", "encoding", "min.file", "max.file", "size.file", "between.file", "min.string", "max.string", "size.string", "between.string" }) options.Messages[name] = "validation." + name;
        });
        if (row.TryGetProperty("exception", out var exception))
        {
            Assert.Equal(exception.GetProperty("message").GetString(), Assert.Throws<ArgumentException>(() => validator.Validate(input)).Message);
            return;
        }
        var errors = validator.Validate(input);
        Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"File reference case {number} ({row.GetProperty("source")}): {row.GetProperty("value")} / {declaration}");
        Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), errors.All());
        if (row.TryGetProperty("builderSize", out var size)) Assert.Equal(declaration, new FileValidationRule().Size(size.GetString()!).ToString());
        if (row.TryGetProperty("builderTypes", out var types)) Assert.Equal(declaration, new FileValidationRule().Types(types.EnumerateArray().Select(value => value.GetString()!).ToArray()).Extensions("PNG").Max(10).ToString());
        if (row.TryGetProperty("builderImage", out var image)) Assert.Equal(declaration, new FileValidationRule().Image(image.GetBoolean()).Extensions("PNG").Max(10).ToString());
        if (row.TryGetProperty("builderEncoding", out var encoding)) Assert.Equal(declaration, new FileValidationRule().Encoding(encoding.GetString()).Max(10).ToString());
    }

    [Fact]
    public void FluentPoliciesSnapshotAndNeverReadFileStreams()
    {
        var file = Upload("photo.PNG", 1024);
        var policy = new FileValidationRule().Required().Extensions("PNG").Min(1).Max("2kb");
        Assert.Equal("required|file|extensions:png|between:1,2", policy.ToString());
        var validator = new FileValidator(new Dictionary<string, FileValidationRule> { ["avatar"] = policy });
        policy.Size(5).Extensions("txt");
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["avatar"] = file }).Count);
        Assert.False(policy.Passes(file));
        Assert.True(new FileValidationRule().Size(0).Passes(Upload("empty.txt", 0)));
        Assert.Equal("file|between:1,1", new FileValidationRule().Min("1kb").Max(1).ToString());
        Assert.Throws<ArgumentException>(() => new FileValidationRule().Max("10xyz"));
        Assert.Throws<ArgumentNullException>(() => new FileValidationRule().Extensions(null!));
        Assert.Throws<ArgumentException>(() => new FileValidator(new Dictionary<string, string> { ["x"] = "unknown_rule:png" }));
    }

    [Fact]
    public void WildcardsLiteralKeysMessagesAndStopOnFirstFailureUseTheSharedEngine()
    {
        var validator = new FileValidator(new Dictionary<string, string> { ["photos.*"] = "required|file|extensions:png", [@"profile\.photo"] = "file|max:1" }, options =>
        {
            options.Attributes["photos.*"] = "Photo :position";
            options.Messages["extensions"] = ":attribute needs :values.";
            options.Messages["max.file"] = ":attribute is over :max KB.";
        });
        var input = new Dictionary<string, object?> { ["photos"] = new object[] { Upload("ok.png", 1), Upload("bad.txt", 1) }, ["profile.photo"] = Upload("big.png", 1025) };
        var errors = validator.Validate(input);
        Assert.Equal(new[] { "profile.photo", "photos.1" }, errors.ToDictionary().Keys);
        Assert.Equal("profile.photo is over 1 KB.", errors.First("profile.photo"));
        Assert.Equal("Photo 2 needs png.", errors.First("photos.1"));
        var stop = new FileValidator(new Dictionary<string, string> { ["a"] = "required|file", ["b"] = "required|file" }, options => options.StopOnFirstFailure = true);
        Assert.Equal(new[] { "a" }, stop.Validate(new Dictionary<string, object?>()).ToDictionary().Keys);
        Assert.Throws<ValidationException>(() => stop.ValidateOrThrow(new Dictionary<string, object?>()));
    }

    [Fact]
    public void FileMessageInputsRemainObjectsAndSizeParametersAreReplaced()
    {
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = "file|max:1" }, options => options.Messages["max.file"] = ":input :attribute :max");
        Assert.Equal(":input x 1", validator.Validate(new Dictionary<string, object?> { ["x"] = Upload("big.txt", 1025) }).First());
        var padded = new FileValidator(new Dictionary<string, string> { ["x"] = "file|min: 1 " }, options => options.Messages["min.file"] = "min[:min]");
        Assert.Equal("min[ 1 ]", padded.Validate(new Dictionary<string, object?> { ["x"] = Upload("empty.txt", 0) }).First());
        var ordinary = new FileValidator(new Dictionary<string, string> { ["x"] = "file|max:1" });
        Assert.Equal("The x field must not be greater than 1 kilobytes.", ordinary.Validate(new Dictionary<string, object?> { ["x"] = Upload("big.txt", 1025) }).First());
    }
    [Fact]
    public void InvalidHumanSizeSuffixesMatchThePinnedRuntime()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "file-validation.json")));
        foreach (var size in document.RootElement.GetProperty("invalidSizes").EnumerateArray())
            Assert.Throws<ArgumentException>(() => new FileValidationRule().Max(size.GetString()!));
    }

    [Fact]
    public void ImageBuilderRejectsThePinnedUnitConversionException()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "file-validation.json")));
        var row = Assert.Single(document.RootElement.GetProperty("builderExceptions").EnumerateArray());
        Assert.Equal("testFileSizeConversionWithDifferentUnits", row.GetProperty("source").GetString());
        Assert.Throws<ArgumentException>(() => new FileValidationRule().Image().Size("10xyz"));
    }

    private static IFormFile Upload(string name, long bytes) => new MetadataOnlyFile(name, bytes);
    private sealed class ReportedMimeType(string? type) : IFileMimeTypeGuesser
    {
        public string? GuessMimeType(Stream stream) => type;
    }
    private static readonly Lazy<Dictionary<string, byte[]>> Contents = new(() =>
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "file-validation.json")));
        return document.RootElement.GetProperty("contents").EnumerateObject().ToDictionary(pair => pair.Name, pair => Convert.FromBase64String(pair.Value.GetString()!));
    });
    private static IFormFile ReferenceUpload(JsonElement row)
    {
        var value = row.GetProperty("value");
        var name = value.GetProperty("name").GetString()!;
        if (!row.TryGetProperty("content", out var key)) return Upload(name, value.GetProperty("bytes").GetInt64());
        var content = Contents.Value[key.GetString()!];
        return new ReferenceContentFile(name, value.GetProperty("bytes").GetInt64(), content);
    }
    private sealed class ReferenceContentFile(string name, long bytes, byte[] content) : IFormFile
    {
        public string ContentType => "application/octet-stream";
        public string ContentDisposition => "";
        public IHeaderDictionary Headers { get; } = new HeaderDictionary();
        public long Length => bytes;
        public string Name => "file";
        public string FileName => name;
        public Stream OpenReadStream() => new MemoryStream(content, writable: false);
        public void CopyTo(Stream target) { using var stream = OpenReadStream(); stream.CopyTo(target); }
        public async Task CopyToAsync(Stream target, CancellationToken cancellationToken = default)
        { using var stream = OpenReadStream(); await stream.CopyToAsync(target, cancellationToken); }
    }
    private sealed class MetadataOnlyFile(string name, long bytes) : IFormFile
    {
        public string ContentType => "application/octet-stream";
        public string ContentDisposition => "";
        public IHeaderDictionary Headers { get; } = new HeaderDictionary();
        public long Length => bytes;
        public string Name => "file";
        public string FileName => name;
        public Stream OpenReadStream() => throw new InvalidOperationException("Metadata checks must not open streams.");
        public void CopyTo(Stream target) => throw new InvalidOperationException("Metadata checks must not copy content.");
        public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Metadata checks must not copy content.");
    }
    private static object? Native(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(), JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.True => true, JsonValueKind.False => false,
        JsonValueKind.Array => value.EnumerateArray().Select(Native).ToArray(),
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(pair => pair.Name, pair => Native(pair.Value)), _ => null
    };
}
