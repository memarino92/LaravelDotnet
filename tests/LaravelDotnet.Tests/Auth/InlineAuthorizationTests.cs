using System.Security.Claims;
using LaravelDotnet.Auth;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// AuthAccessGateTest::testAllowIf* and testDenyIf* pinned inline authorization cases.
public sealed class InlineAuthorizationTests
{
    private static ClaimsPrincipal Principal() => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "1")], "web"));
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void BooleanConditionsAuthorizeOrThrowWithMetadata(bool allow, bool condition)
    {
        var gate = new Gate(() => null);
        AuthorizationResponse Run() => allow ? gate.AllowIf(condition, "message", "code") : gate.DenyIf(condition, "message", "code");
        if (allow == condition)
        {
            var response = Run(); Assert.True(response.Allowed); Assert.Equal("message", response.Message); Assert.Equal("code", response.Code);
        }
        else
        {
            var error = Assert.Throws<AuthorizationDeniedException>(Run);
            Assert.Equal("message", error.Message); Assert.Equal("code", error.Response.Code); Assert.Equal(403, error.Status);
        }
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CallbacksReceiveResolvedUserAndBypassAbilityHooks(bool allow)
    {
        var principal = Principal(); var resolutions = 0;
        var gate = new Gate(() => { resolutions++; return principal; });
        gate.Before((_, _, _) => throw new InvalidOperationException("before"));
        gate.After((_, _, _, _) => throw new InvalidOperationException("after"));
        gate.Define("ignored", (Func<ClaimsPrincipal?, IReadOnlyList<object?>, bool>)((_, _) => throw new InvalidOperationException("ability")));
        Func<ClaimsPrincipal?, bool> callback = candidate => { Assert.Same(principal, candidate); return allow; };
        var result = allow ? gate.AllowIf(callback, "yes", 12) : gate.DenyIf(callback, "yes", 12);
        Assert.True(result.Allowed); Assert.Equal("yes", result.Message); Assert.Equal(12, result.Code); Assert.Equal(1, resolutions);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GuestCallbacksAreNotInvokedUnlessExplicitlyAllowed(bool allow)
    {
        var gate = new Gate(() => null); var calls = 0;
        Func<ClaimsPrincipal?, bool> callback = principal => { Assert.Null(principal); calls++; return allow; };
        var error = Assert.Throws<AuthorizationDeniedException>(() => allow ? gate.AllowIf(callback, "guest", "code") : gate.DenyIf(callback, "guest", "code"));
        Assert.Equal("guest", error.Message); Assert.Equal("code", error.Response.Code); Assert.Equal(0, calls);
        var result = allow ? gate.AllowIf(callback, allowGuests: true) : gate.DenyIf(callback, allowGuests: true);
        Assert.True(result.Allowed); Assert.Equal(1, calls);
    }
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void ExplicitResponsesAreNeverInvertedAndRetainIdentityAndStatus(bool allow, bool allowed)
    {
        var response = allowed ? AuthorizationResponse.Allow("original", "code") : AuthorizationResponse.DenyAsNotFound("hidden", "missing");
        var gate = new Gate(() => Principal());
        AuthorizationResponse Direct() => allow ? gate.AllowIf(response) : gate.DenyIf(response);
        AuthorizationResponse Callback() => allow ? gate.AllowIf(_ => response, "ignored", "ignored") : gate.DenyIf(_ => response, "ignored", "ignored");
        if (allowed) { Assert.Same(response, Direct()); Assert.Same(response, Callback()); }
        else
        {
            Assert.Same(response, Assert.Throws<AuthorizationDeniedException>(Direct).Response);
            var error = Assert.Throws<AuthorizationDeniedException>(Callback);
            Assert.Same(response, error.Response); Assert.Equal(404, error.Status); Assert.Equal("hidden", error.Message);
        }
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ResponseCallbacksAlsoRequireGuestOptIn(bool allow)
    {
        var gate = new Gate(() => null); var calls = 0;
        Func<ClaimsPrincipal?, AuthorizationResponse> callback = principal => { calls++; Assert.Null(principal); return AuthorizationResponse.Allow(); };
        Assert.Throws<AuthorizationDeniedException>(() => allow ? gate.AllowIf(callback) : gate.DenyIf(callback)); Assert.Equal(0, calls);
        Assert.True((allow ? gate.AllowIf(callback, allowGuests: true) : gate.DenyIf(callback, allowGuests: true)).Allowed); Assert.Equal(1, calls);
    }
    [Fact]
    public void ForUserUsesTheRequestedPrincipalForInlineChecks()
    {
        var principal = Principal(); var gate = new Gate(() => throw new InvalidOperationException("original resolver"));
        Assert.True(gate.ForUser(principal).AllowIf(candidate => ReferenceEquals(candidate, principal)).Allowed);
    }
    [Fact]
    public void CallbackErrorsPropagate()
    {
        var gate = new Gate(() => Principal());
        Func<ClaimsPrincipal?, bool> callback = _ => throw new InvalidOperationException("condition failed");
        Assert.Equal("condition failed", Assert.Throws<InvalidOperationException>(() => gate.AllowIf(callback)).Message);
    }
}
