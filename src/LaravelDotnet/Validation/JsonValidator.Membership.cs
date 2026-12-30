using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private sealed record MembershipRule(bool Exclude, string?[] Parameters)
    {
        public bool Passes(JsonElement value, bool arrayRule)
        {
            if (value.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
            {
                if (Exclude) return Entries(value).All(pair => !MatchesExcluded(pair.Value));
                return arrayRule && Entries(value).All(pair => pair.Value.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object)
                    && Parameters.Any(parameter => (parameter ?? "") == ScalarText(pair.Value)));
            }
            return Exclude ? !MatchesExcluded(value) : Parameters.Contains(ScalarText(value), StringComparer.Ordinal);
        }

        private bool MatchesExcluded(JsonElement value)
        {
            if (value.ValueKind is JsonValueKind.Array or JsonValueKind.Object) return false;
            var text = ScalarText(value);
            return Parameters.Any(parameter => Arr.ValuesEqual(text, parameter ?? "", strict: false));
        }

    }

    private static string ScalarText(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => "1",
        JsonValueKind.False or JsonValueKind.Null or JsonValueKind.Undefined => "",
        JsonValueKind.Array or JsonValueKind.Object => "Array",
        _ => TextOrNumber(value)!
    };
}
