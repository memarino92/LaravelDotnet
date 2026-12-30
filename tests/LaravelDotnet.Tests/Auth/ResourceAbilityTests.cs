using System.Security.Claims;
using LaravelDotnet.Auth;
using LaravelDotnet.Events;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// AuthAccessGateTest::testResourceGatesCanBeDefined/testCustomResourceGatesCanBeDefined.
public sealed class ResourceAbilityTests
{
    private static ClaimsPrincipal Principal() => new(new ClaimsIdentity([], "web"));
    [Fact]
    public void DefaultResourceRegistersFiveOperationsWithOriginalArguments()
    {
        var principal = Principal(); var calls = new List<string>(); var resource = new object();
        var gate = new Gate(() => principal);
        Assert.Same(gate, gate.Resource("test", (user, operation, arguments) =>
        {
            Assert.Same(principal, user); calls.Add(operation);
            if (operation is "update" or "delete") Assert.Same(resource, Assert.Single(arguments));
            else Assert.Empty(arguments);
            return true;
        }));
        Assert.True(gate.Has(new[] { "test.viewAny", "test.view", "test.create", "test.update", "test.delete" }));
        Assert.True(gate.Allows("test.viewAny")); Assert.True(gate.Allows("test.view")); Assert.True(gate.Allows("test.create"));
        Assert.True(gate.Allows("test.update", resource)); Assert.True(gate.Allows("test.delete", resource));
        Assert.Equal(new[] { "viewAny", "view", "create", "update", "delete" }, calls);
        Assert.False(gate.Has("test.restore"));
    }
    [Fact]
    public void CustomMappingsReplaceDefaultsAndAreCapturedAtRegistration()
    {
        var mapping = new Dictionary<string, string> { ["ability1"] = "foo", ["ability2"] = "bar" };
        var calls = new List<string>(); var gate = new Gate(Principal).Resource("test", (_, method, _) => { calls.Add(method); return true; }, mapping);
        mapping["ability1"] = "changed"; mapping["later"] = "later";
        Assert.True(gate.Check(new[] { "test.ability1", "test.ability2" }));
        Assert.Equal(new[] { "foo", "bar" }, calls); Assert.False(gate.Has("test.view")); Assert.False(gate.Has("test.later"));
    }
    [Fact]
    public void EmptyMappingUsesLaravelDefaults()
    {
        var gate = new Gate(Principal).Resource("posts", (_, _, _) => true, new Dictionary<string, string>());
        Assert.True(gate.Has("posts.viewAny")); Assert.True(gate.Has("posts.delete"));
    }
    [Fact]
    public void BooleanAndExplicitResponseCallbacksRetainDenialSemantics()
    {
        var fallback = AuthorizationResponse.DenyAsNotFound("default"); var explicitResponse = AuthorizationResponse.Deny("specific", "code");
        var gate = new Gate(Principal).DefaultDenialResponse(fallback).Resource("plain", (_, _, _) => false)
            .Resource("response", (_, _, _) => explicitResponse);
        Assert.Same(fallback, gate.Inspect("plain.update")); Assert.Same(explicitResponse, gate.Inspect("response.update"));
    }
    [Fact]
    public void GuestSettingsAndForUserCopiesUseOrdinaryAbilityRules()
    {
        var count = 0; var gate = new Gate(Principal).Resource("private", (_, _, _) => { count++; return true; });
        var guest = gate.ForUser(null); Assert.False(guest.Allows("private.view")); Assert.Equal(0, count);
        guest.Resource("public", (_, _, _) => true, allowGuests: true); Assert.True(guest.Allows("public.view"));
        Assert.False(gate.Has("public.view"));
    }
    [Fact]
    public void GlobalHooksAndEventsUsePrefixedAbilityNames()
    {
        var events = new EventDispatcher(); var names = new List<string>(); events.Listen<GateEvaluated>(message => { names.Add(message.Ability); });
        var gate = new Gate(Principal, events).Resource("posts", (_, _, _) => false);
        gate.Before((_, name, _) => name == "posts.create" ? true : null);
        Assert.True(gate.Allows("posts.create")); Assert.False(gate.Allows("posts.update"));
        Assert.Equal(new[] { "posts.create", "posts.update" }, names);
    }
    [Fact]
    public void LaterDefinitionsOverrideIndividualResourceAbilities()
    {
        var gate = new Gate(Principal).Resource("posts", (_, _, _) => false).Define("posts.view", (_, _) => true);
        Assert.True(gate.Allows("posts.view")); Assert.False(gate.Allows("posts.update"));
    }
    [Fact]
    public void InvalidMappingsDoNotPartiallyRegisterAbilities()
    {
        var gate = new Gate(Principal);
        Assert.Throws<ArgumentException>(() => gate.Resource("posts", (_, _, _) => true,
            new Dictionary<string, string> { ["view"] = "view", ["create"] = "" }));
        Assert.False(gate.Has("posts.view"));
    }
}
