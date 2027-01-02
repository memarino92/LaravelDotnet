using System.Collections;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public partial class OutputStyle
{
    public ConsoleTable CreateTable()
    {
        var writer = GetStyledHelperOutput();
        var tableStyle = ConsoleTable.GetStyleDefinition("symfony-style-guide").Clone();
        tableStyle.CellHeaderFormat = "<info>%s</info>";
        return new ConsoleTable(writer).SetStyle(tableStyle);
    }

    public void Table(IEnumerable headers, IEnumerable rows)
    {
        ValidateTableArguments(headers, rows);
        CreateTable().SetHeaders(headers).SetRows(rows).Render(); NewLines();
    }

    public void HorizontalTable(IEnumerable headers, IEnumerable rows)
    {
        ValidateTableArguments(headers, rows);
        CreateTable().SetHorizontal().SetHeaders(headers).SetRows(rows).Render(); NewLines();
    }

    private static void ValidateTableArguments(IEnumerable headers, IEnumerable rows)
    {
        ArgumentNullException.ThrowIfNull(headers); ArgumentNullException.ThrowIfNull(rows);
        if (headers is string || rows is string) throw new ArgumentException("Table rows and headers must be collections.");
    }

    public void DefinitionList(params object?[] list)
    {
        ArgumentNullException.ThrowIfNull(list); var headers = new List<object?>(); var row = new List<object?>();
        foreach (var value in list)
        {
            if (value is ConsoleTableSeparator separator) { headers.Add(separator); row.Add(separator); continue; }
            if (value is string title) { headers.Add(new ConsoleTableCell(title, columnSpan: 2)); row.Add(null); continue; }
            if (value is not IEnumerable sequence) throw new ArgumentException("Value should be an array, string, or an instance of TableSeparator.", nameof(list));
            var entries = Arr.IterableEntries(sequence).ToArray();
            headers.Add(entries.Length == 0 ? null : entries[0].Key); row.Add(entries.Length == 0 ? false : entries[0].Value);
        }
        HorizontalTable(headers, new[] { row });
    }

    // A TextWriter has no formatter/verbosity of its own. This adapter supplies the
    // live underlying-output contract while keeping table writes outside style history.
    private TextWriter GetStyledHelperOutput()
    {
        var channel = output as ConsoleOutput ?? this as ConsoleOutput;
        return channel is not null ? channel.Section() : output is OutputStyle style ? style : new StyleHelperOutput(this);
    }
    private sealed class StyleHelperOutput(OutputStyle owner) : OutputStyle(owner.output)
    {
        public override ConsoleFormatter Formatter { get => owner.Formatter; set => owner.Formatter = value; }
        public override ConsoleVerbosity Verbosity { get => owner.Verbosity; set => owner.Verbosity = value; }
        protected override void WriteFormatted(string message, bool newline) => owner.WriteFormatted(message, newline);
        protected override Task WriteFormattedAsync(ReadOnlyMemory<char> message, bool newline, CancellationToken cancellationToken)
            => owner.WriteFormattedAsync(message, newline, cancellationToken);
    }
}
