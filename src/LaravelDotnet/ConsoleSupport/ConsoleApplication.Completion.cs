using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleApplication
{
    private int RunCompletion(CommandInput request, TextWriter output, CancellationToken cancellationToken)
    {
        object? Option(string name) { request.TryOption(name, out var value); return value; }
        var version = Arr.Truthy(Option("symfony")) ? "1" : DataString.Read(Option("api-version"), strict: false);
        var debug = (Environment.GetEnvironmentVariable("SYMFONY_COMPLETION_DEBUG") ?? "").ToLowerInvariant() is "1" or "true" or "on" or "yes";
        void Log(string value) { if (debug) File.AppendAllText(Path.Combine(Path.GetTempPath(), "sf_" + Path.GetFileName(CompletionExecutable) + ".log"), value + Environment.NewLine); }
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Arr.Truthy(version) && !CompletionVersionAtLeast(version!, 1))
            {
                var message = $"Completion script version is not supported (\"{version}\" given, \">=1\" required).";
                Log(message); output.Write(message + " Install the Symfony completion script again by using the \"completion\" command.\n"); return 126;
            }
            var shell = DataString.Read(Option("shell"), strict: false);
            if (!Arr.Truthy(shell)) throw new InvalidOperationException("The \"--shell\" option must be set.");
            if (shell is not ("bash" or "fish" or "zsh")) throw new InvalidOperationException($"Shell completion is not supported for your shell: \"{shell}\" (supported: \"bash\", \"fish\", \"zsh\").");
            var current = DataString.Read(Option("current"), strict: false) ?? "";
            if (!Arr.Truthy(current) || !current.All(char.IsAsciiDigit)) throw new InvalidOperationException("The \"--current\" option must be set and it must be an integer.");
            var index = int.Parse(current, CultureInfo.InvariantCulture);
            var words = Arr.Accessible(Option("input")) ? Arr.Entries(Option("input")!).Select(pair => DataString.Read(pair.Value, strict: false) ?? "").ToArray() : [];
            var input = CompletionInput.FromTokens(words, index).Bind(Definition);
            var suggestions = new CompletionSuggestions();
            Log("Input: " + input);
            var command = FindCompletionCommand(input.FirstArgument);
            var path = command?.Definition.Name ?? input.FirstArgument;
            var treeSuggested = false;
            if (!string.IsNullOrEmpty(path))
            {
                var tree = CompleteCommandTree(command, path, words, index, suggestions);
                treeSuggested = tree.Suggested;
                if (tree.Input is not null) { command = tree.Command; input = tree.Input; }
            }
            if (command is not null && !treeSuggested) input.Bind(CombinedDefinition(command));
            if (!treeSuggested)
            {
                if (command is null) CompleteApplication(input, suggestions);
                else if (input.MustSuggestArgumentValuesFor("command"))
                {
                    var names = command.Aliases.Prepend(command.Definition.Name).Where(Arr.Truthy).ToArray();
                    var matched = names.FirstOrDefault(name => name.StartsWith(input.Value, StringComparison.Ordinal));
                    suggestions.SuggestValues(matched is null ? names : [matched]);
                }
                else if (input.Type == CompletionType.OptionName) suggestions.SuggestOptions(CombinedDefinition(command).Options);
                else command.Complete(input, suggestions);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (suggestions.PathSuggestion is not null && Arr.Truthy(version) && CompletionVersionAtLeast(version!, 2)) output.Write(":" + suggestions.PathSuggestion + "\n");
            var formatted = suggestions.Format(shell); Log("Suggestions:\n" + formatted); output.Write(PlainMarkdown(formatted));
            return 0;
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            Log("Error!\n" + failure);
            if (DataNumber.Integer(Option("verbose"), 0, strict: false) >= 3) throw;
            return 2;
        }
    }

    private void CompleteApplication(CompletionInput input, CompletionSuggestions suggestions)
    {
        if (input.MustSuggestArgumentValuesFor("command"))
        {
            foreach (var pair in All())
            {
                var command = pair.Value; if (command.IsHidden || pair.Key != command.Definition.Name) continue;
                suggestions.SuggestValue(command.Definition.Name, command.Description);
                foreach (var alias in command.Aliases) suggestions.SuggestValue(alias, command.Description);
            }
        }
        else if (input.Type == CompletionType.OptionName) suggestions.SuggestOptions(Definition.Options);
        else CommandCompletion.Complete(Definition, input, suggestions);
    }

    private IConsoleCommand? FindCompletionCommand(string? name)
    {
        if (name is null) return null;
        if (Has(name)) return Get(name);
        var all = All(); var expression = "^" + string.Join("[^:]*:", name.Split(':').Select(Regex.Escape)) + "[^:]*";
        var matches = all.Keys.Where(key => Regex.IsMatch(key, expression, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))).ToArray();
        if (matches.Length == 0) matches = all.Keys.Where(key => Regex.IsMatch(key, expression, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1))).ToArray();
        if (!matches.Any(key => Regex.IsMatch(key, expression + "$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))) return null;
        matches = matches.Order(StringComparer.Ordinal).ToArray();
        if (matches.Length > 1) matches = matches.Where(key => all[key].Definition.Name == key || !matches.Contains(all[key].Definition.Name, StringComparer.Ordinal)).Distinct(StringComparer.Ordinal).ToArray();
        if (matches.Select(key => all[key].Definition.Name).Distinct(StringComparer.Ordinal).Count() == 1) matches = [all[matches[0]].Definition.Name];
        if (matches.Length > 1) matches = matches.Where(key => !all[key].IsHidden).ToArray();
        return matches.Length == 1 && !all[matches[0]].IsHidden ? all[matches[0]] : null;
    }

    private (bool Suggested, IConsoleCommand? Command, CompletionInput? Input) CompleteCommandTree(IConsoleCommand? command, string path, string[] words, int current, CompletionSuggestions suggestions)
    {
        string[] Descendants(string parent) => registrations.Keys.Where(name => name.StartsWith(parent + ":", StringComparison.Ordinal)).ToArray();
        if (Descendants(path).Length == 0) return default;
        var tokens = words.Skip(1).Take(Math.Max(0, current - 1)).ToArray(); if (tokens.Length == 0) return default;
        var cursorWord = words.ElementAtOrDefault(current) ?? ""; var node = command; var root = true;
        while (true)
        {
            var definition = new CommandSignatureDefinition("", root ? Definition.Arguments : [], (node?.Definition.Options ?? []).Concat(Definition.Options));
            CommandInput level;
            try { level = CommandInputBinder.Bind(definition, tokens, false, ignoreExtraArguments: true); }
            catch (CommandInputException) { return default; }
            var unparsed = level.UnparsedTokens.ToArray(); var consumed = tokens.Take(tokens.Length - unparsed.Length).ToArray();
            if (consumed.LastOrDefault() == "--") return root ? default : node is null ? (true, null, null) : Rebase(node, path, tokens);
            if (unparsed.Length == 0)
            {
                if (cursorWord.StartsWith('-')) { suggestions.SuggestOptions(definition.Options); return (true, null, null); }
                foreach (var segment in Descendants(path).Where(name => !Get(name).IsHidden).Select(name => name[(path.Length + 1)..].Split(':')[0]).Distinct(StringComparer.Ordinal))
                {
                    var child = path + ":" + segment;
                    suggestions.SuggestValue(segment, Has(child) ? Get(child).Description : "");
                }
                if (node?.Definition.Arguments.Count is null or 0) return (true, null, null);
                return root ? default : Rebase(node, path, tokens);
            }
            var childPath = path + ":" + unparsed[0]; unparsed = unparsed[1..];
            var registered = Has(childPath) && Get(childPath).Definition.Name != path;
            if (registered) childPath = Get(childPath).Definition.Name;
            var descendants = Descendants(childPath);
            if (!registered && descendants.Length == 0)
            {
                if (node?.Definition.Arguments.Count is null or 0) return (true, null, null);
                return root ? default : Rebase(node, path, tokens);
            }
            if (registered && descendants.Length == 0) return Rebase(Get(childPath), childPath, unparsed);
            node = registered ? Get(childPath) : null; path = childPath; tokens = unparsed; root = false;
        }
        (bool, IConsoleCommand?, CompletionInput?) Rebase(IConsoleCommand selected, string selectedPath, string[] remaining) =>
            (false, selected, CompletionInput.FromTokens(new[] { words[0], selectedPath }.Concat(remaining).Concat(words.Skip(current)), 2 + remaining.Length));
    }

    private static bool CompletionVersionAtLeast(string text, int minimum)
    {
        static int Rank(string part)
        {
            var forms = new[] { "dev", "alpha", "a", "beta", "b", "RC", "rc", "#N#", "pl", "p" };
            var ranks = new[] { 0, 1, 1, 2, 2, 3, 3, 4, 5, 5 };
            for (var index = 0; index < forms.Length; index++) if (part.StartsWith(forms[index], StringComparison.Ordinal)) return ranks[index];
            return -1;
        }
        var canonical = Regex.Replace(text, @"[-_+]", ".");
        canonical = Regex.Replace(canonical, @"(?<=[0-9])(?=[^0-9.])|(?<=[^0-9.])(?=[0-9])", ".");
        var parts = canonical.Split('.');
        if (parts.Length == 0) return false;
        if (!BigInteger.TryParse(parts[0], out var major)) return Rank(parts[0]) >= 4;
        if (major != minimum) return major > minimum;
        // PHP compares a remaining numeric component above an exhausted version,
        // even when that component is zero ("1.0-dev" is above "1").
        return parts.Length == 1 || BigInteger.TryParse(parts[1], out _) || Rank(parts[1]) >= 4;
    }
}
