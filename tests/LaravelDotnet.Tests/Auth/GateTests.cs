using System.Security.Claims;
using LaravelDotnet.Auth;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

public sealed class GateTests
{
    private sealed record Post(string Owner);
    private sealed class PostPolicy : IAuthorizationPolicy<Post>
    {
        public bool? Before(ClaimsPrincipal? user, string ability, Post resource) =>
            user?.IsInRole("admin") == true ? true : null;
        public AuthorizationResponse? Authorize(ClaimsPrincipal? user, string ability, Post resource, IReadOnlyList<object?> arguments) =>
            ability == "edit" ? (user?.FindFirst("id")?.Value == resource.Owner
                ? AuthorizationResponse.Allow() : AuthorizationResponse.Deny("Owner required")) : null;
    }

    [Fact]
    public void ResolvesTypedPoliciesAndPreservesBeforeOverrides()
    {
        var owner = new ClaimsPrincipal(new ClaimsIdentity([new Claim("id", "1")], "test"));
        var gate = new Gate(() => owner).Policy(new PostPolicy());
        Assert.True(gate.Allows("edit", new Post("1")));
        Assert.Equal("Owner required", gate.Inspect("edit", new Post("2")).Message);
        gate.Define("view", (_, _) => true);
        Assert.True(gate.Allows("view", new Post("2")));
        Assert.False(gate.ForUser(null).Allows("edit", new Post("1")));
        var admin = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "admin")], "test"));
        Assert.True(gate.ForUser(admin).Allows("edit", new Post("2")));
    }

    [Fact]
    public void RunsAfterHooksWithoutOverridingDecidedResults()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity());
        var gate = new Gate(() => user);
        gate.Define("denied", (_, _) => AuthorizationResponse.Deny("Keep this"));
        var seen = new List<bool?>();
        gate.After((_, _, result, _) => { seen.Add(result); return true; });
        Assert.True(gate.Allows("missing"));
        Assert.Equal("Keep this", gate.Inspect("denied").Message);
        Assert.Equal(new bool?[] { null, false }, seen);
        var isolated = gate.ForUser(user);
        isolated.Define("guest", (_, _) => true, allowGuests: true);
        Assert.False(gate.Has("guest"));
        Assert.True(isolated.Check(["missing", "guest"]));
        Assert.True(isolated.Any(["denied", "guest"]));
        Assert.True(isolated.None(["denied"]));
        Assert.True(isolated.Check([]));
        Assert.False(isolated.Any([]));
    }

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
