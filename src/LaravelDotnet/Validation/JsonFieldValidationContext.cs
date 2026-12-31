using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>A custom rule's concrete attribute, value, parameters and current validation data.</summary>
public sealed class JsonFieldValidationContext
{
    private readonly Func<string, string> format;
    private readonly Func<JsonValidator, MessageBag> validateNested;
    private readonly Func<string, string, string?[], string?, string> formatNative;
    private readonly Func<string?[], bool, string?[]> bindNativeParameters;
    private readonly Func<string, bool> hasBooleanRule;
    private readonly Func<string, string, string?> nativeClassOverride;
    internal Func<INativeDatabaseRule, (bool Passed, string?[] Parameters)> NativeDatabase { get; }
    internal Func<bool> ExcludeNative { get; }
    internal Func<JsonValidator, IReadOnlyDictionary<string, object?>, MessageBag>? ValidateNativeBranch { get; init; }
    internal Func<JsonValidator, IReadOnlyDictionary<string, object?>, CancellationToken, ValueTask<MessageBag>>? ValidateNativeBranchAsync { get; init; }
    internal Func<JsonValidator, CancellationToken, ValueTask<MessageBag>>? ValidateNestedAsync { get; init; }
    internal Func<ICurrentPasswordVerifier?>? ResolveCurrentPassword { get; init; }
    internal Func<JsonValidator, JsonElement, MessageBag>? ValidateJsonBranch { get; init; }
    internal Func<JsonValidator, JsonElement, CancellationToken, ValueTask<MessageBag>>? ValidateJsonBranchAsync { get; init; }
    internal Func<string[], bool> NativeDistinct { get; }
    internal Func<string, string?[], bool> NativeDateComparison { get; }
    internal JsonFieldValidationContext(string attribute, JsonElement value, JsonElement input, string?[] parameters, MessageBag errors,
        Func<string, string> format, Func<JsonValidator, MessageBag> validateNested, bool nullable, object? nativeValue, object? nativeInput,
        Func<string, string, string?[], string?, string> formatNative, Func<string?[], bool, string?[]> bindNativeParameters, Func<string, bool> hasBooleanRule, string nativeAttribute, Func<string, string?[], bool> nativeDateComparison, Func<string[], bool> nativeDistinct, Func<bool> excludeNative, Func<INativeDatabaseRule, (bool Passed, string?[] Parameters)> nativeDatabase,
        Func<string, string, string?> nativeClassOverride)
    {
        Attribute = attribute;
        NativeAttribute = nativeAttribute;
        NativeDateComparison = nativeDateComparison;
        NativeDistinct = nativeDistinct;
        ExcludeNative = excludeNative;
        NativeDatabase = nativeDatabase;
        Value = value.ValueKind == JsonValueKind.Undefined ? default : value.Clone();
        Input = input.Clone();
        Parameters = Array.AsReadOnly(parameters);
        Errors = errors;
        this.format = format;
        this.validateNested = validateNested;
        IsNullable = nullable;
        NativeValue = nativeValue;
        NativeInput = nativeInput as IReadOnlyDictionary<string, object?>;
        this.formatNative = formatNative;
        this.bindNativeParameters = bindNativeParameters;
        this.hasBooleanRule = hasBooleanRule;
        this.nativeClassOverride = nativeClassOverride;
    }

    public string Attribute { get; }
    internal string NativeAttribute { get; }
    public JsonElement Value { get; }
    public JsonElement Input { get; }
    public IReadOnlyList<string?> Parameters { get; }
    public MessageBag Errors { get; }
    /// <summary>Original typed value in file validation. JSON-only validation leaves this null.</summary>
    public object? NativeValue { get; }
    /// <summary>Current typed validation input, retaining original upload/native leaf objects; null for JSON-only validation.</summary>
    public IReadOnlyDictionary<string, object?>? NativeInput { get; }
    /// <summary>Reads a dotted or escaped literal path from the current typed input.</summary>
    public object? GetNativeValue(string attribute)
    { ArgumentNullException.ThrowIfNull(attribute); return JsonValidator.ReadNativeAttribute(NativeInput, attribute); }
    /// <summary>Whether a dotted or escaped literal path exists in the current typed input, including null values.</summary>
    public bool HasNativeValue(string attribute)
    { ArgumentNullException.ThrowIfNull(attribute); return JsonValidator.HasNativeAttribute(NativeInput, attribute); }
    internal string[] BindNativeReferences(string[] references) => bindNativeParameters(references, true).Select(reference => reference ?? "").ToArray();
    internal bool NativeHasBooleanRule(string reference) => hasBooleanRule(reference);
    internal JsonFieldValidationContext ForNativeRule(JsonValidationRule rule, string name, string?[] parameters, bool nullable)
    {
        var bound = bindNativeParameters(parameters, rule.IsDependent);
        if (rule.NativeMessageClass is not null) name = rule.MessageName ?? name;
        return new JsonFieldValidationContext(Attribute, Value, Input, bound, Errors, message => formatNative(name, message, bound, rule.NativeMessageClass),
            validateNested, nullable, NativeValue, NativeInput, formatNative, bindNativeParameters, hasBooleanRule, NativeAttribute, NativeDateComparison, NativeDistinct, ExcludeNative, NativeDatabase, nativeClassOverride)
        { ValidateNativeBranch = ValidateNativeBranch, ValidateNativeBranchAsync = ValidateNativeBranchAsync, ValidateNestedAsync = ValidateNestedAsync, ResolveCurrentPassword = ResolveCurrentPassword,
            ValidateJsonBranch = ValidateJsonBranch, ValidateJsonBranchAsync = ValidateJsonBranchAsync };
    }
    internal void FailNative(string name, string message, params string?[] parameters)
    {
        HasFailed = true;
        Errors.Add(Attribute, formatNative(name, message, parameters, null));
    }
    internal bool IsNullable { get; }
    internal bool HasFailed { get; private set; }

    internal MessageBag ValidateUsing(JsonValidator validator) => validateNested(validator);
    internal ValueTask<MessageBag> ValidateUsingAsync(JsonValidator validator, CancellationToken cancellationToken) => ValidateNestedAsync!(validator, cancellationToken);
    internal void ForwardNativeClass(MessageBag messages, string name, string messageClass)
    {
        if (messages.Count == 0) return;
        if (nativeClassOverride(name, messageClass) is { } message) { HasFailed = true; Errors.Add(Attribute, message); }
        else Forward(messages);
    }
    internal void Forward(MessageBag messages)
    {
        foreach (var message in messages.All())
        {
            HasFailed = true;
            Errors.Add(Attribute, message);
        }
    }

    /// <summary>Returns a dotted or escaped literal field reference, or Undefined when missing.</summary>
    public JsonElement GetValue(string attribute) => JsonValidator.ReadAttribute(Input, attribute);

    /// <summary>Adds a failure for this attribute. The :attribute placeholder uses its concrete display name.</summary>
    public void Fail(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        HasFailed = true;
        Errors.Add(Attribute, format(message));
    }
}
