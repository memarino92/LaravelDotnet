using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text.Json.Serialization;

namespace LaravelDotnet.Support;

internal static class DataEnums
{
    private sealed record Backing(bool Text, Dictionary<string, Enum> Values);
    private static readonly ConcurrentDictionary<Type, Backing> Backings = new();
    internal static Enum? Read(Type type, object? value)
    {
        if (!type.IsEnum) return null;
        var backing = Backings.GetOrAdd(type, static enumType =>
        {
            var fields = enumType.GetFields(BindingFlags.Public | BindingFlags.Static);
            var text = fields.Any(field => field.IsDefined(typeof(JsonStringEnumMemberNameAttribute)));
            var values = new Dictionary<string, Enum>(StringComparer.Ordinal);
            foreach (var field in fields)
            {
                var member = (Enum)field.GetValue(null)!;
                values.TryAdd(text ? field.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name ?? field.Name : member.ToString("D"), member);
            }
            return new(text, values);
        });
        if (Arr.Accessible(value)) throw new ArgumentException("An enum backing value must be an integer or string.", nameof(value));
        var key = value switch { null => "0", true => "1", false => "0", float or double or decimal when backing.Text => DataNumber.Integer(value, 0, false)!.Value.ToString(CultureInfo.InvariantCulture), _ => DataString.Read(value, true) ?? throw new ArgumentException("An enum backing value must be an integer or string.", nameof(value)) };
        if (!backing.Text)
        {
            var numeric = key.Trim(' ', '\t', '\r', '\n', '\v', '\f');
            var match = PhpNumber.NumericPrefix().Match(numeric);
            if (!match.Success || match.Length != numeric.Length)
                throw new ArgumentException("The enum backing value cannot be converted to an integer.", nameof(value));
            if (!long.TryParse(numeric, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
            {
                if (!double.TryParse(numeric, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number) || number < long.MinValue || number >= 9223372036854775808d)
                    throw new ArgumentException("The enum backing value cannot be converted to an integer.", nameof(value));
                integer = (long)number;
            }
            key = integer.ToString(CultureInfo.InvariantCulture);
        }
        return backing.Values.GetValueOrDefault(key);
    }
}
