using System.Security.Claims;
using LaravelDotnet.Auth;
using LaravelDotnet.Events;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// Gate::raw dispatches GateEvaluated after after-hooks and before Inspect normalization.
public sealed class GateEvaluatedTests
{
    private static ClaimsPrincipal Principal() => new(new ClaimsIdentity([], "web"));
    [Fact]
    public void DispatchesAfterHooksWithOriginalPrincipalAndArgumentSnapshot()
    {
        var events = new EventDispatcher(); var observed = new List<string>(); var principal = Principal();
        GateEvaluated? message = null;
        events.Listen<GateEvaluated>(value => { message = value; observed.Add("event"); });
        var gate = new Gate(() => principal, events);
        gate.Before((_, _, _) => { observed.Add("before"); return null; });
        gate.Define("view", (_, _) => { observed.Add("ability"); return false; });
        gate.After((_, _, _, _) => { observed.Add("after"); return true; });
        object?[] arguments = ["original", 42];
        Assert.False(gate.Allows("view", arguments)); arguments[0] = "changed";
        Assert.Equal(new[] { "before", "ability", "after", "event" }, observed);
        Assert.NotNull(message); Assert.Same(principal, message.User); Assert.Equal("view", message.Ability);
        Assert.Equal(false, message.Result); Assert.Equal(new object?[] { "original", 42 }, message.Arguments);
        Assert.Throws<NotSupportedException>(() => ((IList<object?>)message.Arguments)[0] = "mutation");
    }
    [Fact]
    public void ReportsUndecidedRawResultBeforeApplyingDefaultDenial()
    {
        var events = new EventDispatcher(); GateEvaluated? message = null;
        events.Listen<GateEvaluated>(value => { message = value; });
        var response = AuthorizationResponse.DenyAsNotFound(); var gate = new Gate(() => null, events).DefaultDenialResponse(response);
        Assert.Same(response, gate.Inspect("unknown")); Assert.NotNull(message);
        Assert.Null(message.User); Assert.Null(message.Result); Assert.Empty(message.Arguments);
    }
    [Fact]
    public void PreservesExplicitResponseAndDispatchesBeforeAuthorizeThrows()
    {
        var events = new EventDispatcher(); var messages = new List<GateEvaluated>(); events.Listen<GateEvaluated>(messages.Add);
        var response = AuthorizationResponse.DenyAsNotFound(); var gate = new Gate(() => Principal(), events).Define("hidden", (_, _) => response);
        Assert.Throws<AuthorizationDeniedException>(() => gate.Authorize("hidden"));
        Assert.Same(response, Assert.Single(messages).Result);
    }
    [Fact]
    public void BeforeOverridesAndAfterFallbackStillDispatch()
    {
        var events = new EventDispatcher(); var messages = new List<GateEvaluated>(); events.Listen<GateEvaluated>(messages.Add);
        var gate = new Gate(() => null, events).Before((_, ability, _) => ability == "override" ? false : null)
            .After((_, _, _, _) => true);
        Assert.Equal(false, gate.Raw("override")); Assert.Equal(true, gate.Raw("fallback"));
        Assert.Equal(new object?[] { false, true }, messages.Select(value => value.Result));
    }
    [Fact]
    public void ForUserRetainsDispatcherAndUsesSelectedUser()
    {
        var events = new EventDispatcher(); GateEvaluated? message = null; events.Listen<GateEvaluated>(value => { message = value; });
        var principal = Principal(); var gate = new Gate(() => null, events).ForUser(principal);
        gate.Inspect("unknown"); Assert.NotNull(message); Assert.Same(principal, message.User);
    }
    [Fact]
    public void InlineChecksAndEvaluationExceptionsDoNotEmitCompletedEvent()
    {
        var events = new EventDispatcher(); var count = 0; events.Listen<GateEvaluated>(_ => { count++; });
        var gate = new Gate(() => Principal(), events);
        gate.AllowIf(true); gate.DenyIf(false);
        gate.Define("throw", (Func<ClaimsPrincipal?, IReadOnlyList<object?>, bool>)((_, _) => throw new AuthorizationDeniedException(AuthorizationResponse.Deny())));
        Assert.False(gate.Inspect("throw").Allowed); Assert.Equal(0, count);
    }
    [Fact]
    public void RegisteredAuthorizationGateUsesOptionalServiceDispatcher()
    {
        var events = new EventDispatcher(); var count = 0; events.Listen<GateEvaluated>(_ => { count++; });
        using var services = new ServiceCollection().AddSingleton(events)
            .AddLaravelAuthorization((_, gate) => gate.Define("view", (_, _) => true, allowGuests: true)).BuildServiceProvider();
        using var scope = services.CreateScope(); Assert.True(scope.ServiceProvider.GetRequiredService<Gate>().Allows("view"));
        Assert.Equal(1, count);
    }
}
