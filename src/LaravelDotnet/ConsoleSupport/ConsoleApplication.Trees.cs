using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleApplication
{
    private CommandChain? commandChain;
    public CommandChain? CommandChain => commandChain;
    private sealed record TreeResolution(IConsoleCommand Command, string[] Tokens, List<CommandChainLevel> Ancestors);
    private string[] TreeDescendants(string path)
    {
        var prefix = path + ":";
        return registrations.Where(pair => pair.Key.StartsWith(prefix, StringComparison.Ordinal) && pair.Key != prefix && pair.Value.Existing?.Definition.Name != path).Select(pair => pair.Key).ToArray();
    }
    private TreeResolution? ResolveTree(IConsoleCommand command, string selectedName, IReadOnlyList<string>? rawTokens, IReadOnlyDictionary<string, object?>? parameters, bool interactive)
    {
        var path = command.Definition.Name;
        if (path.Length == 0 || TreeDescendants(path).Length == 0) return null;
        var tokens = rawTokens?.ToArray(); IConsoleCommand? node = command;
        var root = true; var applicationOptions = new List<string>(); var levels = new List<CommandChainLevel>();
        while (true)
        {
            var definition = new CommandSignatureDefinition("", root ? Definition.Arguments : [], (node?.Definition.Options ?? []).Concat(Definition.Options));
            CommandInputBinder.Bind(definition, [], false);
            CommandInput level;
            try
            {
                level = tokens is null ? CommandInputBinder.BindValues(definition, PrepareValues(selectedName, parameters!), false, ignoreExtraArguments: true)
                    : CommandInputBinder.Bind(definition, tokens, false, ignoreExtraArguments: true);
            }
            catch (CommandInputException failure) when (failure.Error != CommandInputError.InvalidDefinition) { break; }
            if (tokens is null) level.IsInteractive = interactive;
            var unparsed = level.UnparsedTokens.ToArray();
            var consumed = tokens is null ? [] : tokens.Take(tokens.Length - unparsed.Length).ToArray();
            if (unparsed.Length == 0 || consumed.LastOrDefault() == "--" || unparsed[0] == "--") break;
            var segment = unparsed[0]; var childPath = path + ":" + segment; var rest = unparsed[1..];
            var registered = Has(childPath) && Get(childPath).Definition.Name != path;
            if (!registered && TreeDescendants(childPath).Length == 0)
            {
                if ((node?.Definition.Arguments.Count ?? 0) == 0 && node is not DefaultCommand { IsHelp: true }) throw UnknownTreeSegment(segment, path);
                break;
            }
            applicationOptions.AddRange(ApplicationOptionTokens(level, consumed));
            if (node is not null) levels.Add(new(node, level));
            if (registered)
            {
                node = Get(childPath); var canonical = node.Definition.Name;
                if (TreeDescendants(canonical).Length > 0 || TreeDescendants(childPath).Length == 0) childPath = canonical;
            }
            else node = null;
            path = childPath; tokens = rest; root = false;
            if (registered && TreeDescendants(childPath).Length == 0) break;
        }
        if (root) return null;
        var leaf = Has(path) ? Get(path) : new NamespaceCommand(this, path);
        return new(leaf, new[] { path }.Concat(applicationOptions).Concat(tokens ?? []).ToArray(), levels);
    }
    private IEnumerable<string> ApplicationOptionTokens(CommandInput input, string[] consumed)
    {
        foreach (var option in Definition.Options)
        {
            input.TryOption(option.Name, out var value);
            if (Arr.ValuesEqual(value, option.DefaultValue, strict: true)) continue;
            if (!option.AcceptsValue)
            {
                var supplied = (option.Shortcut?.Split('|').Select(shortcut => "-" + shortcut) ?? []).Prepend("--" + option.Name).ToArray();
                yield return Arr.Truthy(value) ? consumed.FirstOrDefault(token => supplied.Contains(token, StringComparer.Ordinal)) ?? "--" + option.Name : "--no-" + option.Name;
            }
            else if (value is null) yield return "--" + option.Name;
            else foreach (var item in Arr.Accessible(value) ? Arr.Entries(value).Select(pair => pair.Value) : new[] { value }) yield return "--" + option.Name + "=" + (DataString.Read(item, strict: false) ?? "");
        }
    }
    private CommandNotFoundException UnknownTreeSegment(string segment, string path)
    {
        var children = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in TreeDescendants(path))
        {
            if (Get(name).IsHidden) continue;
            var child = name[(path.Length + 1)..].Split(':')[0]; children[child] = path + ":" + child;
        }
        var alternatives = FindAlternatives(segment, children.Keys.ToArray());
        var selected = children.Where(pair => alternatives.Contains(pair.Key, StringComparer.Ordinal)).Select(pair => pair.Value).ToArray();
        var message = $"There is no command \"{segment}\" under \"{path.Replace(':', ' ')}\".";
        if (selected.Length > 0) message += "\n\nDid you mean one of these?\n    " + string.Join("\n    ", selected);
        return new CommandNotFoundException(message, selected);
    }
}
