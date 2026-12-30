using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    internal sealed record MembershipRule(bool Exclude, string?[] Parameters)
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

        internal bool PassesNative(object? value, bool arrayRule)
        {
            value = FilePolicy.NativePlain(value);
            if (Arr.Accessible(value))
            {
                var values = Arr.Entries(value!).Select(entry => FilePolicy.NativePlain(entry.Value));
                return Exclude ? values.All(element => !MatchesExcludedNative(element))
                    : arrayRule && values.All(element => !Arr.Accessible(element) && NativeMembershipText(element) is { } text && Parameters.Any(parameter => (parameter ?? "") == text));
            }
            return Exclude ? !MatchesExcludedNative(value)
                : NativeMembershipText(value) is { } text && Parameters.Contains(text, StringComparer.Ordinal);
        }

        private bool MatchesExcludedNative(object? value) => !Arr.Accessible(value) && NativeMembershipText(value) is { } text
            && Parameters.Any(parameter => Arr.ValuesEqual(text, parameter ?? "", strict: false));

        // ASP.NET uploads have no server path to cast; never substitute their client filename.
        private static string? NativeMembershipText(object? value) => value is Microsoft.AspNetCore.Http.IFormFile ? null
            : value is null ? "" : value is bool flag ? flag ? "1" : "" : DataString.Read(value, strict: true);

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
