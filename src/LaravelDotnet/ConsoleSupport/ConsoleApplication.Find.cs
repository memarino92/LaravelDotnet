using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleApplication
{
    public int TerminalWidth { get; set; } = 80;

    /// <summary>Resolves exact names/aliases or unambiguous namespace-segment abbreviations.</summary>
    public IConsoleCommand Find(string name)
    {
        ObjectDisposedException.ThrowIf(disposed, this); ArgumentNullException.ThrowIfNull(name);
        if (Has(name)) return Get(name);
        var names = registrations.Keys.ToArray();
        var expression = "^" + string.Join("[^:]*:", name.Split(':').Select(Regex.Escape)) + "[^:]*";
        bool Match(string candidate, bool insensitive = false, bool entire = false) => Regex.IsMatch(insensitive ? LowerAscii(candidate) : candidate,
            (insensitive ? LowerAscii(expression) : expression) + (entire ? "$" : ""), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        var matches = names.Where(candidate => Match(candidate)).ToArray();
        if (matches.Length == 0) matches = names.Where(candidate => Match(candidate, true)).ToArray();
        if (!matches.Any(candidate => Match(candidate, true, true)))
        {
            var separator = name.LastIndexOf(':'); if (separator >= 0) DescribeRegistry(name[..separator], false);
            var alternatives = FindAlternatives(name, names).Where(candidate => !Get(candidate).IsHidden).ToArray();
            var message = $"Command \"{name}\" is not defined.";
            if (alternatives.Length > 0) message += "\n\nDid you mean " + (alternatives.Length == 1 ? "this" : "one of these") + "?\n    " + string.Join("\n    ", alternatives);
            throw new CommandNotFoundException(message, alternatives);
        }
        matches = matches.Order(StringComparer.Ordinal).ToArray();
        if (matches.Length > 1) matches = matches.Where(candidate => Get(candidate).Definition.Name == candidate || !matches.Contains(Get(candidate).Definition.Name, StringComparer.Ordinal)).Distinct(StringComparer.Ordinal).ToArray();
        if (matches.Select(candidate => Get(candidate).Definition.Name).Distinct(StringComparer.Ordinal).Count() == 1) matches = [Get(matches[0]).Definition.Name];
        if (matches.Length > 1)
        {
            var width = matches.Select(candidate => UnicodeTextWidth.Measure(candidate)).Max();
            var descriptions = new List<string>(); var visible = new List<string>();
            foreach (var candidate in matches)
            {
                var command = Get(candidate); if (command.IsHidden) continue;
                var description = candidate + new string(' ', checked((int)(width - UnicodeTextWidth.Measure(candidate)))) + " " + command.Description;
                var available = Math.Max(0, TerminalWidth - 10);
                descriptions.Add(UnicodeTextWidth.Measure(description) > available ? UnicodeTextWidth.Prefix(description, Math.Max(0, available - 3)) + "..." : description);
                visible.Add(candidate);
            }
            matches = visible.ToArray();
            if (matches.Length > 1) throw new CommandNotFoundException($"Command \"{name}\" is ambiguous.\nDid you mean one of these?\n    " + string.Join("\n    ", descriptions), matches);
        }
        if (matches.Length == 0 || Get(matches[0]).IsHidden) throw new CommandNotFoundException(name);
        return Get(matches[0]);
    }
    private static string LowerAscii(string value) => new(value.Select(character => character is >= 'A' and <= 'Z' ? (char)(character + 32) : character).ToArray());

    private IConsoleCommand HelpTarget(string name, IReadOnlyList<string> remaining)
    {
        bool Namespace(string path) => registrations.Keys.Where(candidate => candidate.StartsWith(path + ":", StringComparison.Ordinal)).Any(candidate => !Get(candidate).IsHidden);
        foreach (var token in remaining)
        {
            var child = (Has(name) ? Get(name).Definition.Name : name) + ":" + token;
            if (!Has(child) && !Namespace(child)) break;
            name = child;
        }
        return !Has(name) && Namespace(name) ? new NamespaceCommand(this, name) : Find(name);
    }
    private sealed class NamespaceCommand(ConsoleApplication application, string name) : IConsoleCommand
    {
        public CommandSignatureDefinition Definition { get; } = new(name, [], []);
        public ValueTask<int> ExecuteAsync(CommandInput input, CommandRunner runner, TextWriter output, TextReader reader, CancellationToken cancellationToken)
        { OutputStyle.Raw(output).Write(application.DescribeList("txt", name, false, false)); return ValueTask.FromResult(1); }
    }
}
