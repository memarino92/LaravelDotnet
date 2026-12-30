using System.Text.Json;

namespace LaravelDotnet.Validation;

internal static class FileMimeExtensions
{
    private static readonly Lazy<Dictionary<string, string>> Preferred = new(() =>
    {
        using var source = typeof(FileMimeExtensions).Assembly.GetManifestResourceStream("LaravelDotnet.Validation.MimeExtensions")!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(source)!;
    });
    internal static string? Guess(string? mimeType) => mimeType is not null && Preferred.Value.TryGetValue(FilePolicy.AsciiLower(mimeType), out var extension) ? extension : null;
}
