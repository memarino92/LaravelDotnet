using System.Globalization;
using Microsoft.Extensions.Hosting;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>A selected dictionary entry, retaining its CLR key type and display label.</summary>
public readonly record struct ConsoleSelection<TKey>(TKey Key, string Label) where TKey : notnull
{
    /// <summary>The answer's position before optional None entries were removed.</summary>
    public int SelectionIndex { get; init; }
}

public partial class Command
{
    protected virtual bool IsTestingPromptEnvironment => Services?.GetService(typeof(IHostEnvironment)) is IHostEnvironment environment && environment.IsEnvironment("Testing");
    public async ValueTask<string> SelectAsync(string question, IReadOnlyList<string> options, string? fallback = null, int? attempts = null, CancellationToken cancellationToken = default)
    {
        var result = await ReadSelectionsAsync(question, ListSelections(options), fallback, false, true, true, attempts, cancellationToken).ConfigureAwait(false);
        return result is null ? throw MissingSelection(false) : result[0].Key;
    }
    public async ValueTask<ConsoleSelection<TKey>> SelectAsync<TKey>(string question, IReadOnlyDictionary<TKey, string> options, int? attempts = null, CancellationToken cancellationToken = default) where TKey : notnull
    {
        var result = await ReadSelectionsAsync(question, MapSelections(options), null, false, true, false, attempts, cancellationToken).ConfigureAwait(false);
        return result is null ? throw MissingSelection(false) : result[0];
    }
    public async ValueTask<ConsoleSelection<TKey>> SelectAsync<TKey>(string question, IReadOnlyDictionary<TKey, string> options, TKey fallback, int? attempts = null, CancellationToken cancellationToken = default) where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(fallback);
        var result = await ReadSelectionsAsync(question, MapSelections(options), KeyText(fallback), false, true, false, attempts, cancellationToken).ConfigureAwait(false);
        return result is null ? throw MissingSelection(false) : result[0];
    }
    public async ValueTask<IReadOnlyList<string>> MultiSelectAsync(string question, IReadOnlyList<string> options, IReadOnlyList<string>? fallback = null, bool required = false, int? attempts = null, CancellationToken cancellationToken = default)
    {
        var result = await ReadSelectionsAsync(question, ListSelections(options), Defaults(fallback), true, required, true, attempts, cancellationToken).ConfigureAwait(false);
        return result is null ? throw MissingSelection(true) : result.Select(entry => entry.Key).ToArray();
    }
    public async ValueTask<IReadOnlyList<ConsoleSelection<TKey>>> MultiSelectAsync<TKey>(string question, IReadOnlyDictionary<TKey, string> options, IReadOnlyList<TKey>? fallback = null, bool required = false, int? attempts = null, CancellationToken cancellationToken = default) where TKey : notnull =>
        await ReadSelectionsAsync(question, MapSelections(options), Defaults(fallback), true, required, false, attempts, cancellationToken).ConfigureAwait(false) ?? throw MissingSelection(true);

    private static InvalidOperationException MissingSelection(bool multiple) => new(multiple
        ? "Laravel\\Prompts\\multiselect(): Return value must be of type array, null returned"
        : "Laravel\\Prompts\\select(): Return value must be of type string|int, null returned");

    private sealed record SelectionEntry<TKey>(TKey Key, string Text, string Label, bool None = false) where TKey : notnull;
    private static string KeyText<TKey>(TKey key) => Convert.ToString(key, CultureInfo.InvariantCulture) ?? "";
    private static string? Defaults<TKey>(IReadOnlyList<TKey>? values) => values is { Count: > 0 } ? string.Join(',', values.Select(KeyText)) : null;
    private static SelectionEntry<string>[] ListSelections(IReadOnlyList<string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.Select((label, index) => new SelectionEntry<string>(label ?? throw new ArgumentException("Option labels cannot be null.", nameof(options)), index.ToString(CultureInfo.InvariantCulture), label)).ToArray();
    }
    private static SelectionEntry<TKey>[] MapSelections<TKey>(IReadOnlyDictionary<TKey, string> options) where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.Select(pair => new SelectionEntry<TKey>(pair.Key, KeyText(pair.Key), pair.Value ?? throw new ArgumentException("Option labels cannot be null.", nameof(options)))).ToArray();
    }
    private async ValueTask<IReadOnlyList<ConsoleSelection<TKey>>?> ReadSelectionsAsync<TKey>(string question, SelectionEntry<TKey>[] entries, string? fallback, bool multiple, bool required, bool list, int? attempts, CancellationToken cancellationToken) where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(question);
        if (multiple && !required && !IsTestingPromptEnvironment)
        {
            var none = new SelectionEntry<TKey>(default!, list ? "0" : "", "None", true);
            entries = [none, .. entries.Where(entry => list || entry.Text != "").Select((entry, index) => list ? entry with { Text = (index + 1).ToString(CultureInfo.InvariantCulture) } : entry)];
            fallback ??= "None";
        }
        if (entries.Length == 0) throw new InvalidOperationException("Choice question must have at least 1 choice available.");
        if (attempts is <= 0) throw new ArgumentException("Maximum number of attempts must be a positive value.");
        if (!cancellationToken.CanBeCanceled) cancellationToken = invocationToken;
        cancellationToken.ThrowIfCancellationRequested();
        if (!input.IsInteractive)
        {
            if (fallback is not null) return SelectEntries(entries, fallback, multiple, required, list);
            // Laravel's associative multi-select fallback maps the underlying null answer.
            if (multiple && !list) throw new InvalidOperationException("array_map(): Argument #2 ($array) must be of type array, null given");
            if (multiple && !required) throw new InvalidOperationException("array_filter(): Argument #1 ($array) must be of type array, null given");
            return null;
        }
        ArgumentException? lastFailure = null;
        var remaining = attempts;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Output.WriteLine(question);
            foreach (var entry in entries) Output.WriteLine($" [{entry.Text}] {entry.Label}");
            Output.Write(" > ");
            var answer = await Reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (answer is null)
            {
                if (lastFailure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(lastFailure);
                input.IsInteractive = false;
                if (fallback is null) throw new InvalidOperationException("Aborted.");
                return SelectEntries(entries, fallback, multiple, required, list);
            }
            answer = answer?.Trim(' ', '\t', '\n', '\r', '\0', '\v');
            if (string.IsNullOrEmpty(answer)) answer = fallback ?? "";
            try { return SelectEntries(entries, answer, multiple, required, list); }
            catch (ArgumentException error)
            {
                lastFailure = error;
                if (remaining is not null && --remaining <= 0) throw;
                Output.WriteLine(error.Message);
            }
        }
    }
    private static IReadOnlyList<ConsoleSelection<TKey>> SelectEntries<TKey>(SelectionEntry<TKey>[] entries, string answer, bool multiple, bool required, bool list) where TKey : notnull
    {
        var parts = multiple ? answer.Split(',') : [answer];
        if (multiple && parts.Any(part => part.Length == 0)) throw new ArgumentException($"Value \"{answer}\" is invalid");
        var result = new List<ConsoleSelection<TKey>>();
        for (var index = 0; index < parts.Length; index++)
        {
            var value = parts[index].Trim(' ', '\t', '\n', '\r', '\0', '\v');
            var labels = entries.Where(entry => entry.Label == value).ToArray();
            if (labels.Length > 1) throw new ArgumentException($"The provided answer is ambiguous. Value should be one of \"{string.Join("\" or \"", labels.Select(entry => entry.Text))}\".");
            var selected = labels.Length == 1 ? labels[0] : entries.FirstOrDefault(entry => entry.Text == value);
            if (selected is null) throw new ArgumentException($"Value \"{value}\" is invalid");
            if (multiple && !required && (selected.None || list && selected.Label == "None" || !list && selected.Text == "")) continue;
            result.Add(new(selected.Key, selected.Label) { SelectionIndex = index });
        }
        return result.AsReadOnly();
    }
}
