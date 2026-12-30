using System.Security.Claims;
using LaravelDotnet.Auth;
using LaravelDotnet.Events;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// AuthAccessGateTest::testPolicyClassesCanBeDefinedToHandleChecksForGivenClassName.
public sealed class TypePolicyAuthorizationTests
{
    private class Post;
    private sealed class Article : Post;
    private sealed class Policy<T> : IAuthorizationPolicy<T>
    {
        public int TypeCalls { get; private set; }
        public int InstanceCalls { get; private set; }
        public bool? Override { get; set; }
        public Type? ResourceType { get; private set; }
        public IReadOnlyList<object?>? Arguments { get; private set; }
        public AuthorizationResponse? Result { get; set; } = AuthorizationResponse.Allow();
        public bool? BeforeType(ClaimsPrincipal? user, string ability, Type resourceType) => Override;
        public AuthorizationResponse? AuthorizeType(ClaimsPrincipal? user, string ability, Type resourceType, IReadOnlyList<object?> arguments)
        { TypeCalls++; ResourceType = resourceType; Arguments = arguments; return Result; }
        public AuthorizationResponse? Authorize(ClaimsPrincipal? user, string ability, T resource, IReadOnlyList<object?> arguments)
        { InstanceCalls++; return AuthorizationResponse.Allow(); }
    }
    private sealed class TypeOnlyPolicy : IAuthorizationPolicy<Post>
    {
        public AuthorizationResponse? AuthorizeType(ClaimsPrincipal? user, string ability, Type resourceType, IReadOnlyList<object?> arguments) =>
            ability == "create" && arguments.FirstOrDefault() is true ? AuthorizationResponse.Allow() : null;
    }
    private static ClaimsPrincipal Principal() => new(new ClaimsIdentity([], "web"));
    [Fact]
    public void TypeChecksStripSelectorAndPassAdditionalArgumentsToPolicy()
    {
        var policy = new Policy<Post>(); var gate = new Gate(Principal).Policy(policy);
        Assert.True(gate.Allows("create", typeof(Post), true, "tenant"));
        Assert.Equal(typeof(Post), policy.ResourceType); Assert.Equal(new object?[] { true, "tenant" }, policy.Arguments);
        Assert.Equal(1, policy.TypeCalls); Assert.Equal(0, policy.InstanceCalls);
        Assert.True(gate.Allows("update", new Post())); Assert.Equal(1, policy.InstanceCalls);
    }
    [Fact]
    public void TypeOnlyPoliciesNeedNotImplementInstanceAuthorization()
    {
        var gate = new Gate(Principal).Policy(new TypeOnlyPolicy());
        Assert.True(gate.Allows("create", typeof(Post), true));
        Assert.False(gate.Allows("create", typeof(Post), false)); Assert.False(gate.Allows("update", new Post()));
    }
    [Fact]
    public void AssignablePoliciesReceiveRequestedTypeAndExactRegistrationsWin()
    {
        var basePolicy = new Policy<Post>(); var exactPolicy = new Policy<Article>();
        var gate = new Gate(Principal).Policy(basePolicy);
        Assert.True(gate.Allows("create", typeof(Article))); Assert.Equal(typeof(Article), basePolicy.ResourceType);
        gate.Policy(exactPolicy); Assert.True(gate.Allows("create", typeof(Article)));
        Assert.Equal(1, basePolicy.TypeCalls); Assert.Equal(1, exactPolicy.TypeCalls);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TypeBeforeCanOverrideWithoutCallingTypeAuthorization(bool allowed)
    {
        var policy = new Policy<Post> { Override = allowed }; var gate = new Gate(Principal).Policy(policy);
        Assert.Equal(allowed, gate.Allows("create", typeof(Post))); Assert.Equal(0, policy.TypeCalls);
    }
    [Fact]
    public void GuestsRequirePolicyOptInAndForUserPreservesRegistration()
    {
        var policy = new Policy<Post>(); var gate = new Gate(Principal).Policy(policy).ForUser(null);
        Assert.False(gate.Allows("create", typeof(Post))); Assert.Equal(0, policy.TypeCalls);
        gate.Policy(policy, allowGuests: true); Assert.True(gate.Allows("create", typeof(Post))); Assert.Equal(1, policy.TypeCalls);
    }
    [Fact]
    public void NullPolicyDecisionFallsBackToNamedAbilityWithOriginalArguments()
    {
        var policy = new Policy<Post> { Result = null }; var gate = new Gate(Principal).Policy(policy);
        gate.Define("create", (_, arguments) => arguments[0] is Type type && type == typeof(Post) && arguments[1] is true);
        Assert.True(gate.Allows("create", typeof(Post), true)); Assert.Equal(1, policy.TypeCalls);
    }
    [Fact]
    public void TypeChecksPreserveResponseAndGlobalHookEventOrdering()
    {
        var response = AuthorizationResponse.DenyAsNotFound("hidden", "code"); var policy = new Policy<Post> { Result = response };
        var events = new EventDispatcher(); GateEvaluated? evaluated = null;
        events.Listen<GateEvaluated>(message => { evaluated = message; });
        var gate = new Gate(Principal, events).Policy(policy); var after = 0;
        gate.After((_, _, result, arguments) => { Assert.Equal(after > 0, result); Assert.Equal(typeof(Post), arguments[0]); after++; return true; });
        Assert.Same(response, gate.Inspect("create", typeof(Post))); Assert.Equal(1, after);
        Assert.NotNull(evaluated); Assert.Same(response, evaluated.Result); Assert.Equal(typeof(Post), evaluated.Arguments[0]);
        gate.Before((_, _, _) => true); Assert.True(gate.Allows("create", typeof(Post))); Assert.Equal(1, policy.TypeCalls);
    }
}
