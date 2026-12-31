using System.Globalization;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>Composes content and metadata checks for ASP.NET Core uploaded files.</summary>
public sealed class FileValidationRule : INativeValidationRule
{
    private static object? defaultPolicy;
    public static FileValidationRule Default() => Volatile.Read(ref defaultPolicy) switch
    {
        Func<FileValidationRule?> factory => factory() ?? new(),
        FileValidationRule policy => policy,
        _ => new()
    };
    public static FileValidationRule Defaults() => Default();
    public static void Defaults(FileValidationRule policy)
    { ArgumentNullException.ThrowIfNull(policy); Volatile.Write(ref defaultPolicy, policy); }
    public static void Defaults(Func<FileValidationRule?> factory)
    { ArgumentNullException.ThrowIfNull(factory); Volatile.Write(ref defaultPolicy, factory); }
    public static void ResetDefaults() => Volatile.Write(ref defaultPolicy, null);

    private readonly List<object> additionalRules = [];
    /// <summary>Appends declarations, registered rule names, supported rule builders or JsonValidationRule callbacks.</summary>
    public FileValidationRule Rules(params object[] rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (rules.Any(rule => rule is not (string or JsonValidationRule or DatabaseValidationRule or INativeValidationRule or INativeStringRule or IParameterizedValidationRule or INativeRuleBundle)))
            throw new ArgumentException("File constraints must be declarations, supported rule builders or JSON validation rules.", nameof(rules));
        additionalRules.AddRange(rules);
        return this;
    }
    private sealed record Bound(decimal Value, bool Text);
    private Bound? minimum, maximum;
    private string[] extensions = [];
    private string[] types = [];
    private string? encoding;
    private bool required, nullable, bail, sometimes;
    private bool image, allowSvg;
    public FileValidationRule Required(bool value = true) { required = value; return this; }
    public FileValidationRule Nullable(bool value = true) { nullable = value; return this; }
    public FileValidationRule Bail(bool value = true) { bail = value; return this; }
    public FileValidationRule Sometimes(bool value = true) { sometimes = value; return this; }
    /// <summary>Requires an image content type. SVG is allowed only when allowSvg is true.</summary>
    public FileValidationRule Image(bool allowSvg = false) { image = true; this.allowSvg = allowSvg; return this; }
    /// <summary>Snapshots raster constraints, evaluated after the image rule when configured.</summary>
    public FileValidationRule Dimensions(DimensionsValidationRule rule)
    { ArgumentNullException.ThrowIfNull(rule); return Rules(rule.ToString()); }
    /// <summary>Requires the file content to be valid in the named encoding. Null, empty and "0" clear the constraint.</summary>
    public FileValidationRule Encoding(string? value) { encoding = value; return this; }
    public FileValidationRule Types(params string[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Any(value => value is null)) throw new ArgumentException("Types must not be null.", nameof(values));
        types = values.ToArray();
        return this;
    }
    public FileValidationRule Extensions(params string[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Any(value => value is null)) throw new ArgumentException("Extensions must not be null.", nameof(values));
        extensions = values.Select(FilePolicy.AsciiLower).ToArray();
        return this;
    }
    public FileValidationRule Min(decimal kilobytes) { minimum = new(kilobytes, false); return this; }
    public FileValidationRule Min(string size) { minimum = ConvertSize(size); return this; }
    public FileValidationRule Max(decimal kilobytes) { maximum = new(kilobytes, false); return this; }
    public FileValidationRule Max(string size) { maximum = ConvertSize(size); return this; }
    public FileValidationRule Size(decimal kilobytes) { minimum = maximum = new(kilobytes, false); return this; }
    public FileValidationRule Size(string size) { minimum = maximum = ConvertSize(size); return this; }
    public FileValidationRule Between(decimal min, decimal max) { minimum = new(min, false); maximum = new(max, false); return this; }
    public FileValidationRule Between(string min, string max) { minimum = ConvertSize(min); maximum = ConvertSize(max); return this; }
    public FileValidationRule When(bool condition, Action<FileValidationRule> callback, Action<FileValidationRule>? fallback = null)
    { ArgumentNullException.ThrowIfNull(callback); if (condition) callback(this); else fallback?.Invoke(this); return this; }
    public FileValidationRule Unless(bool condition, Action<FileValidationRule> callback, Action<FileValidationRule>? fallback = null) => When(!condition, callback, fallback);
    public override string ToString() => string.Join('|', BuildRules().Select(rule => rule is string text ? text : rule is DatabaseValidationRule or INativeValidationRule or INativeStringRule or INativeRuleBundle ? rule.ToString() : "[callback]"));
    internal object[] BuildRules()
    {
        var rules = new List<object>();
        if (required) rules.Add("required");
        if (nullable) rules.Add("nullable");
        if (bail) rules.Add("bail");
        if (sometimes) rules.Add("sometimes");
        rules.Add("file");
        var mimetypes = types.Where(value => value.Contains('/')).ToArray();
        var mimes = types.Where(value => !value.Contains('/')).ToArray();
        if (mimetypes.Length > 0) rules.Add("mimetypes:" + string.Join(',', mimetypes));
        if (mimes.Length > 0) rules.Add("mimes:" + string.Join(',', mimes));
        if (extensions.Length > 0) rules.Add("extensions:" + string.Join(',', extensions));
        if (minimum is not null && maximum is not null) rules.Add(minimum == maximum ? "size:" + Text(minimum) : "between:" + Text(minimum) + "," + Text(maximum));
        else if (minimum is not null) rules.Add("min:" + Text(minimum));
        else if (maximum is not null) rules.Add("max:" + Text(maximum));
        if (!string.IsNullOrEmpty(encoding) && encoding != "0") rules.Add("encoding:" + encoding);
        if (image) rules.Add(allowSvg ? "image:allow_svg" : "image");
        rules.AddRange(additionalRules);
        return rules.ToArray();
    }
    public bool Passes(object? value) => new FileValidator(new Dictionary<string, FileValidationRule> { ["file"] = this }).Validate(new Dictionary<string, object?> { ["file"] = value }).Count == 0;
    /// <summary>Snapshots this policy for registration in a mixed native rule array or nested alternative.</summary>
    public JsonValidationRule ToJsonRule(Action<JsonValidationOptions>? configure = null)
    {
        var declarations = NativeValidationDeclarations.Capture(BuildRules());
        var isRequired = required; var isSometimes = sometimes; var name = image ? "image_file" : "file";
        var configuration = new JsonValidator(new Dictionary<string, string> { ["file"] = "string" }, configure);
        var jsonChild = new Lazy<JsonValidator>(() => configuration.WithNativePolicy(declarations, NativeValidationServices.Default).WithNativeProtectedAttributes());
        void Validate(JsonFieldValidationContext context, JsonValidator child)
        {
            var missing = context.NativeInput is null ? context.Value.ValueKind == System.Text.Json.JsonValueKind.Undefined : !context.HasNativeValue(context.NativeAttribute);
            if (isSometimes && missing) return;
            var errors = context.NativeInput is not null ? context.ValidateUsing(child) : context.ValidateNativeBranch!(child.WithFieldPath(context.NativeAttribute),
                Arr.Entries(JsonData.ConvertJson(context.Input)!).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
            context.ForwardNativeClass(errors, name, typeof(FileValidationRule).FullName!);
        }
        async ValueTask ValidateAsync(JsonFieldValidationContext context, JsonValidator child, CancellationToken token)
        {
            var missing = context.NativeInput is null ? context.Value.ValueKind == System.Text.Json.JsonValueKind.Undefined : !context.HasNativeValue(context.NativeAttribute);
            if (isSometimes && missing) return;
            var errors = context.NativeInput is not null ? await context.ValidateUsingAsync(child, token).ConfigureAwait(false)
                : await context.ValidateNativeBranchAsync!(child.WithFieldPath(context.NativeAttribute),
                    Arr.Entries(JsonData.ConvertJson(context.Input)!).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal), token).ConfigureAwait(false);
            context.ForwardNativeClass(errors, name, typeof(FileValidationRule).FullName!);
        }
        return new JsonValidationRule(context => Validate(context, jsonChild.Value), implicitRule: isRequired)
        {
            MessageName = "file",
            AsyncValidate = (context, token) => ValidateAsync(context, jsonChild.Value, token),
            BindNative = compiler =>
            {
                var child = compiler(declarations, configuration).WithNativeProtectedAttributes();
                return new JsonValidationRule(context => Validate(context, child), implicitRule: isRequired)
                { MessageName = "file", AsyncValidate = (context, token) => ValidateAsync(context, child, token) };
            }
        };
    }
    JsonValidationRule INativeValidationRule.SnapshotNativeRule() => ToJsonRule();
    private static string Text(Bound bound) => bound.Value == 0 && decimal.GetBits(bound.Value)[3] < 0 ? "-0" : bound.Value.ToString("G29", CultureInfo.InvariantCulture);
    private static Bound ConvertSize(string size)
    {
        ArgumentNullException.ThrowIfNull(size);
        var text = FilePolicy.AsciiLower(size.AsSpan().Trim(" \t\n\r\0\v").ToString());
        var multiplier = text.EndsWith("kb", StringComparison.Ordinal) ? 1m : text.EndsWith("mb", StringComparison.Ordinal) ? 1_000m :
            text.EndsWith("gb", StringComparison.Ordinal) ? 1_000_000m : text.EndsWith("tb", StringComparison.Ordinal) ? 1_000_000_000m : throw new ArgumentException("Invalid file size suffix.", nameof(size));
        var prefix = PhpNumber.NumericPrefix().Match(text).Value;
        if (prefix.Length == 0) return new(0, true);
        if (!decimal.TryParse(prefix, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) throw new ArgumentException("File size must be finite and representable.", nameof(size));
        try
        {
            var rounded = decimal.Round(number * multiplier, 0, MidpointRounding.AwayFromZero);
            if (rounded == 0 && prefix.TrimStart().StartsWith('-')) rounded = new decimal(0, 0, 0, true, 0);
            return new(rounded, true);
        }
        catch (OverflowException exception) { throw new ArgumentException("File size is too large.", nameof(size), exception); }
    }
}
