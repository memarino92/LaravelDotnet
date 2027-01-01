using System.Globalization;
using System.Xml.Linq;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleApplication
{
    private string DescribeXml(IConsoleCommand command, bool showHidden) => XmlDocument(CommandXml(command, showHidden));
    private static string XmlDocument(XElement root) => "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + root.ToString().Replace("\r\n", "\n", StringComparison.Ordinal).Replace(" />", "/>", StringComparison.Ordinal) + "\n";

    private XElement CommandXml(IConsoleCommand command, bool showHidden, bool shortForm = false)
    {
        var usages = new XElement("usages");
        var root = new XElement("command", new XAttribute("id", command.Definition.Name), new XAttribute("name", command.Definition.Name), new XAttribute("hidden", command.IsHidden ? 1 : 0),
            usages, new XElement("description", command.Description.Replace("\n", "\n ", StringComparison.Ordinal)));
        foreach (var usage in shortForm ? command.Aliases : new[] { Synopsis(command, false) }.Concat(command.Aliases).Concat(command.Usages)) usages.Add(new XElement("usage", usage));
        if (shortForm) return root;
        root.Add(new XElement("help", ProcessedHelp(command).Replace("\n", "\n ", StringComparison.Ordinal)));
        var arguments = new XElement("arguments");
        foreach (var argument in command.Definition.Arguments)
            arguments.Add(new XElement("argument", new XAttribute("name", argument.Name), new XAttribute("is_required", argument.IsRequired ? 1 : 0), new XAttribute("is_array", argument.IsArray ? 1 : 0),
                new XElement("description", argument.Description), XmlDefaults(argument.DefaultValue)));
        root.Add(arguments);
        var options = new XElement("options");
        foreach (var option in DescriptorOptions(command, showHidden))
        {
            var element = new XElement("option", new XAttribute("name", "--" + option.Name), new XAttribute("shortcut", option.Shortcut is null ? "" : "-" + option.Shortcut.Split('|')[0]));
            if (option.Shortcut?.Contains('|', StringComparison.Ordinal) == true) element.Add(new XAttribute("shortcuts", "-" + option.Shortcut.Replace("|", "|-", StringComparison.Ordinal)));
            Attributes(element, option.AcceptsValue, option.IsValueRequired, option.IsArray, option.IsHidden);
            element.Add(new XElement("description", option.Description));
            if (option.AcceptsValue) element.Add(XmlDefaults(option.DefaultValue));
            options.Add(element);
            if (option.IsNegatable)
            {
                element = new XElement("option", new XAttribute("name", "--no-" + option.Name), new XAttribute("shortcut", ""));
                Attributes(element, false, false, false, option.IsHidden);
                element.Add(new XElement("description", "Negate the \"--" + option.Name + "\" option"));
                options.Add(element);
            }
        }
        root.Add(options);
        return root;

        static void Attributes(XElement element, bool accepts, bool required, bool multiple, bool hidden) => element.Add(
            new XAttribute("accept_value", accepts ? 1 : 0), new XAttribute("is_value_required", required ? 1 : 0), new XAttribute("is_multiple", multiple ? 1 : 0), new XAttribute("is_deprecated", 0), new XAttribute("is_hidden", hidden ? 1 : 0));
    }

    private static XElement XmlDefaults(object? value)
    {
        var defaults = new XElement("defaults");
        if (value is null) return defaults;
        if (Arr.Accessible(value))
            foreach (var pair in Arr.Entries(value)) defaults.Add(new XElement("default", Convert.ToString(pair.Value, CultureInfo.InvariantCulture) ?? ""));
        else defaults.Add(new XElement("default", value is bool boolean ? boolean ? "true" : "false" : Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""));
        return defaults;
    }
}
