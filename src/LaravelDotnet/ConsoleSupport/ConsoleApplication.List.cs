using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleApplication
{
    private sealed record NamespaceDescription(string Id, string[] Commands);
    private sealed record ApplicationDescription(Dictionary<string, IConsoleCommand> Commands, NamespaceDescription[] Namespaces, Dictionary<string, IConsoleCommand> All);

    private ApplicationDescription DescribeRegistry(string? requestedNamespace, bool showHidden)
    {
        var all = All();
        if (Arr.Truthy(requestedNamespace))
        {
            var namespaces = all.Where(pair => !pair.Value.IsHidden).SelectMany(pair => NamespacePrefixes(pair.Key)).Distinct(StringComparer.Ordinal).ToArray();
            var expression = "^" + string.Join("[^:]*:", requestedNamespace!.Split(':').Select(Regex.Escape)) + "[^:]*";
            var matches = namespaces.Where(value => Regex.IsMatch(value, expression, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))).ToArray();
            if (matches.Length == 0)
            {
                var alternatives = FindAlternatives(requestedNamespace!, namespaces);
                var message = $"There are no commands defined in the \"{requestedNamespace}\" namespace.";
                if (alternatives.Length > 0) message += (alternatives.Length == 1 ? "\n\nDid you mean this?\n    " : "\n\nDid you mean one of these?\n    ") + string.Join("\n    ", alternatives);
                throw new NamespaceNotFoundException(message, alternatives);
            }
            var resolved = matches.Contains(requestedNamespace, StringComparer.Ordinal) ? requestedNamespace : matches.Length == 1 ? matches[0] : throw new NamespaceNotFoundException($"The namespace \"{requestedNamespace}\" is ambiguous.\nDid you mean one of these?\n" + string.Join("\n", matches.Order(StringComparer.Ordinal).Select(value => "    " + value)) + ".", matches.Order(StringComparer.Ordinal).ToArray());
            all = all.Where(pair => pair.Key.StartsWith(resolved + ":", StringComparison.Ordinal)).ToDictionary(StringComparer.Ordinal);
        }
        var groups = all.GroupBy(pair => pair.Key.Contains(':', StringComparison.Ordinal) ? pair.Key.Split(':')[0] : "_global")
            .OrderBy(group => group.Key == "_global" ? 0 : 1).ThenBy(group => group.Key, StringComparer.Ordinal);
        var commands = new Dictionary<string, IConsoleCommand>(StringComparer.Ordinal); var descriptions = new List<NamespaceDescription>();
        foreach (var group in groups)
        {
            var names = new List<string>();
            foreach (var pair in group.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (!showHidden && pair.Value.IsHidden) continue;
                names.Add(pair.Key);
                if (pair.Key == pair.Value.Definition.Name) commands[pair.Key] = pair.Value;
            }
            descriptions.Add(new(group.Key, names.ToArray()));
        }
        return new(commands, descriptions.ToArray(), all);
    }
    private static IEnumerable<string> NamespacePrefixes(string name)
    {
        for (var index = name.IndexOf(':'); index >= 0; index = name.IndexOf(':', index + 1)) yield return name[..index];
    }

    private static string[] FindAlternatives(string name, string[] collection)
    {
        var alternatives = new Dictionary<string, int>(StringComparer.Ordinal); var segments = name.Split(':');
        for (var index = 0; index < segments.Length; index++)
            foreach (var candidate in collection)
            {
                var parts = candidate.Split(':'); var exists = alternatives.TryGetValue(candidate, out var previous);
                if (index >= parts.Length) { if (exists) alternatives[candidate] = previous + 1000; continue; }
                var distance = ByteDistance(segments[index], parts[index]);
                if (distance <= Encoding.UTF8.GetByteCount(segments[index]) / 3d || segments[index].Length > 0 && parts[index].Contains(segments[index], StringComparison.Ordinal)) alternatives[candidate] = (exists ? previous : 0) + distance;
                else if (exists) alternatives[candidate] = previous + 1000;
            }
        foreach (var candidate in collection)
        {
            var distance = ByteDistance(name, candidate);
            if (distance <= Encoding.UTF8.GetByteCount(name) / 3d || candidate.Contains(name, StringComparison.Ordinal)) alternatives[candidate] = alternatives.TryGetValue(candidate, out var previous) ? previous - distance : distance;
        }
        return alternatives.Where(pair => pair.Value < 2000).Select(pair => pair.Key).OrderBy(value => value, CollectionOrdering.ComparerFor(CollectionSortMode.NaturalIgnoreCase)).ToArray();
    }
    private static int ByteDistance(string left, string right)
    {
        var first = Encoding.UTF8.GetBytes(left); var second = Encoding.UTF8.GetBytes(right);
        var previous = Enumerable.Range(0, second.Length + 1).ToArray(); var next = new int[previous.Length];
        for (var index = 0; index < first.Length; index++)
        {
            next[0] = index + 1;
            for (var column = 0; column < second.Length; column++) next[column + 1] = Math.Min(Math.Min(next[column] + 1, previous[column + 1] + 1), previous[column] + (first[index] == second[column] ? 0 : 1));
            (previous, next) = (next, previous);
        }
        return previous[^1];
    }

    private string DescribeList(string format, string? requestedNamespace, bool raw, bool shortForm)
    {
        var description = DescribeRegistry(requestedNamespace, format is "json" or "xml");
        var commands = description.Commands; var namespaces = description.Namespaces;
        if (format == "rst") return DescribeRstList(description, shortForm);
        if (format == "json")
        {
            var data = new Dictionary<string, object?> { ["application"] = new { name = Name, version = Version }, ["commands"] = commands.Values.Select(command => CommandData(command, false, shortForm)).ToArray() };
            if (Arr.Truthy(requestedNamespace)) data["namespace"] = requestedNamespace;
            else data["namespaces"] = namespaces.Select(value => new { id = value.Id, commands = value.Commands }).ToArray();
            return PhpJson(data);
        }
        if (format == "xml")
        {
            var commandNodes = new XElement("commands");
            if (Arr.Truthy(requestedNamespace)) commandNodes.Add(new XAttribute("namespace", requestedNamespace!));
            foreach (var command in commands.Values) commandNodes.Add(CommandXml(command, false, shortForm));
            var root = new XElement("symfony", new XAttribute("name", Name), new XAttribute("version", Version), commandNodes);
            if (!Arr.Truthy(requestedNamespace)) root.Add(new XElement("namespaces", namespaces.Select(value => new XElement("namespace", new XAttribute("id", value.Id), value.Commands.Select(name => new XElement("command", name))))));
            return XmlDocument(root);
        }
        var text = new StringBuilder();
        if (format == "md")
        {
            var title = Name + " " + Version;
            text.Append(title).Append('\n').Append('=', checked((int)UnicodeTextWidth.Measure(title)));
            foreach (var space in namespaces)
            {
                if (space.Id != "_global") text.Append("\n\n**").Append(space.Id).Append(":**");
                text.Append("\n\n").AppendJoin('\n', space.Commands.Select(name => "* [`" + name + "`](#" + description.All[name].Definition.Name.Replace(":", "", StringComparison.Ordinal) + ")"));
            }
            foreach (var command in commands.Values) text.Append("\n\n").Append(DescribeMarkdown(command, false, shortForm));
            return PlainMarkdown(text.ToString());
        }
        if (format != "txt") throw new ArgumentException($"Unsupported format \"{format}\".");
        if (raw)
        {
            var rawWidth = commands.Values.SelectMany(command => command.Aliases.Prepend(command.Definition.Name)).Select(name => checked((int)UnicodeTextWidth.Measure(name))).DefaultIfEmpty(-2).Max() + 2;
            foreach (var command in commands.Values) text.Append(command.Definition.Name).Append(' ', Math.Max(0, rawWidth - Encoding.UTF8.GetByteCount(command.Definition.Name)) + 1).Append(command.Description).Append('\n');
            return new Stringable(text.ToString()).StripTags().ToString();
        }
        text.Append(Name).Append(' ').Append(Version).Append("\n\nUsage:\n  command [options] [arguments]\n\n");
        var globalHelp = DescribeText(new GlobalOptionsCommand(Definition), false, false);
        text.Append(globalHelp.AsSpan(globalHelp.IndexOf("Options:\n", StringComparison.Ordinal))).Append('\n');
        if (!Arr.Truthy(requestedNamespace))
            commands = commands.Where(pair => !NamespacePrefixes(pair.Key).Any(commands.ContainsKey)).ToDictionary(StringComparer.Ordinal);
        else if (namespaces.Length > 0)
            foreach (var name in namespaces[0].Commands) commands[name] = description.All[name];
        var visible = namespaces.SelectMany(space => space.Commands).Where(commands.ContainsKey).ToArray();
        var width = visible.Select(name => checked((int)UnicodeTextWidth.Measure(name))).DefaultIfEmpty(-2).Max() + 2;
        text.Append(Arr.Truthy(requestedNamespace) ? "Available commands for the \"" + requestedNamespace + "\" namespace:" : "Available commands:");
        foreach (var space in namespaces)
        {
            var names = space.Commands.Where(commands.ContainsKey).ToArray(); if (names.Length == 0) continue;
            if (!Arr.Truthy(requestedNamespace) && space.Id != "_global") text.Append("\n ").Append(space.Id);
            foreach (var name in names)
            {
                var command = commands[name]; var aliases = name == command.Definition.Name && command.Aliases.Count > 0 ? "[" + string.Join('|', command.Aliases) + "] " : "";
                text.Append("\n  ").Append(name).Append(' ', width - checked((int)UnicodeTextWidth.Measure(name)))
                    .Append(aliases).Append(command.Description.Replace("\n", "\n" + new string(' ', width + 2), StringComparison.Ordinal));
            }
        }
        return PlainMarkdown(text.Append('\n').ToString());
    }

    private sealed class GlobalOptionsCommand(CommandSignatureDefinition definition) : IConsoleCommand
    {
        public CommandSignatureDefinition Definition { get; } = new("", [], definition.Options);
        public ValueTask<int> ExecuteAsync(CommandInput input, CommandRunner runner, TextWriter output, TextReader reader, CancellationToken cancellationToken) => ValueTask.FromResult(0);
    }
}
