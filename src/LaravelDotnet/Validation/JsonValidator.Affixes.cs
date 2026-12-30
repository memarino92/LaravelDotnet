using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    internal sealed class AffixRule(string name, string[] choices)
    {
        private readonly bool prefix = name is "starts_with" or "doesnt_start_with";
        private readonly bool negate = name is "doesnt_start_with" or "doesnt_end_with";

        internal bool PassesNative(object? value)
        {
            value = FilePolicy.NativePlain(value);
            return (value is string || NativeNumeric(value)) && Matches(NativeNumberText(value));
        }

        private bool Matches(string text) => (prefix ? Str.StartsWith(text, choices) : Str.EndsWith(text, choices)) != negate;
        internal string FailureTemplate => $"The :attribute field must {(negate ? "not " : "")}{(prefix ? "start" : "end")} with one of the following: :values.";

        public string? ErrorFor(JsonElement value, Func<object?, string> display)
        {
            var text = TextOrNumber(value);
            if (text is not null && Matches(text)) return null;
            return $"must {(negate ? "not " : "")}{(prefix ? "start" : "end")} with one of the following: {string.Join(", ", choices.Select(choice => display(choice)))}.";
        }
    }

    private static string[] ParseChoices(string parameters) => ParseChoiceFields(parameters).Select(value => value ?? "").ToArray();

    private static string?[] ParseChoiceFields(string parameters)
    {
        if (parameters.Length == 0) return [null];
        if (!parameters.Contains('"')) return parameters.Split(',').Select(value => (string?)value).ToArray();
        var choices = new List<string?>();
        var start = 0;
        while (start <= parameters.Length)
        {
            var index = start;
            while (index < parameters.Length && parameters[index] is ' ' or '\t') index++;
            var field = new StringBuilder();
            if (index < parameters.Length && parameters[index] == '"')
            {
                index++;
                while (index < parameters.Length)
                {
                    var c = parameters[index++];
                    if (c == '\\' && index < parameters.Length)
                    {
                        field.Append(c).Append(parameters[index++]);
                        continue;
                    }
                    if (c == '"')
                    {
                        if (index == parameters.Length || parameters[index] != '"') break;
                        index++;
                    }
                    field.Append(c);
                }
            }
            else index = start;
            var end = parameters.IndexOf(',', index);
            if (end < 0) end = parameters.Length;
            field.Append(parameters, index, end - index);
            choices.Add(field.ToString());
            start = end + 1;
        }
        return choices.ToArray();
    }
}
