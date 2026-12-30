using System.Security.Claims;
using LaravelDotnet.Auth;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

public sealed class GateTests
{
    [Fact]
    public void EvaluatesAbilitiesAndPreservesDenialResponses()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("id", "1")], "test"));
        var gate = new Gate(() => principal);
        gate.Define("edit", (user, arguments) => user!.FindFirst("id")!.Value == (string)arguments[0]!);
        Assert.True(gate.Allows("edit", "1"));
        Assert.True(gate.Denies("edit", "2"));
        Assert.False(gate.Allows("missing"));
        gate.Define("hidden", (_, _) => AuthorizationResponse.DenyAsNotFound("Missing", "private"));
        var error = Assert.Throws<AuthorizationDeniedException>(() => gate.Authorize("hidden"));
        Assert.Equal(404, error.Status);
        Assert.Equal("private", error.Response.Code);
        Assert.Equal("Missing", error.Message);
    }

    [Fact]
    public void HandlesGuestAbilitiesAndBeforeOverrides()
    {
        var gate = new Gate(() => null);
        gate.Define("private", (_, _) => true);
        gate.Define("public", (_, _) => true, allowGuests: true);
        Assert.False(gate.Allows("private"));
        Assert.True(gate.Allows("public"));
        gate.Before((_, ability, _) => ability == "override" ? true : null);
        Assert.True(gate.Allows("override"));
        Assert.False(gate.Has("override"));
    }
}
