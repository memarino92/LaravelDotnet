using System.Text.Json;
using LaravelDotnet.Auth;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>Authorizes a submitted value using an existing Gate ability or policy.</summary>
public sealed class CanValidationRule
{
    private readonly Gate gate;
    private readonly string ability;
    private readonly object?[] arguments;

    public CanValidationRule(Gate gate, string ability, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(gate);
        ArgumentException.ThrowIfNullOrEmpty(ability);
        ArgumentNullException.ThrowIfNull(arguments);
        this.gate = gate;
        this.ability = ability;
        this.arguments = arguments.Select(Arr.Copy).ToArray();
    }

    /// <summary>Appends the value after configured arguments and removes PHP-falsey arguments before authorization.</summary>
    public bool Passes(object? value)
    {
        if (value is JsonElement json) value = JsonData.ConvertJson(json);
        return gate.Allows(ability, arguments.Append(value).Where(Arr.Truthy).ToArray());
    }

    /// <summary>Creates a nonimplicit JSON rule with the canonical can message name.</summary>
    public JsonValidationRule ToJsonRule() => new(context =>
    {
        if (!Passes(context.Value)) context.Fail("The :attribute field contains an unauthorized value.");
    }) { MessageName = "can" };
}
