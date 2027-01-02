using System.Globalization;
using System.Text;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Creates independently redrawable sections over one caller-owned output stream.</summary>
public sealed class ConsoleSections
{
    internal readonly List<ConsoleSectionOutput> Sections = [];
    internal TextWriter Sink { get; }
    internal Func<int> Width { get; }
    private readonly OutputStyle root;
    public ConsoleSections(TextWriter output, Func<int>? terminalWidth = null)
    {
        ArgumentNullException.ThrowIfNull(output); root = output as OutputStyle ?? new OutputStyle(output);
        var sink = output; while(sink is OutputStyle style) sink = style.GetOutput(); Sink = sink;
        Width = terminalWidth ?? ConsoleTerminalWidth.Read;
    }
    public ConsoleSectionOutput CreateSection() => new(this, root.Verbosity, root.Formatter);
}

/// <summary>A non-owning output style with retained section content and terminal redraws.</summary>
public sealed class ConsoleSectionOutput : OutputStyle, IConsoleProgressSection
{
    private readonly ConsoleSections group;
    private readonly List<string> content = [];
    private int lines, maxHeight;
    internal ConsoleSectionOutput(ConsoleSections group, ConsoleVerbosity verbosity, ConsoleFormatter formatter) : this(new SectionSink(group), group, verbosity, formatter) { }
    private ConsoleSectionOutput(SectionSink sink, ConsoleSections group, ConsoleVerbosity verbosity, ConsoleFormatter formatter) : base(sink)
    {
        this.group = group; sink.Owner = this; Verbosity = verbosity; Formatter = formatter; group.Sections.Insert(0, this);
    }
    public string Content => string.Concat(content);
    public string VisibleContent => maxHeight == 0 ? Content : string.Concat(maxHeight > 0 ? content.TakeLast(maxHeight) : content.Skip((int)Math.Min(int.MaxValue, -(long)maxHeight)));
    public int MaxHeight
    {
        get => maxHeight;
        set
        {
            var previous = maxHeight; maxHeight = value; var frame = new StringBuilder();
            var erased = PopUntilCurrent(frame, previous != 0 ? Math.Min(previous, lines) : lines); var visible = VisibleContent;
            frame.Append(visible); if(visible.Length > 0 && !visible.EndsWith(NewLine, StringComparison.Ordinal)) frame.Append(NewLine);
            frame.Append(erased); group.Sink.Write(frame.ToString());
        }
    }
    public void Clear(int? count = null)
    {
        if(content.Count == 0 || !Decorated || count is <= 0) return;
        var clearing = count ?? lines;
        if(count is > 0)
        {
            var start = Math.Max(0, content.Count - count.Value); var removed = content.GetRange(start, content.Count - start); content.RemoveRange(start, content.Count - start);
            foreach(var line in removed) clearing += DisplayHeight(line, group.Width()) - 1;
        }
        else content.Clear();
        var previous = lines; lines = Math.Max(0, lines - clearing); var frame = new StringBuilder();
        if(maxHeight != 0 && previous > maxHeight)
        {
            var erased = PopUntilCurrent(frame, maxHeight); frame.Append(VisibleContent).Append(erased);
        }
        else frame.Append(PopUntilCurrent(frame, maxHeight != 0 ? Math.Min(maxHeight, clearing) : clearing));
        group.Sink.Write(frame.ToString());
    }
    void IConsoleProgressSection.Clear(int? lines) => Clear(lines);
    public void Overwrite(string message) => Overwrite([message]);
    public void Overwrite(IEnumerable<string> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if(content.Count == 0 || !Decorated) { WriteLines(messages); return; }
        var cleared = lines; content.Clear(); lines = 0;
        foreach(var message in messages) AddContent(Formatter.Format(message), true);
        var frame = new StringBuilder(); var erased = PopUntilCurrent(frame, maxHeight != 0 ? Math.Min(maxHeight, cleared) : cleared);
        frame.Append(VisibleContent).Append(erased); group.Sink.Write(frame.ToString());
    }
    public int AddContent(string input, bool newline = true)
    {
        ArgumentNullException.ThrowIfNull(input); var pieces = input.Split(NewLine, StringSplitOptions.None); var added = 0; var width = group.Width();
        for(var index = 0; index < pieces.Length; index++)
        {
            var line = pieces[index] + (index < pieces.Length - 1 || newline ? NewLine : ""); if(line.Length == 0) continue;
            if(index == 0 && content.Count > 0 && !content[^1].EndsWith(NewLine, StringComparison.Ordinal))
            {
                lines -= DisplayHeight(content[^1], width); line = content[^1] + line; content[^1] = line;
            }
            else content.Add(line);
            added += DisplayHeight(line, width);
        }
        lines += added; return added;
    }
    public void AddNewLineOfInputSubmit() { content.Add(NewLine); lines++; }
    void IConsoleProgressSection.WriteTerminal(string text) => group.Sink.Write(text);
    private string Render(string message, bool newline)
    {
        if(!newline && message.EndsWith(NewLine, StringComparison.Ordinal)) { message = message[..^NewLine.Length]; newline = true; }
        if(!Decorated) return message + (newline ? NewLine : "");
        if(message.Length == 0 && !newline) return "";
        var last = content.Count > 0 ? content[^1] : ""; var deleteLast = Arr.Truthy(last) && !last.EndsWith(NewLine, StringComparison.Ordinal);
        var clear = deleteLast ? DisplayHeight(last, group.Width()) : 0; var previous = lines; AddContent(message, newline);
        var frame = new StringBuilder();
        if(maxHeight > 0 && lines > maxHeight)
        {
            var erased = PopUntilCurrent(frame, Math.Min(maxHeight, previous)); var visible = VisibleContent;
            frame.Append(visible); if(!visible.EndsWith(NewLine, StringComparison.Ordinal)) frame.Append(NewLine); frame.Append(erased);
        }
        else
        {
            var erased = PopUntilCurrent(frame, clear); frame.Append(deleteLast ? last : "").Append(message).Append(NewLine).Append(erased);
        }
        return frame.ToString();
    }
    private string PopUntilCurrent(StringBuilder frame, int count = 0)
    {
        var erased = new List<string>();
        foreach(var section in group.Sections)
        {
            if(ReferenceEquals(section, this)) break;
            count += section.maxHeight != 0 ? Math.Min(section.lines, section.maxHeight) : section.lines;
            var visible = section.VisibleContent;
            if(visible.Length > 0) erased.Add(visible.EndsWith(NewLine, StringComparison.Ordinal) ? visible : visible + NewLine);
        }
        if(count > 0) frame.Append("\u001b[").Append(count.ToString(CultureInfo.InvariantCulture)).Append("A\u001b[0J");
        erased.Reverse(); return string.Concat(erased);
    }
    private int DisplayHeight(string line, int width)
    {
        if(width <= 0) return 1;
        if(line.EndsWith(NewLine, StringComparison.Ordinal)) line = line[..^NewLine.Length]; line = ConsoleHelper.StripAnsi(line);
        var lineWidth = ConsoleHelper.Width(line.Replace("\t", "        ", StringComparison.Ordinal));
        if(lineWidth <= width || !line.Any(character => character == '\t' || character > 127)) return Math.Max(1, (int)Math.Ceiling(lineWidth / (double)width));
        var rows = 1; var column = 0; var iterator = StringInfo.GetTextElementEnumerator(line);
        while(iterator.MoveNext())
        {
            var character = iterator.GetTextElement(); if(character == "\t") { column = Math.Min(column - column % 8 + 8, width - 1); continue; }
            var size = ConsoleHelper.Width(character); if(column + size > width) { rows++; column = 0; } column += size;
        }
        return rows;
    }
    private sealed class SectionSink(ConsoleSections group) : TextWriter, IConsoleOutputSink
    {
        public ConsoleSectionOutput Owner { get; set; } = null!;
        public override Encoding Encoding => group.Sink.Encoding;
        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string NewLine { get => group.Sink.NewLine; set => group.Sink.NewLine = value; }
        public void WriteOutput(string message, bool newline) => group.Sink.Write(Owner.Render(message, newline));
        public Task WriteOutputAsync(ReadOnlyMemory<char> message, bool newline, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested(); return group.Sink.WriteAsync(Owner.Render(message.ToString(), newline).AsMemory(), cancellationToken);
        }
        public override void Write(string? value) => WriteOutput(value ?? "", false);
        public override void WriteLine(string? value) => WriteOutput(value ?? "", true);
        public override void Flush() => group.Sink.Flush();
        public override Task FlushAsync() => group.Sink.FlushAsync();
        public override Task FlushAsync(CancellationToken cancellationToken) => group.Sink.FlushAsync(cancellationToken);
    }
}
