namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private sealed class EmailRule
    {
        private readonly string[] modes;
        private readonly IReadOnlyDictionary<string, Func<string, bool>> validators;
        public EmailRule(string? parameters, IReadOnlyDictionary<string, Func<string, bool>> validators)
        {
            modes = parameters is null ? [] : ParseChoiceFields(parameters).Select(value => value ?? "").Distinct(StringComparer.Ordinal).ToArray();
            if (modes.Any(mode => mode is "dns" or "spoof")) throw new NotSupportedException("Email DNS and spoof modes are not implemented yet.");
            this.validators = validators;
        }
        public bool Passes(string value) => EmailSyntax.Check(value, modes, validators);
    }
}
