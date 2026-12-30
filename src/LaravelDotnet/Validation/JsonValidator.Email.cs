namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private sealed class EmailRule
    {
        private readonly string[] modes;
        private readonly IReadOnlyDictionary<string, Func<string, bool>> validators;
        private readonly Func<string, EmailDnsQuery, EmailDnsResponse>? resolver;
        public EmailRule(string? parameters, IReadOnlyDictionary<string, Func<string, bool>> validators, Func<string, EmailDnsQuery, EmailDnsResponse>? resolver)
        {
            modes = parameters is null ? [] : ParseChoiceFields(parameters).Select(value => value ?? "").Distinct(StringComparer.Ordinal).ToArray();
            if (modes.Contains("spoof")) throw new NotSupportedException("Email spoof mode is not implemented yet.");
            if (modes.Contains("dns") && resolver is null) throw new InvalidOperationException("Configure EmailDnsResolver before using email:dns.");
            this.resolver = resolver;
            this.validators = validators;
        }
        public bool Passes(string value) => EmailSyntax.Check(value, modes, validators, resolver);
    }
}
