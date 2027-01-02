using System.Globalization;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public partial class Command
{
    public async ValueTask<string?> ChoiceAsync(string question, IReadOnlyList<string> choices, string? fallback = null, int? attempts = null, CancellationToken cancellationToken = default)
    {
        var answers = await ReadChoicesAsync(question, choices, fallback, attempts, false, cancellationToken).ConfigureAwait(false);
        return answers is null ? null : answers[0];
    }

    public ValueTask<IReadOnlyList<string>?> ChoicesAsync(string question, IReadOnlyList<string> choices, string? fallback = null, int? attempts = null, CancellationToken cancellationToken = default) =>
        ReadChoicesAsync(question, choices, fallback, attempts, true, cancellationToken);

    private async ValueTask<IReadOnlyList<string>?> ReadChoicesAsync(string question, IReadOnlyList<string> choices, string? fallback, int? attempts, bool multiple, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(choices);
        if (!cancellationToken.CanBeCanceled) cancellationToken = invocationToken;
        if (choices.Count == 0) throw new InvalidOperationException("Choice question must have at least 1 choice available.");
        if (attempts is <= 0) throw new ArgumentException("Maximum number of attempts must be a positive value.");
        var values = choices.ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        if (!input.IsInteractive) return fallback is null ? null : ValidateChoices(values, fallback, multiple);
        var remaining = attempts;
        ArgumentException? lastFailure = null;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Output.WriteLine(question);
            for (var index = 0; index < values.Length; index++) Output.WriteLine($" [{index.ToString(CultureInfo.InvariantCulture)}] {values[index]}");
            Output.Write(" > ");
            var answer = await Reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (answer is null)
            {
                if (lastFailure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(lastFailure);
                input.IsInteractive = false;
                if (fallback is null) throw new InvalidOperationException("Aborted.");
                return ValidateChoices(values, fallback, multiple);
            }
            answer = answer?.Trim(' ', '\t', '\n', '\r', '\0', '\v');
            if (string.IsNullOrEmpty(answer)) answer = fallback ?? "";
            try { return ValidateChoices(values, answer, multiple); }
            catch (ArgumentException error)
            {
                lastFailure = error;
                if (remaining is not null && --remaining <= 0) throw;
                Output.WriteLine(error.Message);
            }
        }
    }

    internal static IReadOnlyList<string> ValidateChoices(IReadOnlyList<string> choices, string answer, bool multiple)
    {
        var selected = multiple ? answer.Split(',') : [answer];
        if (multiple && selected.Any(value => value.Length == 0)) throw new ArgumentException($"Value \"{answer}\" is invalid");
        var result = new List<string>();
        foreach (var raw in selected)
        {
            var value = raw.Trim(' ', '\t', '\n', '\r', '\0', '\v');
            var matches = choices.Select((choice, index) => (choice, index)).Where(pair => pair.choice == value).Select(pair => pair.index).ToArray();
            if (matches.Length > 1) throw new ArgumentException($"The provided answer is ambiguous. Value should be one of \"{string.Join("\" or \"", matches)}\".");
            if (matches.Length == 1) result.Add(choices[matches[0]]);
            else if (Arr.TryNumericKey(value, out var index) && index >= 0 && index < choices.Count) result.Add(choices[(int)index]);
            else throw new ArgumentException($"Value \"{value}\" is invalid");
        }
        return result.AsReadOnly();
    }
}
