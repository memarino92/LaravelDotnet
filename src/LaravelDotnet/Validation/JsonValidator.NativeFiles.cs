using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private static readonly string NativeLiteralPlaceholder = Guid.NewGuid().ToString("N");
    internal static string ProtectNativeLiteralKey(string key) => key.Replace(".", "__dot__" + NativeLiteralPlaceholder, StringComparison.Ordinal)
        .Replace("*", "__asterisk__" + NativeLiteralPlaceholder, StringComparison.Ordinal);
    private sealed class FileProjectionConverter : JsonConverter<IFormFile>
    {
        public override bool CanConvert(Type typeToConvert) => typeof(IFormFile).IsAssignableFrom(typeToConvert);
        public override IFormFile Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw new NotSupportedException();
        public override void Write(Utf8JsonWriter writer, IFormFile value, JsonSerializerOptions options) => writer.WriteNullValue();
    }
    private sealed class NativeObjectProjectionConverter : JsonConverter<object>
    {
        public override bool CanConvert(Type typeToConvert) => !typeToConvert.IsValueType && typeToConvert != typeof(string) && typeToConvert != typeof(object)
            && !typeof(System.Collections.IDictionary).IsAssignableFrom(typeToConvert)
            && !typeof(System.Collections.IList).IsAssignableFrom(typeToConvert)
            && !typeof(IReadOnlyDictionary<string, object?>).IsAssignableFrom(typeToConvert)
            && !typeof(IReadOnlyList<object?>).IsAssignableFrom(typeToConvert);
        public override object Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw new NotSupportedException();
        public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options) => writer.WriteNullValue();
    }
    private static readonly JsonSerializerOptions FileProjectionOptions = new()
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new FileProjectionConverter(), new NativeObjectProjectionConverter() }
    };

    // The projection supplies container paths only. File policies receive original native values; streams are never serialized.
    internal MessageBag ValidateFiles(IReadOnlyDictionary<string, object?> input, IPresenceVerifier? verifier = null, Func<IPresenceVerifier?>? resolvePresence = null)
    {
        var projection = JsonSerializer.SerializeToElement(input, FileProjectionOptions);
        return RunValidation(projection, verifier, resolvePresence, nativeInput: input).Errors;
    }
    internal Dictionary<string, object?> ValidatedFiles(IReadOnlyDictionary<string, object?> input, bool excludeUnvalidatedArrayKeys, IPresenceVerifier? verifier = null)
    {
        var projection = JsonSerializer.SerializeToElement(input, FileProjectionOptions);
        var run = RunValidation(projection, verifier, nativeInput: input);
        return ExtractNativeValidated(run, excludeUnvalidatedArrayKeys);
    }

    private static Dictionary<string, object?> ExtractNativeValidated(ValidationRun run, bool excludeUnvalidatedArrayKeys)
    {
        if (run.Errors.Count > 0) throw new ValidationException(run.Errors);
        var parents = new HashSet<string>(StringComparer.Ordinal);
        if (excludeUnvalidatedArrayKeys)
            foreach (var resolved in run.Resolved.Where(resolved => !run.IsExcluded(resolved.Path)))
                for (var length = 1; length < resolved.Path.Length; length++)
                    parents.Add(JsonSerializer.Serialize(resolved.Path[..length]));
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var resolved in run.Resolved)
        {
            if (run.IsExcluded(resolved.Path) || !TryReadNativeValue(run.NativeRoot, resolved.Path, out var value)) continue;
            if (value is JsonElement json) value = JsonData.ConvertJson(json);
            if (excludeUnvalidatedArrayKeys && value is not null && resolved.Field.NativePrunableArray &&
                parents.Contains(JsonSerializer.Serialize(resolved.Path))) continue;
            SetValidatedValue(result, resolved.Path, Arr.Copy(value));
        }
        return result;
    }
    private static object? ReadNativeValue(object? root, string[] path)
    {
        TryReadNativeValue(root, path, out var value);
        return value;
    }
    private static bool TryReadNativeValue(object? root, string[] path, out object? current)
    {
        current = root;
        if (root is null) return false;
        foreach (var key in path)
        {
            if (current is JsonElement json)
            {
                if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty(key, out var property)) current = property;
                else if (json.ValueKind == JsonValueKind.Array && Arr.TryNumericKey(key, out var index) && index >= 0 && index < json.GetArrayLength()) current = json[(int)index];
                else { current = null; return false; }
            }
            else if (!Arr.TryKey(current, key, out current)) { current = null; return false; }
        }
        return true;
    }
    internal static object? ReadNativeAttribute(object? input, string attribute) =>
        ReadNativeValue(input, ParsePath(attribute).Select(segment => segment.Name).ToArray());
    internal static bool HasNativeAttribute(object? input, string attribute) =>
        TryReadNativeValue(input, ParsePath(attribute).Select(segment => segment.Name).ToArray(), out _);
    private static bool HasPresenceReferences(Rule kind) => kind is Rule.RequiredWith or Rule.RequiredWithAll or Rule.RequiredWithout or Rule.RequiredWithoutAll
        or Rule.PresentWith or Rule.PresentWithAll or Rule.MissingWith or Rule.MissingWithAll or Rule.Prohibits;
    private static string? FormatNativeClassOverride(string name, string messageClass, object? nativeValue, Field source, string[] path, JsonElement value, ValidationRun run)
    {
        var field = new Field(source.Path, nativeValue is IFormFile ? [new Check(Rule.File)] : source.Rules, false, source.Numeric, source.Array);
        var messages = run.NativeLiteralLabelScope ? run.Messages : run.Messages.WithNativeLiteralLabel(path);
        if (messages.ClassTemplate(name, messageClass, field, path, run) is not { } template) return null;
        return messages.Format(new Check(Rule.Custom, Name: messageClass), field, path, value, run, template,
            expandFallback: true, messageClass: messageClass, classAlias: name);
    }
    private static string FormatNativeFailure(string name, string fallback, string?[] parameters, object? nativeValue,
        Field source, string[] path, JsonElement value, ValidationRun run, string? messageClass = null)
    {
        var kind = name switch { "required" => Rule.Required, "present" => Rule.Present, "filled" => Rule.Filled, "missing" => Rule.Missing, "prohibited" => Rule.Prohibited, "extensions" => Rule.Extensions, "mimes" => Rule.Mimes, "mimetypes" => Rule.Mimetypes, "image" => Rule.Image, "dimensions" => Rule.Dimensions, "encoding" => Rule.Encoding, "min" or "max" or "size" or "between" => Rule.SizeCheck, _ => Rule.File };
        kind = name switch
        {
            "required_with" => Rule.RequiredWith, "required_with_all" => Rule.RequiredWithAll,
            "required_without" => Rule.RequiredWithout, "required_without_all" => Rule.RequiredWithoutAll,
            "present_with" => Rule.PresentWith, "present_with_all" => Rule.PresentWithAll,
            "missing_with" => Rule.MissingWith, "missing_with_all" => Rule.MissingWithAll,
            "prohibits" => Rule.Prohibits,
            "required_if" => Rule.RequiredIf, "required_unless" => Rule.RequiredUnless,
            "present_if" => Rule.PresentIf, "present_unless" => Rule.PresentUnless,
            "missing_if" => Rule.MissingIf, "missing_unless" => Rule.MissingUnless,
            "prohibited_if" => Rule.ProhibitedIf, "prohibited_unless" => Rule.ProhibitedUnless,
            "required_if_accepted" => Rule.RequiredIfAccepted, "required_if_declined" => Rule.RequiredIfDeclined,
            "prohibited_if_accepted" => Rule.ProhibitedIfAccepted, "prohibited_if_declined" => Rule.ProhibitedIfDeclined,
            "boolean" => Rule.Boolean, "array" => Rule.Array,
            "accepted" => Rule.Accepted, "declined" => Rule.Declined,
            "accepted_if" => Rule.AcceptedIf, "declined_if" => Rule.DeclinedIf,
            "string" => Rule.String, "integer" => Rule.Integer, "numeric" => Rule.Numeric, "decimal" => Rule.Decimal,
            "gt" => Rule.Gt, "gte" => Rule.Gte, "lt" => Rule.Lt, "lte" => Rule.Lte, _ => kind
        };
        kind = name switch
        {
            "multiple_of" => Rule.MultipleOf, "json" => Rule.Json, "list" => Rule.List, "array_keys" => Rule.ArrayKeys,
            "required_array_keys" => Rule.RequiredArrayKeys, "in_array_keys" => Rule.InArrayKeys, _ => kind
        };
        kind = name switch
        {
            "ascii" => Rule.Ascii, "alpha" => Rule.Alpha, "alpha_num" => Rule.AlphaNum, "alpha_dash" => Rule.AlphaDash,
            "lowercase" => Rule.Lowercase, "uppercase" => Rule.Uppercase, "base64" => Rule.Base64, _ => kind
        };
        kind = name switch
        {
            "ip" => Rule.Ip, "ipv4" => Rule.Ipv4, "ipv6" => Rule.Ipv6, "mac_address" => Rule.MacAddress,
            "hex_color" => Rule.HexColor, "uuid" => Rule.Uuid, "ulid" => Rule.Ulid, "url" => Rule.Url, "active_url" => Rule.ActiveUrl, "email" => Rule.Email, "exists" => Rule.Exists, "unique" => Rule.Unique, "in" or "not_in" => Rule.Membership, "same" => Rule.Same, "different" => Rule.Different, "confirmed" => Rule.Confirmed, "in_array" => Rule.InArray, "starts_with" or "ends_with" or "doesnt_start_with" or "doesnt_end_with" => Rule.Affix, "distinct" => Rule.Distinct, "date" => Rule.Date, "date_format" => Rule.DateFormat, "timezone" => Rule.Timezone, "contains" => Rule.Contains, "doesnt_contain" => Rule.DoesntContain, _ => kind
        };
        var references = HasPresenceReferences(kind)
            ? parameters.Select(parameter => ParsePath(parameter ?? "")).ToArray() : null;
        if (kind is Rule.Same or Rule.Different) references = parameters.Select(parameter => ParsePath(parameter ?? "")).ToArray();
        if (name is "date_equals" or "before" or "before_or_equal" or "after" or "after_or_equal") { kind = DateComparisonKind(name); references = parameters.Select(parameter => DateComparisonPath(kind, parameter ?? "")).ToArray(); }
        var comparison = kind is Rule.Gt or Rule.Gte or Rule.Lt or Rule.Lte;
        if (comparison) references = parameters.Take(1).Select(parameter => ParsePath(parameter ?? "")).ToArray();
        var digits = name is "digits" or "digits_between" or "min_digits" or "max_digits";
        if (digits) kind = Rule.SizeCheck;
        // Digit rules compare raw parameters at runtime; the size record only carries message text here.
        var limit = digits ? new SizeLimit(name, parameters[0]!, parameters[name == "digits_between" ? 1 : 0]!, DecimalSize.Parse("0")!, DecimalSize.Parse("0")!)
            : kind == Rule.SizeCheck ? SizeLimit.Parse(name, string.Join(',', parameters)) : null;
        var consent = name is "required_if_accepted" or "required_if_declined" or "prohibited_if_accepted" or "prohibited_if_declined";
        var condition = !consent && kind is (Rule.RequiredIf or Rule.RequiredUnless or Rule.PresentIf or Rule.PresentUnless or Rule.MissingIf or Rule.MissingUnless or Rule.ProhibitedIf or Rule.ProhibitedUnless or Rule.AcceptedIf or Rule.DeclinedIf)
            ? new ValueCondition(ParsePath(parameters[0] ?? ""), parameters[1..]) : null;
        if (consent) references = parameters.Take(1).Select(parameter => ParsePath(parameter ?? "")).ToArray();
        if (limit is not null && !digits) limit = limit with { LowerText = parameters[0]!, UpperText = parameters[^1]! };
        var places = kind == Rule.Decimal ? new DecimalPlaces(0, 0, string.Join('-', parameters.Take(2))) : null;
        var check = new Check(kind, Size: limit, Others: references, Condition: condition, Places: places,
            Reference: kind == Rule.InArray ? ReferenceMembership.Parse(parameters[0] ?? "") : null,
            Name: name, MessageParameters: parameters);
        var numeric = source.Numeric || comparison && NativeNumeric(FilePolicy.NativePlain(nativeValue));
        var field = new Field(source.Path, nativeValue is IFormFile ? [new Check(Rule.File)] : source.Rules, false, numeric, source.Array);
        var messages = run.NativeLiteralLabelScope ? run.Messages : run.Messages.WithNativeLiteralLabel(path);
        return messages.Format(check, field, path, value, run, fallback, expandFallback: true, messageClass: messageClass);
    }
    internal static string[] ParseFileParameters(string text) => ParseChoiceFields(text).Select(value => value ?? "").ToArray();
    internal static string?[] ParseNativeCustomParameters(string text) => ParseChoiceFields(text);
}
