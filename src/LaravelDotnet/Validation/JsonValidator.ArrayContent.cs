using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private sealed record ArrayContentRule(bool Exclude, string?[] Parameters)
    {
        public string ErrorFor(Func<object?, string> display) => Exclude ? $"must not contain any of the following: {string.Join(", ", Parameters.Select(display))}." :
            "is missing a required value.";

        public bool Passes(JsonElement value)
        {
            if (value.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object)) return false;
            var values = Entries(value).Select(pair => pair.Value).ToArray();
            if (!Exclude)
                return Parameters.All(parameter => values.Any(item =>
                    Arr.ValuesEqual(parameter, JsonData.ConvertJson(item), strict: false)));
            return values.All(item => item.ValueKind is JsonValueKind.Array or JsonValueKind.Object ||
                !Parameters.Any(parameter => (parameter ?? "") == ScalarText(item)));
        }
    }
}
