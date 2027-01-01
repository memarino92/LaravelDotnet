using System.Text;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleApplication
{
    private string DescribeRst(IConsoleCommand command, bool showHidden, bool shortForm = false)
    {
        var text = new StringBuilder(); var name = command.Definition.Name;
        if (!shortForm) foreach (var alias in command.Aliases) text.Append(".. _").Append(alias).Append(":\n\n");
        text.Append(shortForm ? "``" + name + "``" : name).Append('\n').Append('.', Width(name)).Append("\n\n");
        if (Arr.Truthy(command.Description)) text.Append(command.Description).Append("\n\n");
        text.Append("Usage\n").Append(shortForm ? '"' : '^', 5).Append("\n\n");
        foreach (var usage in shortForm ? command.Aliases : new[] { Synopsis(command, false) }.Concat(command.Aliases).Concat(command.Usages)) text.Append("- ``").Append(usage).Append("``\n");
        if (shortForm) return PlainMarkdown(text.ToString());
        var help = ProcessedHelp(command); if (Arr.Truthy(help)) text.Append('\n').Append(help);
        var arguments = command.Definition.Arguments; var allOptions = DescriptorOptions(command, showHidden);
        if (arguments.Count > 0 || allOptions.Length > 0) text.Append("\n\n");
        if (arguments.Count > 0)
        {
            text.Append("Arguments\n^^^^^^^^^");
            foreach (var argument in arguments)
            {
                var argumentName = Arr.Truthy(argument.Name) ? argument.Name : "<none>";
                text.Append("\n\n").Append(argumentName).Append('\n').Append('"', Width(argumentName)).Append("\n\n");
                if (Arr.Truthy(argument.Description)) text.Append(DescriptionLines.Replace(argument.Description, "\n")).Append("\n\n");
                Field("Is required", argument.IsRequired); Field("Is array", argument.IsArray); Default(argument.DefaultValue);
            }
        }
        var options = allOptions.Where(option => option.Name is not ("help" or "silent" or "quiet" or "verbose" or "version" or "ansi" or "no-interaction")).ToArray();
        if (options.Length > 0)
        {
            if (arguments.Count > 0) text.Append("\n\n");
            text.Append("Options\n^^^^^^^\n\n");
            foreach (var option in options)
            {
                var optionName = "\\-\\-" + option.Name + (option.IsNegatable ? "|\\-\\-no-" + option.Name : "") + (option.Shortcut is null ? "" : "|-" + option.Shortcut.Replace("|", "|-", StringComparison.Ordinal));
                text.Append(optionName).Append('\n').Append('"', Width(optionName)).Append("\n\n");
                if (Arr.Truthy(option.Description)) text.Append(ConsoleAscii.Transform(DescriptionLines.Replace(option.Description, "\n\n") + "\n\n"));
                Field("Accept value", option.AcceptsValue); Field("Is value required", option.IsValueRequired); Field("Is multiple", option.IsArray);
                Field("Is negatable", option.IsNegatable); Field("Is deprecated", false); Field("Is hidden", option.IsHidden); Default(option.DefaultValue); text.Append("\n\n");
            }
        }
        return PlainMarkdown(text.ToString());

        void Field(string label, bool value) => text.Append("- **").Append(label).Append("**: ").Append(value ? "yes" : "no").Append('\n');
        void Default(object? value) => text.Append("- **Default**: ``").Append(PhpExport(value).Replace("\n", "", StringComparison.Ordinal)).Append("``");
    }

    private string DescribeRstList(ApplicationDescription description, bool shortForm)
    {
        var text = new StringBuilder(); var title = Name + " " + Version;
        var visible = description.Namespaces.Where(space => space.Commands.Any(description.Commands.ContainsKey)).ToArray();
        var all = All();
        KeyValuePair<string, IConsoleCommand>[] Commands(string space) => all.Where(pair => (space == "_global" ? !pair.Key.Contains(':', StringComparison.Ordinal) : pair.Key.StartsWith(space + ":", StringComparison.Ordinal)) && !pair.Value.IsHidden && !pair.Value.Aliases.Contains(pair.Key, StringComparer.Ordinal) && pair.Key != "completion").ToArray();
        text.Append(title).Append('\n').Append('=', Width(title)).Append("\n\nTable of Contents\n-----------------\n\n");
        foreach (var space in visible)
        {
            if (space.Id != "_global") text.Append("\n\n").Append(space.Id).Append('\n').Append('~', Width(space.Id)).Append("\n\n");
            text.Append("\n\n").AppendJoin('\n', Commands(space.Id).Select(pair => "- `" + pair.Key + "`_"));
        }
        text.Append("\n\nCommands\n--------\n\n");
        foreach (var space in visible)
        {
            var heading = space.Id == "_global" ? "Global" : space.Id;
            text.Append(heading).Append('\n').Append('~', Width(heading)).Append("\n\n");
            foreach (var pair in Commands(space.Id)) text.Append(DescribeRst(pair.Value, false, shortForm)).Append("\n\n");
        }
        return PlainMarkdown(text.ToString());
    }
    private static int Width(string value) => checked((int)UnicodeTextWidth.Measure(value));
}
