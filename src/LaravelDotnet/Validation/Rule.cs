namespace LaravelDotnet.Validation;

/// <summary>Creates Laravel validation declarations and fluent rule builders.</summary>
public static partial class Rule
{
    public static string Accepted() => "accepted";
    public static string ActiveUrl() => "active_url";
    public static string Base64() => "base64";
    public static string Bail() => "bail";
    public static string Boolean(bool strict = false) => strict ? "boolean:strict" : "boolean";
    public static string Declined() => "declined";
    public static string Exclude() => "exclude";
    public static string Filled() => "filled";
    public static string HexColor() => "hex_color";
    public static string Json() => "json";
    public static string List() => "list";
    public static string MacAddress() => "mac_address";
    public static string Missing() => "missing";
    public static string Nullable() => "nullable";
    public static string Present() => "present";
    public static string Prohibited() => "prohibited";
    public static string Required() => "required";
    public static string Sometimes() => "sometimes";
    public static string Ulid() => "ulid";
    public static IpAddressValidationRule Ip() => new();
    public static UuidValidationRule Uuid() => new();
    public static UrlValidationRule Url() => new();
    public static TimezoneValidationRule Timezone(object? arguments = null) => arguments is null ? new() : new(new object?[] { arguments });
    public static PcreRegexValidationRule Regex(string pattern) => new(pattern);
    public static PcreRegexValidationRule NotRegex(string pattern) => new(pattern, negate: true);
    public static ConfirmedValidationRule Confirmed() => new();
    public static DistinctValidationRule Distinct() => new();
    public static CurrentPasswordValidationRule CurrentPassword() => new();
}
