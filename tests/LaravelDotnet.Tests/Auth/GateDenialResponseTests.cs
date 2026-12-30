using System.Security.Claims;
using LaravelDotnet.Auth;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// AuthAccessGateTest default denial, ForUser preservation and caught policy exception cases.
public sealed class GateDenialResponseTests
{
    private sealed record Resource;
    private sealed class ThrowingPolicy(AuthorizationResponse response) : IAuthorizationPolicy<Resource>
    {
        public AuthorizationResponse? Authorize(ClaimsPrincipal? user, string ability, Resource resource, IReadOnlyList<object?> arguments) =>
            throw new AuthorizationDeniedException(response);
    }
    private static Gate NewGate() => new(() => new ClaimsPrincipal(new ClaimsIdentity([], "web")));
    [Fact]
    public void DefaultDenialAppliesToFalseAndMissingAbilitiesAndPreservesMetadata()
    {
        var response = AuthorizationResponse.DenyAsNotFound("not_found", "xyz");
        var gate = NewGate().Define("denied", (_, _) => false).DefaultDenialResponse(response);
        Assert.Same(response, gate.Inspect("denied")); Assert.Same(response, gate.Inspect("missing"));
        var error = Assert.Throws<AuthorizationDeniedException>(() => gate.Authorize("denied"));
        Assert.Equal(404, error.Status); Assert.Equal("not_found", error.Message); Assert.Equal("xyz", error.Response.Code);
        Assert.True(gate.Denies("denied")); Assert.False(gate.Allows("denied"));
    }
    [Fact]
    public void ExplicitResponsesAndAllowsBypassDefaultDenial()
    {
        var explicitDenial = AuthorizationResponse.Deny("specific", "specific-code");
        var gate = NewGate().DefaultDenialResponse(AuthorizationResponse.DenyAsNotFound("default"));
        gate.Define("denied", (_, _) => explicitDenial).Define("allowed", (_, _) => true);
        Assert.Same(explicitDenial, gate.Inspect("denied")); Assert.True(gate.Inspect("allowed").Allowed);
    }
    [Fact]
    public void ForUserCopiesDefaultWithoutSharingLaterConfigurationChanges()
    {
        var original = AuthorizationResponse.DenyAsNotFound("original");
        var gate = NewGate().DefaultDenialResponse(original).Define("denied", (_, _) => false, allowGuests: true);
        var copy = gate.ForUser(null); gate.DefaultDenialResponse(AuthorizationResponse.Deny("changed"));
        Assert.Same(original, copy.Inspect("denied")); Assert.Equal("changed", gate.Inspect("denied").Message);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BeforeAndAfterBooleanDenialsUseDefaultResponse(bool before)
    {
        var response = AuthorizationResponse.DenyAsNotFound(); var gate = NewGate().DefaultDenialResponse(response);
        if (before) gate.Before((_, _, _) => false); else gate.After((_, _, _, _) => false);
        Assert.Same(response, gate.Inspect("missing"));
    }
    [Fact]
    public void AfterHooksObserveRawDecisionsBeforeDefaultIsApplied()
    {
        var observed = new List<bool?>(); var gate = NewGate().DefaultDenialResponse(AuthorizationResponse.DenyAsNotFound());
        gate.Define("denied", (_, _) => false); gate.After((_, _, result, _) => { observed.Add(result); return true; });
        Assert.False(gate.Allows("denied")); Assert.True(gate.Allows("missing"));
        Assert.Equal(new bool?[] { false, null }, observed);
    }
    [Fact]
    public void RawPreservesBooleanResponseAndUndecidedResults()
    {
        var response = AuthorizationResponse.Deny("explicit"); var gate = NewGate();
        gate.Define("false", (_, _) => false).Define("true", (_, _) => true).Define("response", (_, _) => response);
        Assert.Equal(false, gate.Raw("false")); Assert.Equal(true, gate.Raw("true"));
        Assert.Same(response, gate.Raw("response")); Assert.Null(gate.Raw("missing"));
    }
    [Fact]
    public void PolicyAuthorizationExceptionsBecomeInspectionResponsesButRawStillThrows()
    {
        var response = AuthorizationResponse.DenyAsNotFound("hidden", "code");
        var gate = NewGate().Policy(new ThrowingPolicy(response)); var resource = new Resource();
        Assert.Same(response, gate.Inspect("create", resource)); Assert.False(gate.Allows("create", resource));
        Assert.Same(response, Assert.Throws<AuthorizationDeniedException>(() => gate.Raw("create", resource)).Response);
        Assert.Same(response, Assert.Throws<AuthorizationDeniedException>(() => gate.Authorize("create", resource)).Response);
    }
    [Fact]
    public void UnexpectedErrorsAreNotConvertedToDenials()
    {
        var gate = NewGate(); gate.Before((_, _, _) => throw new InvalidOperationException("failure"));
        Assert.Equal("failure", Assert.Throws<InvalidOperationException>(() => gate.Inspect("view")).Message);
    }
    [Fact]
    public void InlineAuthorizationIgnoresDefaultDenial()
    {
        var gate = NewGate().DefaultDenialResponse(AuthorizationResponse.DenyAsNotFound("default"));
        var error = Assert.Throws<AuthorizationDeniedException>(() => gate.AllowIf(false, "inline"));
        Assert.Equal("inline", error.Message); Assert.Equal(403, error.Status);
    }
}
