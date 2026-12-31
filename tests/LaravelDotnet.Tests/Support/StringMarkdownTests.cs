using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringMarkdownTests
{
    private static object? Decode(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.String => value.GetString(), JsonValueKind.True => true, JsonValueKind.False => false,
        JsonValueKind.Number => value.GetInt64(), JsonValueKind.Array => value.EnumerateArray().Select(Decode).ToArray(),
        _ => value.EnumerateObject().ToDictionary(entry => entry.Name, entry => Decode(entry.Value), StringComparer.Ordinal)
    };
    public static IEnumerable<object[]> Cases()
    {
        foreach (var name in new[] { "string-markdown", "markdown-commonmark" })
        {
            using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name + ".json")));
            var index = 0;
            foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [name, index++, row.GetRawText()];
        }
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public void RenderingMatchesPinnedLaravel(string suite, int index, string json)
    {
        Assert.NotEmpty(suite); Assert.True(index >= 0);
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var raw = row.GetProperty("raw");
        var input = raw.ValueKind == JsonValueKind.Null ? [] : Convert.FromBase64String(raw.GetString()!);
        var options = Decode(row.GetProperty("options"));
        var inline = row.GetProperty("inline").GetBoolean();
        byte[] Render() => inline ? Str.InlineMarkdownUtf8(input, options) : Str.MarkdownUtf8(input, options);
        if (row.TryGetProperty("error", out var error))
        {
            if (error.GetString() == "encoding") Assert.Throws<DecoderFallbackException>(() => Render());
            else Assert.Throws<ArgumentException>(() => Render());
            return;
        }
        var expected = Encoding.UTF8.GetString(Convert.FromBase64String(row.GetProperty("result").GetString()!));
        var actual = Encoding.UTF8.GetString(Render());
        Assert.True(expected == actual, JsonSerializer.Serialize(new { expected, actual }));
        var inputText = new UTF8Encoding(false, true).GetString(input);
        Assert.Equal(expected, inline ? Str.InlineMarkdown(inputText, options) : Str.Markdown(inputText, options));
        var text = new Stringable(input.AsSpan());
        var fluent = inline ? text.InlineMarkdown(options) : text.Markdown(options);
        Assert.NotSame(text, fluent); Assert.Equal(expected, fluent.Value()); Assert.Equal(input, text.ToBytes());
    }
    [Fact]
    public void ExtensionsCanChangeTheSyntaxTreeAndReplaceStructuralRenderers()
    {
        var extension = new CustomExtension();
        var result = Str.Markdown("# heading\n\nparagraph\n\n| a |\n| - |\n| b |", extensions: [extension]);
        Assert.Equal("<h3>heading</h3>\n<article>paragraph</article>\n<table>\n<thead>\n<tr>\n<custom>a</custom>\n</tr>\n</thead>\n<tbody>\n<tr>\n<custom>b</custom>\n</tr>\n</tbody>\n</table>\n", result);
        Assert.Equal(1, extension.ParserCalls); Assert.Equal(1, extension.RendererCalls); Assert.Equal(1, extension.DocumentCalls);
    }
    [Fact]
    public void ExtensionIteratorsAreDisposedAndFailuresPropagate()
    {
        var disposed = false;
        IEnumerable<IMarkdownExtension> Extensions()
        {
            try { yield return new CustomExtension(); }
            finally { disposed = true; }
        }
        Assert.Equal("<article>hello</article>\n", Str.Markdown("hello", extensions: Extensions()));
        Assert.True(disposed);
        var failure = new InvalidOperationException("extension failure");
        IEnumerable<IMarkdownExtension> Broken()
        {
            yield return new CustomExtension();
            throw failure;
        }
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => Str.Markdown("hello", extensions: Broken())));
    }
    [Fact]
    public void TextBoundariesAreStrictAndFluentRenderingUsesTheSubclassFactory()
    {
        Assert.Equal("", Str.Markdown(null)); Assert.Equal("", Str.InlineMarkdown(null));
        Assert.Throws<EncoderFallbackException>(() => Str.Markdown("\ud800"));
        Assert.Throws<EncoderFallbackException>(() => Str.InlineMarkdown("\udfff"));
        Assert.Throws<DecoderFallbackException>(() => Str.MarkdownUtf8(new byte[] { 0xff }));
        Assert.Throws<DecoderFallbackException>(() => Str.InlineMarkdownUtf8(new byte[] { 0xc0, 0x80 }));
        var text = new DerivedStringable("**hello**"u8);
        Assert.Equal("<p><strong>hello</strong></p>\n", Assert.IsType<DerivedStringable>(text.Markdown()).Value());
        Assert.Equal("<strong>hello</strong>\n", Assert.IsType<DerivedStringable>(text.InlineMarkdown()).Value());
        Assert.Equal("**hello**", text.Value());
    }
    private sealed class DerivedStringable(ReadOnlySpan<byte> value) : Stringable(value)
    {
        protected override Stringable New(ReadOnlySpan<byte> value) => new DerivedStringable(value);
    }
    private sealed class CustomExtension : IMarkdownExtension
    {
        internal int ParserCalls, RendererCalls, DocumentCalls;
        public void Setup(MarkdownPipelineBuilder pipeline)
        {
            ParserCalls++;
            pipeline.DocumentProcessed += document =>
            {
                DocumentCalls++;
                foreach (var heading in document.Descendants<HeadingBlock>()) heading.Level = 3;
            };
        }
        public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
        {
            RendererCalls++;
            var html = (HtmlRenderer)renderer;
            html.ObjectRenderers.Replace<ParagraphRenderer>(new ArticleRenderer());
            html.ObjectRenderers.Insert(0, new CellRenderer());
        }
    }
    private sealed class ArticleRenderer : HtmlObjectRenderer<ParagraphBlock>
    {
        protected override void Write(HtmlRenderer renderer, ParagraphBlock block)
        {
            renderer.Write("<article>"); if (block.Inline is not null) renderer.WriteChildren(block.Inline); renderer.Write("</article>");
        }
    }
    private sealed class CellRenderer : HtmlObjectRenderer<TableCell>
    {
        protected override void Write(HtmlRenderer renderer, TableCell block)
        {
            renderer.Write("<custom>");
            foreach (var paragraph in block.Cast<ParagraphBlock>()) if (paragraph.Inline is not null) renderer.WriteChildren(paragraph.Inline);
            renderer.Write("</custom>");
        }
    }
}
