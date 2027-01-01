namespace LaravelDotnet.ConsoleSupport;

internal static class CommandCompletion
{
    internal static void Complete(CommandSignatureDefinition definition, CompletionInput input, CompletionSuggestions suggestions)
    {
        if (input.Type == CompletionType.OptionValue) definition.Options.LastOrDefault(option => option.Name == input.Name)?.Complete(input, suggestions);
        else if (input.Type == CompletionType.ArgumentValue) definition.Arguments.FirstOrDefault(argument => argument.Name == input.Name)?.Complete(input, suggestions);
    }
}
