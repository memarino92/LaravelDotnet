using System.Globalization;
using System.Text;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Parsers;
using Markdig.Parsers.Inlines;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Renderers.Html.Inlines;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace LaravelDotnet.Support;

// Adapts Markdig and League CommonMark rendering conventions.
// See LICENSE.markdig.md and LICENSE.commonmark.md; original modifications are MIT licensed.
internal static class MarkdownRendering
{
    internal static string Render(ReadOnlySpan<byte> value, bool inlineOnly, object? options = null, IEnumerable<IMarkdownExtension>? extensions = null) => Render(new UTF8Encoding(false, true).GetString(value), inlineOnly, options, extensions);
    internal static string Render(string value, bool inlineOnly, object? options = null, IEnumerable<IMarkdownExtension>? extensions = null)
    {
        var settings = new MarkdownSettings(options);
        var builder = new MarkdownPipelineBuilder().UsePipeTables(new PipeTableOptions { UseGfmRules = true }).UseTaskLists();
        builder.MaximumNestingDepth = int.MaxValue;
        if (inlineOnly)
        {
            builder.BlockParsers.Clear();
            builder.BlockParsers.Add(new ParagraphBlockParser { ParseSetextHeadings = false });
        }
        builder.Extensions.Add(new CompatibilityExtension(settings, inlineOnly));
        if (extensions is not null) foreach (var extension in extensions) builder.Extensions.Add(extension);
        var pipeline = builder.Build();
        using var writer = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        var renderer = new CaptureRenderer(writer) { MaximumNestingDepth = int.MaxValue };
        pipeline.Setup(renderer);
        renderer.Render(Markdig.Markdown.Parse(value, pipeline));
        return writer.ToString();
    }
    private sealed class CompatibilityExtension(MarkdownSettings settings, bool inlineOnly) : IMarkdownExtension
    {
        public void Setup(MarkdownPipelineBuilder builder)
        {
            var nesting = settings.Integer("max_nesting_level", long.MaxValue);
            if (builder.BlockParsers.FindExact<ListBlockParser>() is { } lists)
            {
                if (nesting != long.MaxValue)
                {
                    var configured = new ConfiguredListParser(nesting);
                    builder.BlockParsers.Replace<ListBlockParser>(configured);
                    lists = configured;
                }
                var markers = settings.Strings("commonmark/unordered_list_markers", ["*", "+", "-"]);
                if (markers.Length == 0) throw MarkdownSettings.Invalid("commonmark/unordered_list_markers");
                if (!markers.SequenceEqual(["*", "+", "-"])) lists.ItemParsers.Replace<UnorderedListItemParser>(new ConfiguredListItemParser(markers));
            }
            if (nesting != long.MaxValue)
            {
                var preserved = new Dictionary<ParagraphBlock, Dictionary<int, int>>();
                var paragraph = builder.BlockParsers.FindExact<ParagraphBlockParser>()!;
                builder.BlockParsers.Replace<ParagraphBlockParser>(new PreservingParagraphParser(preserved) { ParseSetextHeadings = paragraph.ParseSetextHeadings });
                builder.BlockParsers.Insert(0, new NestingParagraphParser(nesting, Enumerable.Range(1, 127).Select(value => (char)value).ToArray(), preserved));
                builder.BlockParsers.Insert(1, new NestingParagraphParser(nesting, null, preserved));
            }
            builder.InlineParsers.Insert(0, new MarkdownUrlParser(settings));
            var emphasis = builder.InlineParsers.FindExact<EmphasisInlineParser>()!;
            _ = settings.Flag("commonmark/use_asterisk", true);
            _ = settings.Flag("commonmark/use_underscore", true);
            builder.InlineParsers.InsertBefore<EmphasisInlineParser>(new MarkdownEmphasisParser(emphasis, settings));
            builder.DocumentProcessed += document =>
            {
                MarkdownAutolinks.ApplyEmails(document);
                long completedCells = 0;
                foreach (var table in document.Descendants<Table>())
                {
                    var maximum = settings.Integer("table/max_autocompleted_cells", 10_000);
                    foreach (var row in table.Cast<TableRow>().Where(row => !row.IsHeader))
                        for (var index = 0; index < row.Count; index++)
                            if (row[index] is TableCell cell && (cell.Count == 0 || cell.Span.IsEmpty && cell.Span.Start > row.Span.End) && completedCells++ >= maximum) row.RemoveAt(index--);
                }
                foreach (var list in document.Descendants<ListBlock>()) list.GetAttributes().Classes?.Remove("contains-task-list");
                foreach (var item in document.Descendants<ListItemBlock>()) item.GetAttributes().Classes?.Remove("task-list-item");
            };
        }
        public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
        {
            if (renderer is not CaptureRenderer html) return;
            var context = new RenderingContext(html, settings, inlineOnly);
            context.Install<MarkdownDocument>(context.Document);
            context.Install<ParagraphBlock>(context.Paragraph);
            context.Install<HeadingBlock>((block) => context.Tag("h" + block.Level.ToString(CultureInfo.InvariantCulture), context.Inlines(block), block));
            context.Install<QuoteBlock>(context.Quote);
            context.Install<ListBlock>(context.List);
            context.Install<ListItemBlock>(context.Item);
            context.Install<HtmlBlock>(context.RawBlock);
            context.Install<CodeBlock>(context.Code);
            context.Install<ThematicBreakBlock>((block) => context.Tag("hr", "", block, selfClosing: true));
            context.Install<Table>(context.Table);
            context.Install<TableRow>(context.Row);
            context.Install<TableCell>(context.Cell);
            html.ObjectRenderers.Replace<HtmlInlineRenderer>(new RawInlineRenderer(context));
            html.ObjectRenderers.Replace<HtmlTaskListRenderer>(new TaskMarkerRenderer(context));
            html.ObjectRenderers.Replace<LineBreakInlineRenderer>(new BreakRenderer(settings));
            html.ObjectRenderers.Replace<LinkInlineRenderer>(new SafeLinkRenderer(context, settings));
            html.ObjectRenderers.Replace<AutolinkInlineRenderer>(new SafeAutolinkRenderer(context, settings));
            var emphasis = html.ObjectRenderers.FindExact<EmphasisInlineRenderer>()!;
            var previous = emphasis.GetTag;
            emphasis.GetTag = inline => inline.DelimiterChar == '~' ? "del" : previous(inline);
        }
    }
    private class PreservingParagraphParser(Dictionary<ParagraphBlock, Dictionary<int, int>> preserved) : ParagraphBlockParser
    {
        protected Dictionary<ParagraphBlock, Dictionary<int, int>> Preserved { get; } = preserved;
        public override bool Close(BlockProcessor processor, Block block)
        {
            if (block is not ParagraphBlock paragraph || !Preserved.Remove(paragraph, out var starts)) return base.Close(processor, block);
            var count = paragraph.Lines.Count;
            var keep = base.Close(processor, block);
            if (paragraph.Lines.Count == count)
                foreach (var (index, start) in starts) paragraph.Lines.Lines[index].Slice.Start = start;
            return keep;
        }
    }
    private sealed class NestingParagraphParser(long maximum, char[]? openingCharacters, Dictionary<ParagraphBlock, Dictionary<int, int>> preserved) : PreservingParagraphParser(preserved)
    {
        public override void Initialize()
        {
            OpeningCharacters = openingCharacters;
            ParseSetextHeadings = false;
        }
        public override bool CanInterrupt(BlockProcessor processor, Block block)
        {
            var ancestors = new List<Block>();
            for (Block? current = block; current is not null && current is not MarkdownDocument; current = current.Parent) ancestors.Add(current);
            var depth = 0;
            foreach (var current in ancestors.AsEnumerable().Reverse())
            {
                if (!current.IsOpen && current is not (ParagraphBlock or ListBlock)) break;
                depth++;
            }
            return depth >= maximum;
        }
        public override BlockState TryContinue(BlockProcessor processor, Block block)
        {
            processor.Line.Start = processor.StartBeforeIndent;
            if (block is ParagraphBlock paragraph && !processor.IsBlankLine)
            {
                if (!Preserved.TryGetValue(paragraph, out var starts)) Preserved[paragraph] = starts = new();
                starts[paragraph.Lines.Count] = processor.Line.Start;
            }
            return base.TryContinue(processor, block);
        }
    }
    private sealed class ConfiguredListItemParser : UnorderedListItemParser
    {
        private readonly Dictionary<Rune, char> identities = new();
        internal ConfiguredListItemParser(string[] markers)
        {
            var characters = markers.SelectMany(marker => marker.EnumerateRunes()).Distinct().ToArray();
            var used = characters.Where(character => character.IsBmp).Select(character => (char)character.Value).ToHashSet();
            var next = 1;
            foreach (var character in characters)
            {
                if (character.IsBmp) identities[character] = (char)character.Value;
                else
                {
                    while (used.Contains((char)next)) next++;
                    identities[character] = (char)next; used.Add((char)next++);
                }
            }
            OpeningCharacters = characters.Select(character => character.ToString()[0]).Distinct().ToArray();
        }
        public override bool TryParse(BlockProcessor state, char pendingBulletType, out ListInfo result)
        {
            var character = Rune.GetRuneAt(state.Line.Text, state.Line.Start);
            if (!identities.TryGetValue(character, out var identity)) { result = default; return false; }
            result = new ListInfo(identity);
            for (var index = 0; index < character.Utf16SequenceLength; index++) state.NextChar();
            return true;
        }
    }
    private sealed class ConfiguredListParser(long maximum) : ListBlockParser
    {
        public override BlockState TryContinue(BlockProcessor processor, Block block)
        {
            if (block is ListItemBlock item && !processor.IsBlankLine && processor.Indent < Math.Abs(item.ColumnWidth))
            {
                var depth = 0;
                for (var parent = item.Parent; parent is not null && parent is not MarkdownDocument; parent = parent.Parent) depth++;
                if (depth >= maximum) return BlockState.None;
            }
            return base.TryContinue(processor, block);
        }
    }
    private sealed class CaptureRenderer(TextWriter writer) : HtmlRenderer(writer)
    {
        internal string Capture(Action action)
        {
            var parent = Writer; var wasLine = previousWasLine;
            using var captured = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
            Writer = captured; previousWasLine = true;
            try { action(); return captured.ToString(); }
            finally { Writer = parent; previousWasLine = wasLine; }
        }
    }
    private sealed class RenderingContext(CaptureRenderer renderer, MarkdownSettings settings, bool inlineOnly)
    {
        private readonly IMarkdownObjectRenderer nativeCode = renderer.ObjectRenderers.FindExact<CodeBlockRenderer>()!;
        private readonly IMarkdownObjectRenderer nativeHtml = renderer.ObjectRenderers.FindExact<HtmlBlockRenderer>()!;
        internal void Install<T>(Func<T, string> render) where T : Block
        {
            var original = renderer.ObjectRenderers.FirstOrDefault(candidate => candidate.Accept(renderer, typeof(T)));
            renderer.ObjectRenderers.Insert(0, new CoreBlockRenderer<T>(render, original));
        }
        internal string Capture(MarkdownObject node) => renderer.Capture(() => renderer.Write(node));
        internal string Children(ContainerBlock parent) => string.Join(settings.BlockSeparator, parent.Where(block => block is not (LinkReferenceDefinitionGroup or LinkReferenceDefinition)).Select(Capture));
        internal string Inlines(LeafBlock block) => block.Inline is null ? "" : renderer.Capture(() => renderer.WriteChildren(block.Inline));
        internal string Document(MarkdownDocument document)
        {
            var result = Children(document);
            return !inlineOnly && result.Length > 0 ? result + "\n" : result;
        }
        internal string Paragraph(ParagraphBlock block)
        {
            if (block.Inline?.FirstChild is null) return "";
            var text = Inlines(block);
            if (block.Parent is TableCell) return text;
            if (inlineOnly) return text + settings.BlockSeparator;
            return block.Parent is ListItemBlock { Parent: ListBlock { IsLoose: false } } ? text : Tag("p", text, block);
        }
        internal string Quote(QuoteBlock block)
        {
            var content = Children(block);
            return Tag("blockquote", settings.InnerSeparator + content + (content.Length > 0 ? settings.InnerSeparator : ""), block);
        }
        internal string List(ListBlock list)
        {
            var attributes = Attributes(list);
            if (list.IsOrdered && list.OrderedStart is not null and not "1") attributes["start"] = list.OrderedStart;
            return Tag(list.IsOrdered ? "ol" : "ul", settings.InnerSeparator + Children(list) + settings.InnerSeparator, attributes: attributes);
        }
        internal string Item(ListItemBlock item)
        {
            var blocks = item.Where(block => block is not (LinkReferenceDefinitionGroup or LinkReferenceDefinition)).ToArray();
            var tight = item.Parent is ListBlock { IsLoose: false };
            var content = Children(item);
            if (blocks.Length > 0 && (!tight || blocks[0] is not ParagraphBlock)) content = "\n" + content;
            if (blocks.Length > 0 && (!tight || blocks[^1] is not ParagraphBlock)) content += "\n";
            return Tag("li", content, item);
        }
        private static string WithoutFinalLine(string value) => value.EndsWith('\n') ? value[..^1] : value;
        internal string Code(CodeBlock block) => WithoutFinalLine(renderer.Capture(() => nativeCode.Write(renderer, block)));
        internal string RawBlock(HtmlBlock block) => RawHtml(WithoutFinalLine(renderer.Capture(() => nativeHtml.Write(renderer, block))));
        internal string RawHtml(string value)
        {
            var mode = settings.HtmlInput;
            if (mode == "strip") return "";
            if (mode == "escape") return value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
            var tags = settings.Strings("disallowed_raw_html/disallowed_tags", ["title", "textarea", "style", "xmp", "iframe", "noembed", "noframes", "script", "plaintext"]);
            if (tags.Length == 0) return value;
            var quoted = tags.Select(tag => Encoding.UTF8.GetString(Str.QuoteRegexText(Encoding.UTF8.GetBytes(tag))));
            var pattern = @"/<(\/?(?:" + string.Join("|", quoted) + @")(?:[\s\/>]|$))/i";
            var filtered = PhpRegex.Replace(pattern, Encoding.UTF8.GetBytes(value), "&lt;$1"u8, null, -1);
            return filtered is null ? value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal) : Encoding.UTF8.GetString(filtered);
        }
        internal string Tag(string tag, string content, MarkdownObject? node = null, Dictionary<string, object?>? attributes = null, bool selfClosing = false)
        {
            var result = new StringBuilder("<").Append(tag);
            foreach (var (key, value) in attributes ?? Attributes(node))
            {
                if (value is false) continue;
                result.Append(' ').Append(key);
                if (value is not true) result.Append("=\"").Append(Escape(AttributeText(value))).Append('"');
            }
            return result.Append(content.Length > 0 ? ">" + content + "</" + tag + ">" : selfClosing ? tag == "input" ? ">" : " />" : "></" + tag + ">").ToString();
        }
        internal static string Escape(string value) => value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);
        private static string AttributeText(object? value) => value is IEnumerable<string> list ? string.Join(" ", list) : value is object?[] array ? string.Join(" ", array.Select(item => item as string ?? throw MarkdownSettings.Invalid("table/alignment_attributes"))) : value as string ?? "";
        internal static Dictionary<string, object?> Attributes(MarkdownObject? node)
        {
            var result = new Dictionary<string, object?>(StringComparer.Ordinal);
            var attributes = node?.TryGetAttributes();
            if (attributes is null) return result;
            if (attributes.Id is not null) result["id"] = attributes.Id;
            if (attributes.Classes is { Count: > 0 }) result["class"] = string.Join(" ", attributes.Classes);
            if (attributes.Properties is not null) foreach (var property in attributes.Properties) result[property.Key] = property.Value;
            return result;
        }
        internal string Task(TaskList marker)
        {
            var attributes = Attributes(marker);
            if (marker.Checked) attributes["checked"] = "";
            attributes["disabled"] = ""; attributes["type"] = "checkbox";
            return Tag("input", "", attributes: attributes, selfClosing: true);
        }
        internal string Table(Table table)
        {
            var sections = new List<string>();
            foreach (var group in table.Cast<TableRow>().GroupBy(row => row.IsHeader))
            {
                var rows = group.Select(Capture);
                sections.Add(Tag(group.Key ? "thead" : "tbody", settings.InnerSeparator + string.Join(settings.BlockSeparator, rows) + settings.InnerSeparator));
            }
            var inner = string.Join(settings.BlockSeparator, sections).Trim(' ', '\n', '\r', '\t', '\v', '\0');
            var result = Tag("table", settings.InnerSeparator + inner + settings.InnerSeparator, table);
            if (settings.Flag("table/wrap/enabled", false)) result = Tag(settings.Text("table/wrap/tag", "div"), result, attributes: settings.Map("table/wrap/attributes", new(StringComparer.Ordinal)));
            return result;
        }
        internal string Row(TableRow row) => Tag("tr", settings.InnerSeparator + Children(row) + settings.InnerSeparator, row);
        internal string Cell(TableCell cell)
        {
            var row = (TableRow)cell.Parent!;
            var table = (Table)row.Parent!;
            var index = row.IndexOf(cell);
            var attributes = Attributes(cell);
            if (index < table.ColumnDefinitions.Count && table.ColumnDefinitions[index].Alignment is { } alignment)
            {
                var side = alignment.ToString().ToLowerInvariant();
                foreach (var (key, value) in settings.Map("table/alignment_attributes/" + side, new(StringComparer.Ordinal) { ["align"] = side })) attributes[key] = value;
            }
            return Tag(row.IsHeader ? "th" : "td", Children(cell), attributes: attributes);
        }
        private sealed class CoreBlockRenderer<T>(Func<T, string> render, IMarkdownObjectRenderer? original) : HtmlObjectRenderer<T> where T : Block
        {
            protected override void Write(HtmlRenderer html, T block)
            {
                if (original is not null && !html.ObjectRenderers.Contains(original))
                {
                    var custom = html.ObjectRenderers.FirstOrDefault(candidate => !ReferenceEquals(candidate, this) && candidate.Accept(html, block.GetType()));
                    if (custom is not null) { custom.Write(html, block); return; }
                }
                html.Write(render(block));
            }
        }
    }
    private sealed class RawInlineRenderer(RenderingContext context) : HtmlObjectRenderer<HtmlInline>
    {
        protected override void Write(HtmlRenderer renderer, HtmlInline inline) => renderer.Write(context.RawHtml(inline.Tag));
    }
    private sealed class TaskMarkerRenderer(RenderingContext context) : HtmlObjectRenderer<TaskList>
    {
        protected override void Write(HtmlRenderer renderer, TaskList marker) => renderer.Write(context.Task(marker));
    }
    private sealed class BreakRenderer(MarkdownSettings settings) : HtmlObjectRenderer<LineBreakInline>
    {
        protected override void Write(HtmlRenderer renderer, LineBreakInline line) => renderer.Write(line.IsHard ? "<br />\n" : settings.SoftBreak);
    }
    private static bool UnsafeUrl(string url)
    {
        url = url.Replace("\t", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal);
        var first = 0; while (first < url.Length && url[first] <= 32) first++;
        url = url[first..];
        return Str.IsMatch(@"/^(?:javascript|vbscript|file|data):/i", url) && !Str.IsMatch(@"/^data:image\/(?:png|gif|jpeg|webp)[;,]/i", url);
    }
    private sealed class SafeLinkRenderer(RenderingContext context, MarkdownSettings settings) : LinkInlineRenderer
    {
        protected override void Write(HtmlRenderer renderer, LinkInline link)
        {
            if (settings.AllowUnsafeLinks) { base.Write(renderer, link); return; }
            var oldUrl = link.Url; var dynamic = link.GetDynamicUrl;
            var url = dynamic?.Invoke() ?? oldUrl ?? "";
            try
            {
                link.GetDynamicUrl = null;
                link.Url = url;
                if (!UnsafeUrl(url)) { base.Write(renderer, link); return; }
                if (link.IsImage) { link.Url = ""; base.Write(renderer, link); return; }
                var attributes = RenderingContext.Attributes(link);
                attributes.Remove("href");
                if (link.Title is not null) attributes["title"] = link.Title;
                var contents = ((CaptureRenderer)renderer).Capture(() => renderer.WriteChildren(link));
                renderer.Write(context.Tag("a", contents, attributes: attributes));
            }
            finally { link.Url = oldUrl; link.GetDynamicUrl = dynamic; }
        }
    }
    private sealed class SafeAutolinkRenderer(RenderingContext context, MarkdownSettings settings) : AutolinkInlineRenderer
    {
        protected override void Write(HtmlRenderer renderer, AutolinkInline link)
        {
            if (settings.AllowUnsafeLinks || !UnsafeUrl(link.IsEmail ? "mailto:" + link.Url : link.Url)) { base.Write(renderer, link); return; }
            var attributes = RenderingContext.Attributes(link); attributes.Remove("href");
            renderer.Write(context.Tag("a", RenderingContext.Escape(link.Url), attributes: attributes));
        }
    }
}
