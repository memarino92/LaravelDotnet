using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

[CollectionDefinition("File defaults", DisableParallelization = true)]
public sealed class FileDefaultsCollection;

[Collection("File defaults")]
public sealed class FilePolicyDefaultsTests : IDisposable
{
    public FilePolicyDefaultsTests() => FileValidationRule.ResetDefaults();
    public void Dispose() => FileValidationRule.ResetDefaults();

    [Fact]
    public void FactoriesAndFixedInstancesFollowThePinnedDefaultContracts()
    {
        Assert.NotSame(FileValidationRule.Default(), FileValidationRule.Default());
        Assert.Equal("file", FileValidationRule.Defaults().ToString());
        FileValidationRule.Defaults(() => new FileValidationRule().Types("txt").Max(12 * 1024));
        Assert.Equal("file|mimes:txt|max:12288", FileValidationRule.Default().ToString());
        Assert.NotSame(FileValidationRule.Default(), FileValidationRule.Default());
        var fixedPolicy = new FileValidationRule().Image().Between(1024, 2048);
        FileValidationRule.Defaults(fixedPolicy);
        Assert.Same(fixedPolicy, FileValidationRule.Default());
        Assert.Same(fixedPolicy, FileValidationRule.Defaults());
        Assert.Equal("file|between:1024,2048|image", fixedPolicy.ToString());
        Assert.Equal("file", new FileValidationRule().ToString());
    }

    [Fact]
    public void ValidatorSnapshotsSurvivePolicyMutationAndDefaultReplacement()
    {
        var policy = new FileValidationRule().Extensions("txt").Max(1);
        FileValidationRule.Defaults(policy);
        var validator = new FileValidator(new Dictionary<string, FileValidationRule> { ["upload"] = FileValidationRule.Default() });
        policy.Extensions("png").Max(0);
        FileValidationRule.Defaults(() => new FileValidationRule().Extensions("jpg"));
        var file = new FormFile(new MemoryStream([1]), 0, 1, "upload", "file.txt");
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["upload"] = file }).Count);
        Assert.False(FileValidationRule.Default().Passes(file));
        Assert.False(policy.Passes(file));
    }

    [Fact]
    public void NullFactoriesResetAndFactoryExceptionsPreserveTheirMeaning()
    {
        FileValidationRule.Defaults(() => null);
        Assert.NotSame(FileValidationRule.Default(), FileValidationRule.Default());
        var calls = 0;
        FileValidationRule.Defaults(() => { calls++; return new FileValidationRule().Required(); });
        Assert.Equal("required|file", FileValidationRule.Default().ToString());
        Assert.Equal("required|file", FileValidationRule.Default().ToString());
        Assert.Equal(2, calls);
        FileValidationRule.ResetDefaults();
        Assert.Equal("file", FileValidationRule.Default().ToString());
        Assert.Throws<ArgumentNullException>(() => FileValidationRule.Defaults((FileValidationRule)null!));
        Assert.Throws<ArgumentNullException>(() => FileValidationRule.Defaults((Func<FileValidationRule?>)null!));
        FileValidationRule.Defaults(() => throw new InvalidOperationException("Factory failed."));
        Assert.Equal("Factory failed.", Assert.Throws<InvalidOperationException>(() => FileValidationRule.Default()).Message);
    }

    [Fact]
    public void NamedFactoriesProvideThePinnedDocumentMacroBehavior()
    {
        static FileValidationRule Document() => FileValidationRule.Default().Rules("mimes:txt,csv");
        var bytes = "plain text"u8.ToArray();
        var text = new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "document.txt");
        Assert.True(Document().Passes(text));
        Assert.Equal("file|mimes:txt,csv", Document().ToString());
        FileValidationRule.Defaults(() => new FileValidationRule().Max(0));
        Assert.False(Document().Passes(text));
        Assert.Equal("file|max:0|mimes:txt,csv", Document().ToString());
    }
}
