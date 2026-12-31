using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class AsyncValidationTests
{
    [Fact]
    public async Task AwaitsRulesBeforeBailStopAndOrderedAfterCallbacks()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var trace = new List<string>();
        var validator = new JsonValidator(new Dictionary<string, string> { ["first"] = "bail|remote|later", ["second"] = "later" }, options =>
        {
            options.StopOnFirstFailure = true;
            options.CustomRules["remote"] = JsonValidationRule.Async(async (context, token) =>
            {
                trace.Add("start"); entered.SetResult(); await release.Task.WaitAsync(token);
                trace.Add("end"); context.Fail("Remote rejection for :attribute.");
            });
            options.CustomRules["later"] = new JsonValidationRule(_ => throw new InvalidOperationException("Must stop."));
            options.After.Add(_ => trace.Add("after"));
            options.AfterAsync.Add(async (context, token) => { await Task.Yield(); token.ThrowIfCancellationRequested(); trace.Add("after-async"); context.Errors.Add("final", "After rejection."); });
        });
        using var input = JsonDocument.Parse("{\"first\":1,\"second\":2}");
        var pending = validator.ValidateAsync(input.RootElement).AsTask();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(pending.IsCompleted); Assert.Equal(new[] { "start" }, trace);
        release.SetResult(); var errors = await pending;
        Assert.Equal(new[] { "Remote rejection for first.", "After rejection." }, errors.All());
        Assert.Equal(new[] { "start", "end", "after", "after-async" }, trace);
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task CancellationFlowsThroughNestedFactoriesAndSkipsAfterCallbacks(bool native)
    {
        using var cancellation = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var never = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var after = 0;
        var rule = JsonValidationRule.Async(async (_, token) => { Assert.Equal(cancellation.Token, token); entered.SetResult(); await never.Task.WaitAsync(token); });
        var schema = new Dictionary<string, object?> { ["items.*"] = new ForEachValidationRule(_ => new object[] { new AnyOfValidationRule().Or(rule) }) };
        using var input = JsonDocument.Parse("{\"items\":[\"value\"]}");
        Task pending;
        if (native) pending = new FileValidator(schema).ValidateAsync(new Dictionary<string, object?> { ["items"] = new[] { "value" } }, cancellation.Token).AsTask();
        else pending = new JsonValidator(schema, options => options.After.Add(_ => after++)).ValidateAsync(input.RootElement, cancellation.Token).AsTask();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10)); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending); Assert.Equal(0, after);
    }

    [Fact]
    public void SynchronousApisRejectAsyncWorkWithoutStartingIt()
    {
        var calls = 0; var rule = JsonValidationRule.Async((_, _) => { calls++; return ValueTask.CompletedTask; });
        using var input = JsonDocument.Parse("{\"field\":\"value\"}");
        var json = new JsonValidator(new Dictionary<string, string> { ["field"] = "remote" }, options => options.CustomRules["remote"] = rule);
        Assert.Throws<InvalidOperationException>(() => json.Validate(input.RootElement));
        Assert.Throws<InvalidOperationException>(() => new FileValidator(new Dictionary<string, object[]> { ["field"] = [new AnyOfValidationRule().Or(rule)] }).Validate(new Dictionary<string, object?> { ["field"] = "value" }));
        Assert.Throws<InvalidOperationException>(() => new JsonValidator(new Dictionary<string, string>(), options => options.AfterAsync.Add((_, _) => { calls++; return ValueTask.CompletedTask; })).Validate(input.RootElement));
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task NativeAlternativesAwaitBranchesKeepErrorsPrivateAndPreserveUploadOwnership()
    {
        using var stream = new MemoryStream("original"u8.ToArray()); var file = new FormFile(stream, 0, stream.Length, "document", "note.txt");
        var trace = new List<string>();
        var rejected = JsonValidationRule.Async(async (context, _) => { await Task.Yield(); trace.Add("rejected"); Assert.Same(file, context.NativeValue); context.Fail("Private branch error."); });
        var accepted = JsonValidationRule.Async(async (context, _) => { await Task.Yield(); trace.Add("accepted"); Assert.Same(file, context.NativeValue); });
        var alternative = new AnyOfValidationRule().Or(rejected).Or(new FileValidationRule().Required().Rules(accepted)).Or(new JsonValidationRule(_ => throw new InvalidOperationException("Must short circuit.")));
        var validator = new FileValidator(new Dictionary<string, object[]> { ["document"] = [alternative] });
        var safe = await validator.SafeAsync(new Dictionary<string, object?> { ["document"] = file, ["unruled"] = "secret" });
        Assert.Same(file, safe.Input("document")); Assert.Null(safe.Input("unruled"));
        Assert.Equal(new[] { "rejected", "accepted" }, trace); Assert.True(stream.CanRead); Assert.Equal(0, stream.Position);
    }

    [Fact]
    public async Task JsonOnlyAlternativePoliciesAwaitBranchesWithoutLeakingFailures()
    {
        var trace = new List<string>();
        using var cancellation = new CancellationTokenSource();
        var rejected = JsonValidationRule.Async(async (context, token) => { await Task.Yield(); Assert.Equal(cancellation.Token, token); trace.Add("rejected"); context.Fail("Private branch failure."); });
        var accepted = JsonValidationRule.Async(async (_, token) => { await Task.Yield(); Assert.Equal(cancellation.Token, token); trace.Add("accepted"); });
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = "choice" }, options => options.CustomRules["choice"] = new AnyOfValidationRule().Or(rejected).Or(accepted).ToJsonRule());
        using var input = JsonDocument.Parse("{\"value\":42}");
        Assert.Equal(0, (await validator.ValidateAsync(input.RootElement, cancellation.Token)).Count);
        Assert.Equal(new[] { "rejected", "accepted" }, trace);
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task EmailAndPasswordPoliciesAwaitAdditionalRulesInBothPipelines(bool native)
    {
        var trace = new List<string>();
        var remote = JsonValidationRule.Async(async (context, _) => { await Task.Yield(); trace.Add(context.Attribute); context.Fail("Remote :attribute."); });
        var email = new EmailValidationRule().Rules("remote");
        var password = PasswordValidationRule.Min(3).Rules(remote);
        using var input = JsonDocument.Parse("{\"email\":\"a@example.com\",\"password\":\"secret\"}");
        LaravelDotnet.Support.MessageBag errors;
        if (native) errors = await new FileValidator(new Dictionary<string, object[]> { ["email"] = [email], ["password"] = [password] }, options => options.CustomRules["remote"] = remote)
            .ValidateAsync(new Dictionary<string, object?> { ["email"] = "a@example.com", ["password"] = "secret" });
        else errors = await new JsonValidator(new Dictionary<string, string> { ["email"] = "email_policy", ["password"] = "password_policy" }, options =>
        {
            options.CustomRules["email_policy"] = email.ToJsonRule(child => child.CustomRules["remote"] = remote);
            options.CustomRules["password_policy"] = password.ToJsonRule();
        }).ValidateAsync(input.RootElement);
        Assert.Equal(new[] { "email", "password" }, trace);
        Assert.Equal(new[] { "Remote email.", "Remote password." }, errors.All());
    }

    [Fact]
    public async Task MissingNullableSometimesAndBailSkipAsyncCallbacks()
    {
        var calls = 0;
        var remote = JsonValidationRule.Async((_, _) => { calls++; return ValueTask.CompletedTask; });
        var implicitRemote = JsonValidationRule.Async((_, _) => { calls++; return ValueTask.CompletedTask; }, implicitRule: true);
        var validator = new FileValidator(new Dictionary<string, object[]>
        {
            ["missing"] = [remote], ["optional"] = ["nullable", remote], ["sometimes"] = ["sometimes", implicitRemote],
            ["required"] = ["required", remote], ["bail"] = ["bail", "string", remote]
        });
        var errors = await validator.ValidateAsync(new Dictionary<string, object?> { ["optional"] = null, ["bail"] = 42 });
        Assert.Equal(new[] { "required", "bail" }, errors.ToDictionary().Keys); Assert.Equal(0, calls);
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task FaultsPropagateAndPreventAfterCallbacks(bool native)
    {
        var expected = new InvalidOperationException("Service failed."); var after = 0;
        var remote = JsonValidationRule.Async(async (_, _) => { await Task.Yield(); throw expected; });
        using var input = JsonDocument.Parse("{\"field\":1}");
        var pending = native
            ? new FileValidator(new Dictionary<string, object[]> { ["field"] = [remote] }).ValidateAsync(new Dictionary<string, object?> { ["field"] = 1 }).AsTask()
            : new JsonValidator(new Dictionary<string, string> { ["field"] = "remote" }, options => { options.CustomRules["remote"] = remote; options.After.Add(_ => after++); }).ValidateAsync(input.RootElement).AsTask();
        Assert.Same(expected, await Assert.ThrowsAsync<InvalidOperationException>(() => pending)); Assert.Equal(0, after);
    }

    [Fact]
    public async Task ConcurrentRunsKeepTheirInputAndErrorBagsSeparate()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["field"] = "remote" }, options => options.CustomRules["remote"] = JsonValidationRule.Async(async (context, _) =>
        { await Task.Yield(); context.Fail("Value " + context.Value.GetInt32()); }));
        await Task.WhenAll(Enumerable.Range(0, 20).Select(async number =>
        {
            var errors = await validator.ValidateAsync(JsonSerializer.SerializeToElement(new { field = number }));
            Assert.Equal(new[] { "Value " + number }, errors.All());
        }));
    }

    private sealed class Presence(long count) : IPresenceVerifier
    {
        public int Calls { get; private set; }
        public long GetCount(string collection, string column, object? value, object? excludeId = null, string? idColumn = null, IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null) { Calls++; return count; }
        public long GetMultiCount<T>(string collection, string column, IEnumerable<T> values, IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null) { Calls++; return count; }
    }

    [Fact]
    public async Task PerCallVerifierFlowsIntoNestedBranchesAndThrowingAndSafeApis()
    {
        var configured = new Presence(0); var selected = new Presence(1);
        var validator = new FileValidator(new Dictionary<string, object[]> { ["id"] = [new AnyOfValidationRule("exists:accounts,id")] }, options => options.PresenceVerifier = configured);
        var input = new Dictionary<string, object?> { ["id"] = 7 };
        Assert.Equal(7, (await validator.SafeAsync(input, selected)).Input("id")); Assert.Equal(1, selected.Calls); Assert.Equal(0, configured.Calls);
        await Assert.ThrowsAsync<ValidationException>(() => validator.ValidateOrThrowAsync(input).AsTask()); Assert.Equal(1, configured.Calls);
        using var json = JsonDocument.Parse("{\"id\":7,\"unruled\":8}");
        var jsonValidator = new JsonValidator(new Dictionary<string, string> { ["id"] = "exists:accounts,id" });
        Assert.Single(await jsonValidator.SafeAsync(json.RootElement, selected));
        await jsonValidator.ValidateOrThrowAsync(json.RootElement, selected);
        Assert.Single(await jsonValidator.SafeAsync(json.RootElement, new[] { "id" }, selected, cancellationToken: CancellationToken.None));
    }
}
