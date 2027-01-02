using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public interface IPromptsForMissingInput { }

public partial class Command
{
    /// <summary>Whether any bound option differs strictly from its definition's default, including application options.</summary>
    protected virtual bool DidReceiveOptions(CommandInput? values = null)
    {
        values ??= input;
        var definition = runner is null ? Definition : input.BoundDefinition ?? Definition;
        foreach (var option in definition.Options)
        {
            if (!values.TryOption(option.Name, out var value)) throw new ArgumentException($"The \"{option.Name}\" option does not exist.");
            if (!Arr.ValuesEqual(value, option.DefaultValue, strict: true)) return true;
        }
        return false;
    }

    protected virtual async ValueTask<object?> PromptForMissingArgumentAsync(CommandArgumentDefinition argument, CancellationToken cancellationToken)
    {
        var label = argument.Description.Length > 0 ? argument.Description : "the " + argument.Name;
        if (label[0] is >= 'A' and <= 'Z') label = char.ToLowerInvariant(label[0]) + label[1..];
        while (true)
        {
            var answer = await AskAsync("What is " + label + "?", cancellationToken: cancellationToken).ConfigureAwait(false);
            if (Arr.Truthy(answer)) return answer;
            Output.WriteLine($"The {argument.Name} is required.");
        }
    }
    protected virtual ValueTask AfterPromptingForMissingArgumentsAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    public async ValueTask<string?> AskAsync(string question, string? fallback = null, CancellationToken cancellationToken = default)
    {
        if (!cancellationToken.CanBeCanceled) cancellationToken = invocationToken;
        cancellationToken.ThrowIfCancellationRequested();
        if (!input.IsInteractive) return fallback;
        Output.Write(question + " ");
        var answer = await Reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (answer is null)
        {
            input.IsInteractive = false;
            if (fallback is null) throw new InvalidOperationException("Aborted.");
            return fallback;
        }
        answer = answer?.Trim(' ', '\t', '\n', '\r', '\0', '\v');
        return string.IsNullOrEmpty(answer) ? fallback : answer;
    }

    private async ValueTask CompleteMissingArgumentsAsync(CancellationToken cancellationToken)
    {
        if (this is not IPromptsForMissingInput || !input.IsInteractive) return;
        var definition = input.BoundDefinition ?? Definition;
        var supplied = input.SuppliedArguments?.ToHashSet(StringComparer.Ordinal) ?? input.Arguments().Keys.ToHashSet(StringComparer.Ordinal);
        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var argument in definition.Arguments)
        {
            input.TryArgument(argument.Name, out var value);
            if (supplied.Contains(argument.Name)) parameters[argument.Name] = value;
        }
        var prompted = false;
        foreach (var argument in definition.Arguments.Where(argument => argument.Name != "command" && argument.IsRequired))
        {
            input.TryArgument(argument.Name, out var value);
            if (argument.IsArray ? Arr.Truthy(value) : value is not null) continue;
            var answer = await PromptForMissingArgumentAsync(argument, cancellationToken).ConfigureAwait(false);
            parameters[argument.Name] = argument.IsArray ? Arr.Wrap(answer) : answer; prompted = true;
        }
        if (!prompted) return;
        foreach (var option in definition.Options)
        {
            if (input.SuppliedOptions is not null && !input.SuppliedOptions.Contains(option.Name)) continue;
            if (input.TryOption(option.Name, out var value)) parameters["--" + option.Name] = value;
        }
        input.ReplaceValues(CommandInputBinder.BindValues(definition, parameters));
        await AfterPromptingForMissingArgumentsAsync(cancellationToken).ConfigureAwait(false);
    }
}
