namespace LaravelDotnet.Support;

internal static class DataIdentifiers
{
    internal static Guid? ReadUuid(object? value, string key)
    {
        if (Arr.IsEmptyField(value)) return null;
        var digits = Str.UuidDigits(value) ?? throw new FormatException($"The input field '{key}' is not a UUID.");
        return Guid.ParseExact(digits, "N");
    }

    internal static Ulid? ReadUlid(object? value, string key)
    {
        if (Arr.IsEmptyField(value)) return null;
        return value is string text ? new Ulid(text) : throw new FormatException($"The input field '{key}' is not a ULID.");
    }
}
