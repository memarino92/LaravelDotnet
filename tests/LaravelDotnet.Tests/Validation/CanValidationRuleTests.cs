using System.Security.Claims;
using System.Text.Json;
using LaravelDotnet.Auth;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// Pinned ValidationRuleCanTest, with additional Gate integration coverage.
public sealed class CanValidationRuleTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AuthorizesSubmittedValueAndUsesCanonicalMessages(bool allowed)
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity("test"));
        var gate = new Gate(() => principal).Define("update-company", (user, values) =>
        {
            Assert.Same(principal, user);
            Assert.Equal("1", Assert.Single(values));
            return allowed;
        });
        using var input = JsonDocument.Parse("{\"company\":\"1\"}");
        var validator = Validator(new CanValidationRule(gate, "update-company"));
        var errors = validator.Validate(input.RootElement);
        Assert.Equal(!allowed, errors.Has("company"));
        if (!allowed) Assert.Equal("The company field contains an unauthorized value.", errors.First("company"));
        var custom = Validator(new CanValidationRule(gate, "update-company"), options =>
            options.Messages["company.can"] = "You cannot select :attribute.");
        if (!allowed) Assert.Equal("You cannot select company.", custom.Validate(input.RootElement).First("company"));
    }

    [Fact]
    public void PreservesTypeResourceAndExtraArgumentOrder()
    {
        var model = new object();
        var gate = new Gate(() => new ClaimsPrincipal()).Define("update-company", (_, values) =>
        {
            Assert.Equal(3, values.Count);
            Assert.Equal(typeof(Company), values[0]);
            Assert.Same(model, values[1]);
            Assert.Equal("1", values[2]);
            return true;
        });
        var arguments = new object?[] { typeof(Company), model };
        var rule = new CanValidationRule(gate, "update-company", arguments);
        arguments[0] = "changed";
        using var input = JsonDocument.Parse("{\"company\":\"1\"}");
        Assert.Equal(0, Validator(rule).Validate(input.RootElement).Count);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("false")]
    [InlineData("0")]
    [InlineData("\"0\"")]
    [InlineData("[]")]
    [InlineData("{}")]
    public void FiltersFalseyValuesAndArgumentsLikeLaravel(string json)
    {
        var gate = new Gate(() => new ClaimsPrincipal()).Define("check", (_, values) =>
        {
            Assert.Equal("kept", Assert.Single(values));
            return true;
        });
        var rule = new CanValidationRule(gate, "check", null, false, 0, "0", "", Array.Empty<int>(), "kept");
        using var value = JsonDocument.Parse(json);
        Assert.True(rule.Passes(value.RootElement));
    }

    [Fact]
    public void MissingBlankAndNullableFieldsSkipGateAndUnknownAbilityFails()
    {
        var calls = 0;
        var gate = new Gate(() => new ClaimsPrincipal()).Define("check", (_, _) => { calls++; return false; });
        foreach (var json in new[] { "{}", "{\"company\":\"\"}", "{\"company\":null}" })
        {
            using var input = JsonDocument.Parse(json);
            Assert.Equal(0, Validator(new CanValidationRule(gate, "check"), declaration: "nullable|allowed").Validate(input.RootElement).Count);
        }
        Assert.Equal(0, calls);
        Assert.False(new CanValidationRule(gate, "unknown").Passes(1));
    }

    [Fact]
    public void GateStillResolvesCurrentUserAndHonorsDenialResponses()
    {
        ClaimsPrincipal? user = null;
        var gate = new Gate(() => user).Define("check", (_, _) => AuthorizationResponse.Deny("Policy detail"));
        var rule = new CanValidationRule(gate, "check");
        Assert.False(rule.Passes(1));
        user = new ClaimsPrincipal();
        gate.Define("check", (_, _) => true);
        Assert.True(rule.Passes(1));
        gate.Define("check", (_, _) => AuthorizationResponse.Deny("Policy detail"));
        using var input = JsonDocument.Parse("{\"company\":1}");
        Assert.Equal("The company field contains an unauthorized value.", Validator(rule).Validate(input.RootElement).First("company"));
    }

    [Fact]
    public void ResolvesPoliciesAndGuestPermissionsThroughGate()
    {
        var gate = new Gate(() => new ClaimsPrincipal()).Policy(new CompanyPolicy());
        Assert.True(new CanValidationRule(gate, "select", new Company()).Passes("1"));
        Assert.False(new CanValidationRule(gate, "select", new Company()).Passes("2"));
        var guests = new Gate(() => null).Define("select", (_, _) => true, allowGuests: true);
        Assert.True(new CanValidationRule(guests, "select").Passes("1"));
    }

    private sealed class Company;
    private sealed class CompanyPolicy : IAuthorizationPolicy<Company>
    {
        public AuthorizationResponse? Authorize(ClaimsPrincipal? user, string ability, Company resource, IReadOnlyList<object?> arguments) =>
            ability == "select" && arguments.Count == 1 && Equals(arguments[0], "1")
                ? AuthorizationResponse.Allow() : AuthorizationResponse.Deny();
    }
    private static JsonValidator Validator(CanValidationRule rule, Action<JsonValidationOptions>? configure = null, string declaration = "allowed") =>
        new(new Dictionary<string, string> { ["company"] = declaration }, options =>
        {
            options.CustomRules["allowed"] = rule.ToJsonRule();
            configure?.Invoke(options);
        });
}
