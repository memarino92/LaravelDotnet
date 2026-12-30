using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    internal sealed record ArrayContentRule(bool Exclude, string?[] Parameters)
    {
        public string ErrorFor(Func<object?, string> display) => Exclude ? $"must not contain any of the following: {string.Join(", ", Parameters.Select(display))}." :
            "is missing a required value.";

        internal bool PassesNative(object? value)
        {
            value = FilePolicy.NativePlain(value);
            if (!Arr.Accessible(value)) return false;
            var values = Arr.Entries(value!).Select(entry => FilePolicy.NativePlain(entry.Value)).ToArray();
            if (!Exclude) return Parameters.All(parameter => values.Any(item => ContainsNative(parameter, item)));
            return values.All(item => Arr.Accessible(item) || item is Microsoft.AspNetCore.Http.IFormFile
                || NativeContentText(item) is not { } text || !Parameters.Any(parameter => (parameter ?? "") == text));
        }

        private static bool ContainsNative(string? parameter, object? item)
        {
            if (item is Microsoft.AspNetCore.Http.IFormFile) return false;
            if (item is double number && double.IsInfinity(number) || item is float single && float.IsInfinity(single))
                return parameter == NativeContentText(item) || Arr.ValuesEqual(parameter, item, strict: false);
            if (item is not null && item is not string && !item.GetType().IsValueType && !Arr.Accessible(item))
                return parameter is not null && NativeContentText(item) is { } text && Arr.ValuesEqual(parameter, text, strict: false);
            return Arr.ValuesEqual(parameter, item, strict: false);
        }

        private static string? NativeContentText(object? value) => value is null ? "" : value is bool flag ? flag ? "1" : "" : DataString.Read(value, strict: true);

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
