using Markdig;

namespace LaravelDotnet.Support;

public static partial class Str
{
    public static string Markdown(string? value, object? options = null, IEnumerable<IMarkdownExtension>? extensions = null) =>
        MarkdownRendering.Render(StrictUtf8.GetBytes(value ?? ""), false, options, extensions);
    public static string InlineMarkdown(string? value, object? options = null, IEnumerable<IMarkdownExtension>? extensions = null) =>
        MarkdownRendering.Render(StrictUtf8.GetBytes(value ?? ""), true, options, extensions);
    public static byte[] MarkdownUtf8(ReadOnlySpan<byte> value, object? options = null, IEnumerable<IMarkdownExtension>? extensions = null) =>
        StrictUtf8.GetBytes(MarkdownRendering.Render(value, false, options, extensions));
    public static byte[] InlineMarkdownUtf8(ReadOnlySpan<byte> value, object? options = null, IEnumerable<IMarkdownExtension>? extensions = null) =>
        StrictUtf8.GetBytes(MarkdownRendering.Render(value, true, options, extensions));
}
