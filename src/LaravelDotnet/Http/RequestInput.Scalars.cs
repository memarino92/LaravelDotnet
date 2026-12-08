using LaravelDotnet.Support;

namespace LaravelDotnet.Http;

public sealed partial class RequestInput
{
    public string String(string key, string? fallback = null, bool strict = false) =>
        DataString.Read(Input(key, fallback), strict) ?? fallback ?? "";

    public string Str(string key, string? fallback = null, bool strict = false) => String(key, fallback, strict);

    public Guid? Uuid(string key) => DataIdentifiers.ReadUuid(Input(key), key);

    public Ulid? Ulid(string key) => DataIdentifiers.ReadUlid(Input(key), key);

    public bool? Boolean(string key, bool? fallback = false, bool strict = false)
    {
        if (strict && EmptyInput(key)) return fallback;
        var value = Input(key, fallback);
        return DataBoolean.Read(value) ?? (strict ? fallback : false);
    }

    public long? Integer(string key, long? fallback = 0, bool strict = false) =>
        DataNumber.Integer(Input(key, fallback), fallback, strict);

    public double? Float(string key, double? fallback = 0, bool strict = false) =>
        DataNumber.Float(Input(key, fallback), fallback, strict);

    public double Clamp(string key, double min, double max, double fallback = 0) =>
        PhpNumber.ClampValue(Input(key), min, max, fallback);
}
