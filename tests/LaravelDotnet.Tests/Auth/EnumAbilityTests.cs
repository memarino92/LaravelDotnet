using System.Runtime.Serialization;
using System.Security.Claims;
using LaravelDotnet.Auth;
using LaravelDotnet.Events;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// AuthAccessGateTest backed enum and ability collection cases.
public sealed class EnumAbilityTests
{
    private enum Ability { [EnumMember(Value = "view-dashboard")] ViewDashboard, [EnumMember(Value = "update")] Update, Delete }
    private static Gate NewGate() => new(() => new ClaimsPrincipal(new ClaimsIdentity([], "web")));
    [Fact]
    public void EnumAndStringNamesShareRegistrationsAndResponseEvaluation()
    {
        var gate = NewGate().Define(Ability.ViewDashboard, (_, _) => true);
        Assert.True(gate.Allows("view-dashboard")); Assert.True(gate.Allows(Ability.ViewDashboard));
        Assert.True(gate.Has(Ability.ViewDashboard)); Assert.Equal(true, gate.Raw(Ability.ViewDashboard));
        Assert.True(gate.Inspect(Ability.ViewDashboard).Allowed); Assert.True(gate.Authorize(Ability.ViewDashboard).Allowed);
        gate.Define("view-dashboard", (_, _) => false); Assert.True(gate.Denies(Ability.ViewDashboard));
        Assert.Throws<AuthorizationDeniedException>(() => gate.Authorize(Ability.ViewDashboard));
        var response = AuthorizationResponse.DenyAsNotFound(); gate.Define(Ability.Update, (_, _) => response);
        Assert.Same(response, gate.Inspect("update"));
    }
    [Fact]
    public void UnannotatedEnumUsesMemberNameAndArgumentsReachCallback()
    {
        var gate = NewGate().Define(Ability.Delete, (_, arguments) => arguments[0] is 42);
        Assert.True(gate.Check(Ability.Delete, 42)); Assert.True(gate.Any(Ability.Delete, 42)); Assert.True(gate.None(Ability.Delete, 7));
        Assert.True(gate.Allows("Delete", 42)); Assert.False(gate.Allows("delete", 42));
        Assert.True(gate.Check("Delete", 42)); Assert.True(gate.Any("Delete", 42)); Assert.True(gate.None("Delete", 7));
    }
    [Fact]
    public void TypedAndMixedCollectionsUseAllAnyAndNoneSemantics()
    {
        var gate = NewGate().Define(Ability.ViewDashboard, (_, _) => true).Define(Ability.Update, (_, _) => true).Define(Ability.Delete, (_, _) => false);
        Ability[] allowed = [Ability.ViewDashboard, Ability.Update]; object[] mixed = ["view-dashboard", Ability.Update];
        Assert.True(gate.Has(allowed)); Assert.True(gate.Has(mixed)); Assert.True(gate.Has(new[] { "view-dashboard", "update" }));
        Assert.True(gate.Check(allowed)); Assert.True(gate.Allows(mixed)); Assert.False(gate.Denies(allowed));
        Assert.True(gate.Any(new[] { Ability.Delete, Ability.Update })); Assert.False(gate.None(mixed));
        Assert.False(gate.Check(new object[] { Ability.ViewDashboard, "missing" }));
        Assert.True(gate.Denies(new object[] { Ability.ViewDashboard, "missing" }));
        Assert.False(gate.Has(new object[] { Ability.ViewDashboard, "missing" }));
        Assert.True(gate.None(new[] { Ability.Delete }));
    }
    [Fact]
    public void EmptyCollectionsRetainVacuousTruth()
    {
        var gate = NewGate(); var empty = Array.Empty<Ability>();
        Assert.True(gate.Has(empty)); Assert.True(gate.Check(empty)); Assert.True(gate.Allows(empty));
        Assert.False(gate.Denies(empty)); Assert.False(gate.Any(empty)); Assert.True(gate.None(empty));
        Assert.True(gate.Has(Array.Empty<object>()));
    }
    [Fact]
    public void HooksAndEventsReceiveNormalizedAbilityName()
    {
        var events = new EventDispatcher(); var names = new List<string>();
        events.Listen<GateEvaluated>(message => { names.Add(message.Ability); });
        var gate = new Gate(() => null, events).Define(Ability.ViewDashboard, (_, _) => true, allowGuests: true);
        gate.Before((_, name, _) => { names.Add(name); return null; }); gate.After((_, name, _, _) => { names.Add(name); return null; });
        Assert.True(gate.Allows(Ability.ViewDashboard)); Assert.Equal(new[] { "view-dashboard", "view-dashboard", "view-dashboard" }, names);
    }
    [Fact]
    public void InvalidEnumValuesAndInvalidMixedTypesAreRejected()
    {
        var gate = NewGate(); Assert.Throws<ArgumentException>(() => gate.Allows((Ability)999));
        Assert.Throws<ArgumentException>(() => gate.Check(new object[] { 123 }));
    }
    [Fact]
    public void CollectionChecksShortCircuitWithoutEnumeratingLaterAbilities()
    {
        var gate = NewGate().Define(Ability.ViewDashboard, (_, _) => true);
        IEnumerable<object> Values() { yield return Ability.ViewDashboard; throw new InvalidOperationException("should short circuit"); }
        Assert.True(gate.Any(Values())); Assert.False(gate.None(Values()));
    }
}
