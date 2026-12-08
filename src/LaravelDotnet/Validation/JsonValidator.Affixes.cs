using System.Globalization;
using System.Text;
using System.Text.Json;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private sealed class AffixRule(string name, string[] choices)
    {
        private readonly bool prefix = name is "starts_with" or "doesnt_start_with";
        private readonly bool negate = name is "doesnt_start_with" or "doesnt_end_with";

        public string? ErrorFor(JsonElement value)
        {
            var text = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number when value.TryGetInt64(out var integer) => integer.ToString(CultureInfo.InvariantCulture),
                JsonValueKind.Number => SizeLimit.FloatText(value.GetDouble()),
                _ => null
            };
            if (text is not null)
            {
                var match = choices.Any(choice => choice.Length > 0 && (prefix
                    ? text.StartsWith(choice, StringComparison.Ordinal)
                    : text.EndsWith(choice, StringComparison.Ordinal)));
                if (match != negate) return null;
            }
            return $"must {(negate ? "not " : "")}{(prefix ? "start" : "end")} with one of the following: {string.Join(", ", choices)}.";
        }
    }

    private static string[] ParseChoices(string parameters)
    {
        if (!parameters.Contains('"')) return parameters.Split(',');
        var choices = new List<string>();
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
