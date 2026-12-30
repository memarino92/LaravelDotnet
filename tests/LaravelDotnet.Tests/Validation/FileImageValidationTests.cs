using System.Text;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class FileImageValidationTests
{
    private const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\"><script>alert('test')</script></svg>";

    [Fact]
    public void SvgRequiresOptInAndExistingValidatorsRetainTheirSnapshot()
    {
        var policy = new FileValidationRule().Image();
        var validator = new FileValidator(new Dictionary<string, FileValidationRule> { ["avatar"] = policy });
        policy.Image(allowSvg: true);
        var input = new Dictionary<string, object?> { ["avatar"] = Upload("misleading.png", Svg) };
        Assert.Equal("The avatar field must be an image.", validator.Validate(input).First());
        Assert.True(policy.Passes(input["avatar"]));
        policy.Image();
        Assert.False(policy.Passes(input["avatar"]));
        Assert.Equal("file|image", policy.ToString());
        Assert.Equal("file|mimetypes:image/*|mimes:png|max:1000|image:allow_svg", new FileValidationRule().Types("png", "image/*").Max("1mb").Image(true).ToString());
    }

    [Fact]
    public void ImageAndMimeChecksShareDetectionWhilePhpNamesRemainBlocked()
    {
        var detector = new CountingDetector();
        var validator = new FileValidator(new Dictionary<string, FileValidationRule>
        {
            ["avatar"] = new FileValidationRule().Types("png", "image/*").Image()
        }, options => options.MimeTypeGuesser = detector);
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["avatar"] = Upload("unrelated.txt", "bytes") }).Count);
        Assert.Equal(1, detector.Calls);
        var blocked = new FileValidator(new Dictionary<string, string> { ["avatar"] = "image:php,allow_svg" }, options => options.MimeTypeGuesser = detector);
        Assert.Equal("The avatar field must be an image.", blocked.Validate(new Dictionary<string, object?> { ["avatar"] = Upload("upload.PHP", "bytes") }).First());
        Assert.Equal(1, detector.Calls);
    }

    [Fact]
    public void ImageFailuresUseWildcardLabelsAndApplicationTemplates()
    {
        var validator = new FileValidator(new Dictionary<string, string> { ["photos.*"] = "file|image" }, options =>
        {
            options.Attributes["photos.*"] = "Photo :position";
            options.Messages["image"] = ":attribute needs an image.";
        });
        var errors = validator.Validate(new Dictionary<string, object?> { ["photos"] = new object[] { Upload("fake.jpg", "plain text"), Upload("fake.png", Svg) } });
        Assert.Equal(new[] { "Photo 1 needs an image.", "Photo 2 needs an image." }, errors.All());
        Assert.Equal(new[] { "photos.0", "photos.1" }, errors.ToDictionary().Keys);
    }

    private sealed class CountingDetector : IFileMimeTypeGuesser
    {
        public int Calls { get; private set; }
        public string? GuessMimeType(Stream stream) { Calls++; return "image/png"; }
    }
    private static IFormFile Upload(string name, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "avatar", name) { Headers = new HeaderDictionary(), ContentType = "image/png" };
    }
}
