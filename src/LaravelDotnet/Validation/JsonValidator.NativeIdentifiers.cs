using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    internal static object? NativeUuidVersion(string[] parameters)
    {
        if (parameters.Length != 1) return null;
        if (parameters[0] == "max") return "max";
        var version = DataNumber.Integer(parameters[0], 0, strict: false) ?? 0;
        return version is >= 0 and <= 8 ? (int)version : -1;
    }
    internal static string? NativeIdentifierError(string name, object? value, string[] parameters)
    {
        var text = name is "ip" or "ipv4" or "ipv6" or "mac_address"
            ? value is IFormFile ? null : DataString.Read(value, strict: true) : value as string;
        var valid = text is not null && (name switch
        {
            "ip" => IsIpText(text, Rule.Ip), "ipv4" => IsIpText(text, Rule.Ipv4), "ipv6" => IsIpText(text, Rule.Ipv6),
            "mac_address" => MacAddressPattern().IsMatch(text), "hex_color" => HexColorPattern().IsMatch(text),
            "url" => Str.IsUrl(text, parameters),
            "uuid" => Str.IsUuid(text, NativeUuidVersion(parameters)), _ => Str.IsUlid(text)
        });
        if (valid) return null;
        return name switch
        {
            "ip" => "The :attribute field must be a valid IP address.",
            "ipv4" => "The :attribute field must be a valid IPv4 address.",
            "ipv6" => "The :attribute field must be a valid IPv6 address.",
            "mac_address" => "The :attribute field must be a valid MAC address.",
            "hex_color" => "The :attribute field must be a valid hexadecimal color.",
            "uuid" => "The :attribute field must be a valid UUID.",
            "url" => "The :attribute field must be a valid URL.",
            _ => "The :attribute field must be a valid ULID."
        };
    }
}
