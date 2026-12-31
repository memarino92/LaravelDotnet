// Copyright (c) Alexandre Mutel. All rights reserved.
// Adapted from Markdig 1.8.0 EmphasisInlineParser (cb5bff386939a02c506417748a911e92a929890f).
// BSD-2-Clause; see LICENSE.markdig.md. Original modifications are MIT licensed.
// Tilde pairing follows League CommonMark 2.13.1; see LICENSE.commonmark.md.
using System.Diagnostics;
using Markdig.Parsers;
using Markdig.Parsers.Inlines;
using Markdig.Helpers;
using Markdig.Renderers.Html;
using Markdig.Syntax.Inlines;

namespace LaravelDotnet.Support;

// Preserve the built-in parser for extension configuration while processing all emphasis
// delimiters together, with equal-length one/two-tilde runs for GFM strikethrough.
internal sealed class MarkdownEmphasisParser : EmphasisInlineParser, IPostInlineProcessor
{
    private readonly EmphasisInlineParser inner;
    private readonly MarkdownSettings settings;
    private readonly Dictionary<Markdig.Syntax.LeafBlock, long> budgets = [];
    internal MarkdownEmphasisParser(EmphasisInlineParser inner, MarkdownSettings settings)
    {
        this.inner = inner;
        this.settings = settings;
        EmphasisDescriptors.Clear();
        EmphasisDescriptors.Add(new EmphasisDescriptor('~', 1, 2, true));
    }
    public override void Initialize()
    {
        base.Initialize();
        OpeningCharacters = inner.EmphasisDescriptors.Select(descriptor => descriptor.Character).Append('~').Distinct().ToArray();
    }
    public override bool Match(InlineProcessor processor, ref StringSlice slice)
    {
        var character = slice.CurrentChar;
        var matched = character == '~' ? base.Match(processor, ref slice) : inner.Match(processor, ref slice);
        if (!matched || processor.Inline is not EmphasisDelimiterInline delimiter) return matched;
        if (!settings.HasEmphasis(character)) { processor.Inline = delimiter.AsLiteralInline(); return true; }
        if (processor.Block is not { } block) return matched;
        if (!budgets.TryGetValue(block, out var remaining)) remaining = settings.Integer("max_delimiters_per_line", long.MaxValue);
        if (delimiter.DelimiterCount > remaining)
        {
            budgets[block] = 0;
            processor.Inline = delimiter.AsLiteralInline();
        }
        else budgets[block] = remaining - delimiter.DelimiterCount;
        return true;
    }
    bool IPostInlineProcessor.PostProcess(InlineProcessor state, Inline? root, Inline? lastChild, int postInlineProcessorIndex, bool isFinalProcessing)
    {
        if (root is not ContainerInline container)
        {
            return true;
        }

        List<EmphasisDelimiterInline>? delimiters = null;
        if (container is EmphasisDelimiterInline emphasisDelimiter)
        {
            delimiters = new List<EmphasisDelimiterInline>();
            delimiters.Add(emphasisDelimiter);
        }

        // Collect all EmphasisDelimiterInline by searching from the root container
        var child = container.FirstChild;
        while (child != null)
        {
            // Stop the search on the delimitation child
            if (child == lastChild)
            {
                break;
            }

            if (child is DelimiterInline delimiterInline)
            {
                // If we have a delimiter, we search into it as we should have a tree of EmphasisDelimiterInline
                if (delimiterInline is EmphasisDelimiterInline delimiter)
                {
                    delimiters ??= new List<EmphasisDelimiterInline>();
                    delimiters.Add(delimiter);
                }

                // Follow DelimiterInline (EmphasisDelimiter, TableDelimiter...)
                // If the delimiter has IsClosed=true (e.g., pipe table delimiter), it has no children
                // In that case, continue to next sibling instead of stopping
                var firstChild = delimiterInline.FirstChild;
                child = firstChild ?? delimiterInline.NextSibling;
            }
            else
            {
                child = child.NextSibling;
            }
        }

        if (delimiters != null)
        {
            ProcessEmphasis(state, delimiters);
        }
        return true;
    }

    private void ProcessEmphasis(InlineProcessor processor, List<EmphasisDelimiterInline> delimiters)
    {
        // The following method is inspired by the "An algorithm for parsing nested emphasis and links"
        // at the end of the CommonMark specs.

        // TODO: Benchmark difference between using List and LinkedList here since there could be a few Remove calls

        // Move current_position forward in the delimiter stack (if needed) until
        // we find the first potential closer with delimiter * or _. (This will be the potential closer closest to the beginning of the input – the first one in parse order.)
        for (int i = 0; i < delimiters.Count; i++)
        {
            var closeDelimiter = delimiters[i];
            // Skip delimiters not supported by this instance
            EmphasisDescriptor? emphasisDesc = closeDelimiter.DelimiterChar == '~' ? EmphasisDescriptors[0] : inner.EmphasisDescriptors.FirstOrDefault(item => item.Character == closeDelimiter.DelimiterChar);
            if (emphasisDesc is null)
            {
                continue;
            }

            if ((closeDelimiter.Type & DelimiterType.Close) != 0)
            {
                while (closeDelimiter.DelimiterCount >= emphasisDesc.MinimumCount)
                {
                    // Now, look back in the stack (staying above stack_bottom and the openers_bottom for this delimiter type)
                    // for the first matching potential opener (“matching” means same delimiter).
                    EmphasisDelimiterInline? openDelimiter = null;
                    int openDelimiterIndex = -1;
                    for (int j = i - 1; j >= 0; j--)
                    {
                        var previousOpenDelimiter = delimiters[j];

                        var isOddMatch = closeDelimiter.DelimiterChar != '~' && ((closeDelimiter.Type & DelimiterType.Open) != 0 || (previousOpenDelimiter.Type & DelimiterType.Close) != 0) &&
                                         previousOpenDelimiter.DelimiterCount != closeDelimiter.DelimiterCount &&
                                         (previousOpenDelimiter.DelimiterCount + closeDelimiter.DelimiterCount) % 3 == 0 &&
                                         (previousOpenDelimiter.DelimiterCount % 3 != 0 || closeDelimiter.DelimiterCount % 3 != 0);

                        if (previousOpenDelimiter.DelimiterChar == closeDelimiter.DelimiterChar &&
                            (previousOpenDelimiter.Type & DelimiterType.Open) != 0 &&
                            previousOpenDelimiter.DelimiterCount >= emphasisDesc.MinimumCount && !isOddMatch &&
                            (closeDelimiter.DelimiterChar != '~' || previousOpenDelimiter.DelimiterCount == closeDelimiter.DelimiterCount && closeDelimiter.DelimiterCount <= 2) &&
                            (closeDelimiter.DelimiterChar is not ('*' or '_') || settings.CanUseEmphasis(Math.Min(previousOpenDelimiter.DelimiterCount, closeDelimiter.DelimiterCount))))
                        {
                            openDelimiter = previousOpenDelimiter;
                            openDelimiterIndex = j;
                            break;
                        }
                    }

                    if (openDelimiter != null)
                    {
                    process_delims:
                        Debug.Assert(openDelimiter.DelimiterCount >= emphasisDesc.MinimumCount, "Extra emphasis should have been discarded by now");
                        Debug.Assert(closeDelimiter.DelimiterCount >= emphasisDesc.MinimumCount, "Extra emphasis should have been discarded by now");
                        int delimiterDelta = Math.Min(Math.Min(openDelimiter.DelimiterCount, closeDelimiter.DelimiterCount), emphasisDesc.MaximumCount);

                        // Insert an emph or strong emph node accordingly, after the text node corresponding to the opener.
                        EmphasisInline? emphasis = null;

                        // Go in backwards order to give priority to newer delegates
                        for (int delegateIndex = inner.TryCreateEmphasisInlineList.Count - 1; delegateIndex >= 0; delegateIndex--)
                        {
                            emphasis = inner.TryCreateEmphasisInlineList[delegateIndex].Invoke(closeDelimiter.DelimiterChar, delimiterDelta);
                            if (emphasis != null) break;
                        }

                        emphasis ??= new EmphasisInline
                        {
                            DelimiterChar = closeDelimiter.DelimiterChar,
                            DelimiterCount = delimiterDelta
                        };

                        // Update position for emphasis
                        var openDelimitercount = openDelimiter.DelimiterCount;
                        var closeDelimitercount = closeDelimiter.DelimiterCount;

                        emphasis!.Span.Start = openDelimiter.Span.Start + openDelimitercount - delimiterDelta;
                        emphasis.Line = openDelimiter.Line;
                        emphasis.Column = openDelimiter.Column + openDelimitercount - delimiterDelta;
                        emphasis.Span.End = closeDelimiter.Span.End - closeDelimitercount + delimiterDelta;

                        openDelimiter.Span.End -= delimiterDelta;
                        openDelimiter.Content.End -= delimiterDelta;
                        closeDelimiter.Content.Start += delimiterDelta;
                        closeDelimiter.Span.Start += delimiterDelta;
                        closeDelimiter.Column += delimiterDelta;

                        openDelimiter.DelimiterCount -= delimiterDelta;
                        closeDelimiter.DelimiterCount -= delimiterDelta;

                        var embracer = (ContainerInline)openDelimiter;

                        // Copy attributes attached to delimiter to the emphasis
                        var attributes = closeDelimiter.TryGetAttributes();
                        if (attributes != null)
                        {
                            emphasis.SetAttributes(attributes);
                        }

                        // Embrace all delimiters
                        embracer.EmbraceChildrenBy(emphasis);

                        // Remove any intermediate emphasis
                        for (int k = i - 1; k >= openDelimiterIndex + 1; k--)
                        {
                            var literalDelimiter = delimiters[k];
                            literalDelimiter.ReplaceBy(literalDelimiter.AsLiteralInline());
                            delimiters.RemoveAt(k);
                            i--;
                        }

                        if (closeDelimiter.DelimiterCount == 0)
                        {
                            var newParent = openDelimiter.DelimiterCount > 0 ? emphasis : emphasis.Parent!;
                            closeDelimiter.MoveChildrenAfter(newParent);
                            closeDelimiter.Remove();
                            delimiters.RemoveAt(i);
                            i--;

                            // Remove the open delimiter if it is also empty
                            if (openDelimiter.DelimiterCount == 0)
                            {
                                openDelimiter.MoveChildrenAfter(openDelimiter);
                                openDelimiter.Remove();
                                delimiters.RemoveAt(openDelimiterIndex);
                                i--;
                            }
                            break;
                        }

                        // The current delimiters are matching
                        if (openDelimiter.DelimiterCount >= emphasisDesc.MinimumCount &&
                            closeDelimiter.DelimiterCount >= emphasisDesc.MinimumCount)
                        {
                            if (closeDelimiter.DelimiterChar is not ('*' or '_') || settings.CanUseEmphasis(Math.Min(openDelimiter.DelimiterCount, closeDelimiter.DelimiterCount))) goto process_delims;
                            break;
                        }
                        else if (openDelimiter.DelimiterCount > 0)
                        {
                            // There are still delimiter characters left, there's just not enough of them
                            openDelimiter.ReplaceBy(openDelimiter.AsLiteralInline());
                            delimiters.RemoveAt(openDelimiterIndex);
                            i--;
                        }
                        else
                        {
                            // Remove the open delimiter if it is also empty
                            var firstChild = openDelimiter.FirstChild!;
                            firstChild.Remove();
                            openDelimiter.ReplaceBy(firstChild);
                            firstChild.IsClosed = true;
                            closeDelimiter.Remove();
                            firstChild.InsertAfter(closeDelimiter);
                            delimiters.RemoveAt(openDelimiterIndex);
                            i--;
                        }
                    }
                    else
                    {
                        // Keep unmatched closers attached until their trailing content
                        // has been moved out below.
                        break;
                    }
                }

                // Leftover delimiter characters keep the following inlines nested inside
                // the emphasis; move them out so they keep their original position.
                if (closeDelimiter.DelimiterCount > 0 && closeDelimiter.Parent is EmphasisInline closerParentEmphasis)
                {
                    var outermostEmphasis = closerParentEmphasis;
                    while (outermostEmphasis.Parent is EmphasisInline ancestorEmphasis)
                    {
                        outermostEmphasis = ancestorEmphasis;
                    }

                    closeDelimiter.MoveChildrenAfter(outermostEmphasis);
                    closeDelimiter.Remove();
                    outermostEmphasis.InsertAfter(closeDelimiter);
                }

                if (closeDelimiter.DelimiterCount > 0 && (closeDelimiter.Type & DelimiterType.Open) == 0)
                {
                    closeDelimiter.ReplaceBy(closeDelimiter.AsLiteralInline());
                    delimiters.RemoveAt(i);
                    i--;
                }
            }
        }

        // Any delimiters left must be literal
        for (int i = 0; i < delimiters.Count; i++)
        {
            var delimiter = delimiters[i];
            delimiter.ReplaceBy(delimiter.AsLiteralInline());
        }
        delimiters.Clear();
    }

}
