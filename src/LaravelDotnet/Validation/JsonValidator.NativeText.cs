using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    internal static string? NativeTextError(string name, object? value, string[] parameters)
    {
        var text = value as string;
        var ascii = parameters.FirstOrDefault() == "ascii";
        bool valid;
        if (name is "alpha" or "alpha_num" or "alpha_dash")
        {
            var numeric = text is null && name != "alpha" && NativeNumeric(value);
            text ??= numeric ? NativeNumberText(value) : null;
            var kind = name switch
            {
                "alpha" => ascii ? Rule.AlphaAscii : Rule.Alpha,
                "alpha_num" => ascii ? Rule.AlphaNumAscii : Rule.AlphaNum,
                _ => ascii ? Rule.AlphaDashAscii : Rule.AlphaDash
            };
            valid = text is not null && IsAlphabeticText(text, kind);
        }
        else valid = text is not null && (name switch
        {
            "ascii" => Str.IsAscii(text),
            "lowercase" => UnicodeCase.IsUnchanged(text, upper: false),
            "uppercase" => UnicodeCase.IsUnchanged(text, upper: true),
            _ => IsCanonicalBase64(text)
        });
        if (valid) return null;
        return name switch
        {
            "alpha" => "The :attribute field must only contain letters.",
            "alpha_num" => "The :attribute field must only contain letters and numbers.",
            "alpha_dash" => "The :attribute field must only contain letters, numbers, dashes, and underscores.",
            "ascii" => "The :attribute field must only contain single-byte alphanumeric characters and symbols.",
            "lowercase" => "The :attribute field must be lowercase.",
            "uppercase" => "The :attribute field must be uppercase.",
            _ => "The :attribute field must be a valid Base64 string."
        };
    }
}
