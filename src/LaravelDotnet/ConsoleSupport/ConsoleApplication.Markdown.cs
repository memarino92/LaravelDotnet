using System.Globalization;
using System.Text;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleApplication
{
    private string DescribeMarkdown(IConsoleCommand command, bool showHidden, bool shortForm = false)
    {
        var text = new StringBuilder().Append('`').Append(command.Definition.Name).Append("`\n")
            .Append('-', checked((int)UnicodeTextWidth.Measure(command.Definition.Name)) + 2).Append("\n\n");
        if (command.Description.Length > 0) text.Append(command.Description).Append("\n\n");
        text.Append("### Usage\n\n");
        var usages = shortForm ? command.Aliases : new[] { Synopsis(command, false) }.Concat(command.Aliases).Concat(command.Usages);
        foreach (var usage in usages) text.Append("* `").Append(usage).Append("`\n");
        if (shortForm) return PlainMarkdown(text.ToString());
        var help = ProcessedHelp(command);
        if (help.Length > 0) text.Append('\n').Append(help);
        var arguments = command.Definition.Arguments;
        var options = DescriptorOptions(command, showHidden);
        if (arguments.Count > 0 || options.Length > 0) text.Append("\n\n");
        if (arguments.Count > 0)
        {
            text.Append("### Arguments");
            foreach (var argument in arguments)
            {
                text.Append("\n\n#### `").Append(argument.Name.Length == 0 ? "<none>" : argument.Name).Append("`\n\n");
                Description(argument.Description);
                Field("Is required", argument.IsRequired); Field("Is array", argument.IsArray); Default(argument.DefaultValue);
            }
        }
        if (options.Length > 0)
        {
            if (arguments.Count > 0) text.Append("\n\n");
            text.Append("### Options");
            foreach (var option in options)
            {
                text.Append("\n\n#### `--").Append(option.Name);
                if (option.IsNegatable) text.Append("|--no-").Append(option.Name);
                if (option.Shortcut is not null) text.Append("|-").Append(option.Shortcut.Replace("|", "|-", StringComparison.Ordinal));
                text.Append("`\n\n"); Description(option.Description);
                Field("Accept value", option.AcceptsValue); Field("Is value required", option.IsValueRequired); Field("Is multiple", option.IsArray);
                Field("Is negatable", option.IsNegatable); Field("Is deprecated", false); Field("Is hidden", option.IsHidden); Default(option.DefaultValue);
            }
        }
        return PlainMarkdown(text.ToString());

        void Description(string description) { if (description.Length > 0) text.Append(DescriptionLines.Replace(description, "\n")).Append("\n\n"); }
        void Field(string name, bool value) => text.Append("* ").Append(name).Append(": ").Append(value ? "yes" : "no").Append('\n');
        void Default(object? value) => text.Append("* Default: `").Append(PhpExport(value).Replace("\n", "", StringComparison.Ordinal)).Append('`');
    }

    private static string PlainMarkdown(string value) => Styles.Replace(value, "").Replace("\\<", "<", StringComparison.Ordinal);
    private static string PhpExport(object? value, int depth = 0)
    {
        if (value is null) return "NULL";
        if (value is bool boolean) return boolean ? "true" : "false";
        if (value is string text) return "'" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal).Replace("\0", "' . \"\\0\" . '", StringComparison.Ordinal) + "'";
        if (Arr.Accessible(value))
        {
            var output = new StringBuilder("array (\n");
            foreach (var pair in Arr.Entries(value))
            {
                var key = long.TryParse(pair.Key, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) && number.ToString(CultureInfo.InvariantCulture) == pair.Key ? pair.Key : PhpExport(pair.Key);
                output.Append(' ', (depth + 1) * 2).Append(key).Append(" => ").Append(PhpExport(pair.Value, depth + 1)).Append(",\n");
            }
            return output.Append(' ', depth * 2).Append(')').ToString();
        }
        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "NULL";
    }
}
