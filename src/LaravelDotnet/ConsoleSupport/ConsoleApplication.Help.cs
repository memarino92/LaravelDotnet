using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleApplication
{
    public string Invocation { get; set; } = Path.GetFileNameWithoutExtension(Environment.GetCommandLineArgs()[0]);
    private static readonly Regex Styles = new(@"</?(?:info|comment|error|question|warning)(?:\s[^>]*)?>|</>", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private string DescribeText(IConsoleCommand command, bool raw, bool showHidden)
    {
        var options = DescriptorOptions(command, showHidden);
        var arguments = command.Definition.Arguments;
        var text = new StringBuilder();
        string Plain(string value) => raw ? new Stringable(value).StripTags().ToString() : Styles.Replace(value, "").Replace("\\<", "<", StringComparison.Ordinal);
        string Indent(string value) => Plain(value).Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\n  ", StringComparison.Ordinal);
        if (command.Description.Length > 0) text.Append("Description:\n  ").Append(Indent(command.Description)).Append("\n\n");
        text.Append("Usage:\n  ").Append(Plain(Synopsis(command).Replace("<", "\\<", StringComparison.Ordinal))).Append('\n');
        foreach (var usage in command.Aliases.Concat(command.Usages)) text.Append("  ").Append(Plain(usage.Replace("<", "\\<", StringComparison.Ordinal))).Append('\n');
        var width = options.Select(OptionWidth).Concat(arguments.Select(argument => checked((int)UnicodeTextWidth.Measure(argument.Name)))).DefaultIfEmpty().Max();
        if (arguments.Count > 0 || options.Length > 0) text.Append('\n');
        if (arguments.Count > 0)
        {
            text.Append("Arguments:\n");
            foreach (var argument in arguments)
                Row(argument.Name, argument.Description + DefaultText(argument.DefaultValue), width);
        }
        if (options.Length > 0)
        {
            if (arguments.Count > 0) text.Append('\n');
            text.Append("Options:\n");
            foreach (var option in options.Where(option => (option.Shortcut?.Length ?? 0) <= 1).Concat(options.Where(option => option.Shortcut?.Length > 1)))
            {
                var value = option.AcceptsValue ? "=" + option.Name.ToUpperInvariant() : "";
                if (option.IsValueOptional) value = "[" + value + "]";
                var label = (option.Shortcut is null ? "    " : "-" + option.Shortcut + ", ") + "--" + option.Name +
                    (option.IsNegatable ? "|--no-" + option.Name : value);
                var description = (option.IsHidden ? "[hidden] " : "") + option.Description + (option.AcceptsValue ? DefaultText(option.DefaultValue) : "") + (option.IsArray ? " (multiple values allowed)" : "");
                Row(label, description, width);
            }
        }
        var help = command.Help.Replace("%command.name%", command.Definition.Name, StringComparison.Ordinal)
            .Replace("%command.full_name%", Invocation + " " + command.Definition.Name, StringComparison.Ordinal)
            .Replace("%command.invocation%", Invocation + " " + command.Definition.Name, StringComparison.Ordinal);
        if (help.Length > 0 && help != command.Description) text.Append("\nHelp:\n  ").Append(Indent(help)).Append('\n');
        var prefix = command.Definition.Name + ":"; var children = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in registrations.Keys.Where(name => name.StartsWith(prefix, StringComparison.Ordinal)))
        {
            var child = Get(name); if (child.IsHidden || child.Definition.Name != name) continue;
            var segment = name[prefix.Length..].Split(':')[0];
            if (prefix + segment == name) children[segment] = child.Description; else children.TryAdd(segment, "");
        }
        if (children.Count > 0)
        {
            var childWidth = children.Keys.Max(Width);
            text.Append("\nAvailable sub-commands:");
            foreach (var child in children) text.Append("\n  ").Append(Plain(child.Key)).Append(' ', childWidth - Width(child.Key) + 2).Append(Plain(child.Value));
            text.Append('\n');
        }
        return text.ToString();

        void Row(string label, string description, int totalWidth) => text.Append("  ").Append(Plain(label)).Append(' ', Math.Max(0, totalWidth - (int)UnicodeTextWidth.Measure(label) + 2)).Append(Plain(description).Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\n" + new string(' ', totalWidth + 4), StringComparison.Ordinal)).Append('\n');
    }
    private static string DefaultText(object? value)
    {
        if (value is null || (Arr.Accessible(value) && !Arr.Entries(value).Any())) return "";
        return " [default: " + JsonSerializer.Serialize(value, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).Replace("\\\\", "\\", StringComparison.Ordinal) + "]";
    }
    private static int OptionWidth(CommandOptionDefinition option) => checked(1 + Math.Max((int)UnicodeTextWidth.Measure(option.Shortcut ?? ""), 1) + 4 + (int)UnicodeTextWidth.Measure(option.Name) +
        (option.IsNegatable ? 6 + (int)UnicodeTextWidth.Measure(option.Name) : option.AcceptsValue ? 1 + (int)UnicodeTextWidth.Measure(option.Name) + (option.IsValueOptional ? 2 : 0) : 0));
    private static string Synopsis(IConsoleCommand command, bool shortForm = true)
    {
        var elements = new List<string> { command.Definition.Name }; var tail = "";
        if (shortForm && command.Definition.Options.Count > 0) elements.Add("[options]");
        else if (!shortForm)
            foreach (var option in command.Definition.Options.Where(option => !option.IsHidden))
            {
                var value = option.AcceptsValue ? " " + (option.IsValueOptional ? "[" : "") + option.Name.ToUpperInvariant() + (option.IsValueOptional ? "]" : "") : "";
                elements.Add("[" + (option.Shortcut is null ? "" : "-" + option.Shortcut + "|") + "--" + option.Name + value + (option.IsNegatable ? "|--no-" + option.Name : "") + "]");
            }
        if ((shortForm ? command.Definition.Options.Count > 0 : command.Definition.Options.Any(option => !option.IsHidden)) && command.Definition.Arguments.Count > 0) elements.Add("[--]");
        foreach (var argument in command.Definition.Arguments)
        {
            var value = "<" + argument.Name + ">" + (argument.IsArray ? "..." : "");
            if (!argument.IsRequired) { value = "[" + value; tail += "]"; }
            elements.Add(value);
        }
        return string.Join(' ', elements) + tail;
    }

    private sealed partial class DefaultCommand(ConsoleApplication application, string key) : Command
    {
        private IConsoleCommand? helpTarget;
        public void SetHelpTarget(IConsoleCommand command) => helpTarget = command;
        public bool IsHelp => key == "help";
        protected override string CommandName => key;
        protected override bool CommandHidden => key == "_complete";
        protected override string CommandDescription => key switch { "help" => "Display help for a command", "list" => "List commands", "_complete" => "Internal command to provide shell completion suggestions", _ => "Dump the shell completion script" };
        protected override IEnumerable<CommandArgumentDefinition> GetArguments() => key switch
        {
            "help" => [new("command_name", description: "The command name", value: "help", completion: (_, suggestions) => suggestions.SuggestValues(application.DescribeRegistry(null, false).Commands.Keys))],
            "list" => [new("namespace", description: "The namespace name", completion: (_, suggestions) => suggestions.SuggestValues(application.DescribeRegistry(null, false).Namespaces.Select(value => value.Id)))],
            "completion" => [new("shell", description: "The shell type (e.g. \"bash\"), the value of the \"$SHELL\" env var will be used if this is not given", suggestedValues: ["bash", "fish", "zsh"])], _ => []
        };
        protected override IEnumerable<CommandOptionDefinition> GetOptions() => key switch
        {
            "help" => [new("format", valueRequired: true, description: "The output format (txt, xml, json, or md)", value: "txt", suggestedValues: ["txt", "xml", "json", "md", "rst"]), new("raw", description: "To output raw command help"), new("show-hidden-options", description: "Show hidden options", hidden: true)],
            "list" => [new("raw", description: "To output raw command list"), new("format", valueRequired: true, description: "The output format (txt, xml, json, or md)", value: "txt", suggestedValues: ["txt", "xml", "json", "md", "rst"]), new("short", description: "To skip describing commands' arguments")],
            "completion" => [new("debug", description: "Tail the completion debug log")],
            "_complete" => [new("shell", "s", valueRequired: true, description: "The shell type (\"bash\", \"fish\", \"zsh\")"), new("input", "i", valueRequired: true, array: true, description: "An array of input tokens (e.g. COMP_WORDS or argv)"), new("current", "c", valueRequired: true, description: "The index of the \"input\" array that the cursor is in (e.g. COMP_CWORD)"), new("api-version", "a", valueRequired: true, description: "The API version of the completion script"), new("symfony", "S", valueRequired: true, description: "deprecated")],
            _ => []
        };
        protected override string CommandHelp => key switch
        {
            "help" => "The <info>%command.name%</info> command displays help for a given command:\n\n  <info>%command.invocation% list</info>\n\nYou can also output the help in other formats by using the <info>--format</info> option:\n\n  <info>%command.invocation% --format=xml list</info>\n\nTo display the list of available commands, please use the <info>list</info> command.",
            "list" => "The <info>%command.name%</info> command lists all commands:\n\n  <info>%command.invocation%</info>\n\nYou can also display the commands for a specific namespace:\n\n  <info>%command.invocation% test</info>\n\nYou can also output the information in other formats by using the <info>--format</info> option:\n\n  <info>%command.invocation% --format=xml</info>\n\nIt's also possible to get raw list of commands (useful for embedding command runner):\n\n  <info>%command.invocation% --raw</info>",
            "completion" => application.CompletionHelp(),
            _ => ""
        };
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        {
            if (key == "completion") return application.DumpCompletionAsync(Argument("shell") as string, Arr.Truthy(Option("debug")), OutputStyle.Raw(Output), cancellationToken);
            if (key == "_complete") return ValueTask.FromResult(application.RunCompletion(Input(), OutputStyle.Raw(Output), cancellationToken));
            if (key == "list")
            {
                OutputStyle.Raw(Output).Write(application.DescribeList(Input().String("format").ToString(), Argument("namespace") as string, Arr.Truthy(Option("raw")), Arr.Truthy(Option("short"))));
                return ValueTask.FromResult(0);
            }
            if (key == "help")
            {
                var target = helpTarget ??= application.HelpTarget(Input().String("command_name").ToString(), Input().UnparsedTokens);
                var format = Input().String("format").ToString();
                var hidden = Arr.Truthy(Option("show-hidden-options"));
                OutputStyle.Raw(Output).Write(format switch { "txt" => application.DescribeText(target, Arr.Truthy(Option("raw")), hidden), "json" => application.DescribeJson(target, hidden), "md" => application.DescribeMarkdown(target, hidden), "xml" => application.DescribeXml(target, hidden), "rst" => application.DescribeRst(target, hidden), _ => throw new ArgumentException($"Unsupported format \"{format}\".") });
                helpTarget = null;
                return ValueTask.FromResult(0);
            }
            throw new InvalidOperationException($"Unknown builtin command \"{key}\".");
        }
    }
}
