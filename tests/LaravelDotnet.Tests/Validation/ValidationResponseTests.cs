using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LaravelDotnet.Routing;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public class ValidationResponseTests
{
    [Fact]
    public async Task RuleFactoriesComposeContentConditionsAndPerItemPoliciesBeforeHandlers()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var handlers = 0;
        app.MapLaravelPost("/factory-policy", (JsonElement input) => { handlers++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, object?>
            {
                ["roles"] = new object[] { Rule.Array(), Rule.Contains("editor"), Rule.DoesntContain("banned") },
                ["nickname"] = Rule.When(data => data.GetValueOrDefault("enabled") is true, Rule.Required(), Rule.Nullable()),
                ["rows.*"] = Rule.ForEach(_ => new object[] { Rule.String().Min(3) })
            });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var rejected = await client.PostAsJsonAsync("/factory-policy", new { enabled = true, roles = new[] { "banned" }, rows = new[] { "x" } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, handlers);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.True(errors.ContainsKey("roles")); Assert.True(errors.ContainsKey("nickname")); Assert.True(errors.ContainsKey("rows.0"));
        using var accepted = await client.PostAsJsonAsync("/factory-policy", new { enabled = false, roles = new[] { "editor" }, rows = new[] { "long" } });
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode); Assert.Equal(1, handlers); await app.StopAsync();
    }

    [Fact]
    public async Task AsyncRulesFinishBeforeHandlersAndReceiveRequestCancellation()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var handlers = 0;
        app.MapLaravelPost("/async-rule", (JsonElement input) => { handlers++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["field"] = "remote" }, options => options.CustomRules["remote"] = JsonValidationRule.Async(async (context, token) =>
            {
                Assert.True(token.CanBeCanceled); entered.TrySetResult(); await release.Task.WaitAsync(token);
                if (context.Value.GetString() == "bad") context.Fail("Remote :attribute rejection.");
            }));
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var pending = client.PostAsJsonAsync("/async-rule", new { field = "bad" });
        try { await entered.Task.WaitAsync(TimeSpan.FromSeconds(10)); Assert.False(pending.IsCompleted); Assert.Equal(0, handlers); }
        finally { release.TrySetResult(); }
        using var rejected = await pending; Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, handlers);
        Assert.Equal(new[] { "Remote field rejection." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["field"]);
        using var accepted = await client.PostAsJsonAsync("/async-rule", new { field = "good" });
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode); Assert.Equal(1, handlers);
        await app.StopAsync();
    }

    [Fact]
    public async Task ScalarFactoriesEnforceProtocolsPatternsAndStrictBooleansBeforeHandlers()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var handlers = 0;
        app.MapLaravelPost("/scalar-factories", (JsonElement input) => { handlers++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, object?>
            {
                ["link"] = new object[] { Rule.Url().Protocols("https") },
                ["code"] = new object[] { Rule.Regex("/^(foo|bar)$/") },
                ["ready"] = new object[] { Rule.Boolean(strict: true) }
            });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var rejected = await client.PostAsJsonAsync("/scalar-factories", new { link = "http://example.com", code = "foo", ready = 1 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, handlers);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "link", "ready" }, errors.Keys);
        using var accepted = await client.PostAsJsonAsync("/scalar-factories", new { link = "https://example.com", code = "bar", ready = true });
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode); Assert.Equal(1, handlers);
        await app.StopAsync();
    }

    [Fact]
    public async Task EscapedConditionalParametersRejectBeforeHandlersRun()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var handlers = 0;
        app.MapLaravelPost("/literal-conditional", (JsonElement input) => { handlers++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, object?> { ["terms"] = new object[] { new AcceptedIfValidationRule("mode", "foo\\\",bar") } });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var rejected = await client.PostAsJsonAsync("/literal-conditional", new { mode = "foo\\\",bar", terms = false });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, handlers);
        Assert.True((await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors.ContainsKey("terms"));
        using var accepted = await client.PostAsJsonAsync("/literal-conditional", new { mode = "different", terms = false });
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode); Assert.Equal(1, handlers);
        await app.StopAsync();
    }

    [Fact]
    public async Task PerItemJsonFactoriesRefreshBeforeHandlersRun()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var handlers = 0; var factories = 0; var minimum = 5;
        app.MapLaravelPost("/per-item", (JsonElement input) => { handlers++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, object?> { ["items.*"] = new ForEachValidationRule(_ => { factories++; return new object[] { "integer", "min:" + minimum }; }) });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var rejected = await client.PostAsJsonAsync("/per-item", new { items = new[] { 3, 10 } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, handlers); Assert.Equal(2, factories);
        Assert.Equal(new[] { "The items.0 field must be at least 5." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["items.0"]);
        minimum = 1;
        using var accepted = await client.PostAsJsonAsync("/per-item", new { items = new[] { 3, 10 } });
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode); Assert.Equal(1, handlers); Assert.Equal(4, factories);
        await app.StopAsync();
    }

    [Fact]
    public async Task DateComparisonsValidateBookingRangesBeforeHandlerInvocation()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/bookings", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string>
            {
                ["start"] = "required|date_format:Y-m-d",
                ["end"] = "required|date_format:Y-m-d|after:start"
            });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = await client.PostAsJsonAsync("/bookings", new { start = "2024-01-02", end = "2024-01-01" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var response = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "The end field must be a date after start." }, response!.Errors["end"]);
        using var valid = await client.PostAsJsonAsync("/bookings", new { start = "2024-01-02", end = "2024-01-03" });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode);
        Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task CaseRulesRejectMixedAndExpandingUppercaseValues()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/codes", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["slug"] = "required|lowercase", ["code"] = "required|uppercase" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = await client.PostAsJsonAsync("/codes", new { slug = "Mixed", code = "ß" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var response = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "slug", "code" }, response!.Errors.Keys);
        Assert.Equal(new[] { "The code field must be uppercase." }, response.Errors["code"]);
        using var valid = await client.PostAsJsonAsync("/codes", new { slug = "carácter", code = "SS" });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode); Assert.Equal(1, calls);
    }

    [Fact]
    public async Task CrossFieldRangeRulesRejectReversedBounds()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/range", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["minimum"] = "required|numeric", ["maximum"] = "required|numeric|gte:minimum" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = await client.PostAsJsonAsync("/range", new { minimum = 10, maximum = 5 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var response = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "The maximum field must be greater than or equal to minimum." }, response!.Errors["maximum"]);
        using var valid = await client.PostAsJsonAsync("/range", new { minimum = 10, maximum = 10 });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode); Assert.Equal(1, calls);
    }

    [Fact]
    public async Task ConditionalAddressAndConsentRulesReturnErrorsBeforeHandler()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/delivery", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string>
            { ["mode"] = "required|in:pickup,shipping", ["address"] = "required_if:mode,shipping|string", ["consent"] = "accepted_if:mode,shipping" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = await client.PostAsJsonAsync("/delivery", new { mode = "shipping", consent = false });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var response = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "address", "consent" }, response!.Errors.Keys);
        Assert.Equal(new[] { "The consent field must be accepted when mode is shipping." }, response.Errors["consent"]);
        using var pickup = await client.PostAsJsonAsync("/delivery", new { mode = "pickup" });
        Assert.Equal(HttpStatusCode.NoContent, pickup.StatusCode);
        using var shipping = await client.PostAsJsonAsync("/delivery", new { mode = "shipping", address = "1 Main Street", consent = true });
        Assert.Equal(HttpStatusCode.NoContent, shipping.StatusCode); Assert.Equal(2, calls);
    }

    [Fact]
    public async Task ReferenceMembershipReturnsSelectedFieldErrors()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/selection", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["selected"] = "required|array", ["selected.*"] = "in_array:allowed.*.id" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = await client.PostAsJsonAsync("/selection", new { selected = new[] { 2 }, allowed = new[] { new { id = 1 } } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var response = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "The selected.0 field must exist in allowed.*.id." }, response!.Errors["selected.0"]);
        using var valid = await client.PostAsJsonAsync("/selection", new { selected = new[] { 1 }, allowed = new[] { new { id = 1 } } });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode); Assert.Equal(1, calls);
    }

    [Fact]
    public async Task DistinctWildcardErrorsPreventHandlerAndKeepStrictTypesSeparate()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/contacts", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["contacts"] = "required|array", ["contacts.*.id"] = "required|distinct:strict" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = await client.PostAsJsonAsync("/contacts", new { contacts = new[] { new { id = 1 }, new { id = 1 } } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var response = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "contacts.0.id", "contacts.1.id" }, response!.Errors.Keys);
        using var input = JsonDocument.Parse("{\"contacts\":[{\"id\":1},{\"id\":\"1\"}]}");
        using var valid = await client.PostAsJsonAsync("/contacts", input.RootElement);
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode); Assert.Equal(1, calls);
    }

    [Fact]
    public async Task ArrayMembershipRulesRejectUnlistedValuesWithLaravelMessage()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/roles", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["roles"] = "required|array|in:reader,editor" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = await client.PostAsJsonAsync("/roles", new { roles = new[] { "reader", "admin" } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var response = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal("The selected roles is invalid.", response!.Message);
        using var valid = await client.PostAsJsonAsync("/roles", new { roles = new[] { "reader", "editor" } });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode); Assert.Equal(1, calls);
    }

    [Fact]
    public async Task UrlProtocolRulesReturnFieldErrorsBeforeCallingHandler()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/links", (JsonElement input) => { calls++; return input.GetProperty("url").GetString(); })
            .WithJsonValidation(new Dictionary<string, string> { ["url"] = "required|url:https,foo" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = await client.PostAsJsonAsync("/links", new { url = "http://laravel.com" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var errors = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "The url field must be a valid URL." }, errors!.Errors["url"]);
        using var valid = await client.PostAsJsonAsync("/links", new { url = "foo://bar" });
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode); Assert.Equal(1, calls);
    }

    [Fact]
    public async Task DecimalMultipleRulesRejectInvalidQuantitiesBeforeCallingHandler()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/quantities", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["items.*.quantity"] = "required|multiple_of:0.3" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = await client.PostAsJsonAsync("/quantities", new { items = new[] { new { quantity = "10.6" } } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var errors = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "The items.0.quantity field must be a multiple of 0.3." }, errors!.Errors["items.0.quantity"]);
        using var valid = await client.PostAsJsonAsync("/quantities", new { items = new[] { new { quantity = "10.5" } } });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode); Assert.Equal(1, calls);
    }

    [Fact]
    public async Task ExcludedFieldsSkipValidationWhileOtherRequestsReceive422()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/profiles", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string>
            {
                ["type"] = "required|in:person,company", ["age"] = "exclude_if:type,company|required|integer"
            });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var valid = await client.PostAsJsonAsync("/profiles", new { type = "company", age = "ignored" });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode);
        using var invalid = await client.PostAsJsonAsync("/profiles", new { type = "person", age = "invalid" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var errors = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "The age field must be an integer." }, errors!.Errors["age"]);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task ConfiguredValidationCallbacksReturn422BeforeTheHandler()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0; var callbacks = 0;
        app.MapLaravelPost("/checked", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["first"] = "required|string", ["second"] = "required|string" }, options =>
            {
                options.StopOnFirstFailure = true;
                options.After.Add(context =>
                {
                    Interlocked.Increment(ref callbacks);
                    if (context.Input.TryGetProperty("first", out var first) && first.GetString() == "blocked")
                        context.Errors.Add("first", "This value is blocked.");
                });
            });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var missing = await client.PostAsJsonAsync("/checked", new { });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, missing.StatusCode);
        var missingErrors = await missing.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "first" }, missingErrors!.Errors.Keys);
        using var blocked = await client.PostAsJsonAsync("/checked", new { first = "blocked", second = "ok" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blocked.StatusCode);
        var blockedErrors = await blocked.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "This value is blocked." }, blockedErrors!.Errors["first"]);
        using var valid = await client.PostAsJsonAsync("/checked", new { first = "ok", second = "ok" });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode);
        Assert.Equal(1, calls); Assert.Equal(3, callbacks);
    }

    [Fact]
    public async Task CustomValidationRulesReturnTheirMessagesBeforeTheHandler()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/even", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["amount"] = "required|integer|even" }, options =>
                options.CustomRules.Add("even", new JsonValidationRule(context =>
                {
                    if (context.Value.ValueKind != JsonValueKind.Number || !context.Value.TryGetInt32(out var amount) || amount % 2 != 0)
                        context.Fail(":attribute must be an even integer.");
                })));
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = await client.PostAsJsonAsync("/even", new { amount = 3 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var errors = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "amount must be an even integer." }, errors!.Errors["amount"]);
        using var valid = await client.PostAsJsonAsync("/even", new { amount = 4 });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode); Assert.Equal(1, calls);
    }

    [Fact]
    public async Task ConditionalWildcardRulesAreEvaluatedForEachRequest()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/contacts", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["contacts.*.kind"] = "required|in:link,note" }, options =>
                options.Sometimes("contacts.*.value", "required|url:https", context =>
                    context.Item.ValueKind == JsonValueKind.Object && context.Item.TryGetProperty("kind", out var kind) &&
                    kind.ValueKind == JsonValueKind.String && kind.GetString() == "link"));
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var note = await client.PostAsJsonAsync("/contacts", new { contacts = new[] { new { kind = "note", value = "free text" } } });
        Assert.Equal(HttpStatusCode.NoContent, note.StatusCode);
        using var invalid = await client.PostAsJsonAsync("/contacts", new { contacts = new[] { new { kind = "link", value = "free text" } } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var errors = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "The contacts.0.value field must be a valid URL." }, errors!.Errors["contacts.0.value"]);
        using var missingKind = await client.PostAsJsonAsync("/contacts", new { contacts = new[] { new { value = "text" } } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, missingKind.StatusCode);
        var missingErrors = await missingKind.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "contacts.0.kind" }, missingErrors!.Errors.Keys);
        using var link = await client.PostAsJsonAsync("/contacts", new { contacts = new[] { new { kind = "link", value = "https://laravel.com" } } });
        Assert.Equal(HttpStatusCode.NoContent, link.StatusCode); Assert.Equal(2, calls);
    }

    private enum WorkflowStatus
    {
        [System.Text.Json.Serialization.JsonStringEnumMemberName("pending")] Pending,
        [System.Text.Json.Serialization.JsonStringEnumMemberName("done")] Done
    }

    [Fact]
    public async Task EnumRulesEnforceAllowedCasesBeforeCallingTheHandler()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/workflows", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["status"] = "required|workflow_status" }, options =>
                options.CustomRules.Add("workflow_status", JsonValidationRule.Enum<WorkflowStatus>(only: [WorkflowStatus.Pending])));
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = await client.PostAsJsonAsync("/workflows", new { status = "done" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var errors = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "The selected status is invalid." }, errors!.Errors["status"]);
        using var valid = await client.PostAsJsonAsync("/workflows", new { status = "pending" });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode); Assert.Equal(1, calls);
    }

    [Fact]
    public async Task CustomMessagesAndLabelsKeepTechnicalErrorKeysIn422Responses()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/people", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["people.*.name"] = "required|string" }, options =>
            {
                options.Attributes.Add("people.*.name", "nom");
                options.Messages.Add("people.*.name.required", "Le :attribute est obligatoire (ligne :position).");
            });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = await client.PostAsJsonAsync("/people", new { people = new[] { new { name = "" } } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var errors = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "Le nom est obligatoire (ligne 1)." }, errors!.Errors["people.0.name"]);
        using var valid = await client.PostAsJsonAsync("/people", new { people = new[] { new { name = "Taylor" } } });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode); Assert.Equal(1, calls);
    }

    [Fact]
    public async Task ValueAliasesAndApplicationReplacersFormat422Responses()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0; var replacements = 0;
        app.MapLaravelPost("/types", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["type"] = "required|in:5,300" }, options =>
            {
                options.Values.Add("type", new Dictionary<string, string> { ["5"] = "Short", ["300"] = "Long" });
                options.Messages.Add("in", "Choose :values.");
                options.Replacers.Add("in", context =>
                {
                    Interlocked.Increment(ref replacements);
                    return context.Message.Replace(":values", string.Join(" or ", context.Parameters.Select(value => context.GetDisplayableValue(context.Attribute, value))));
                });
            });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = await client.PostAsJsonAsync("/types", new { type = "4" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var errors = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "Choose Short or Long." }, errors!.Errors["type"]);
        using var valid = await client.PostAsJsonAsync("/types", new { type = "5" });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode); Assert.Equal(1, calls); Assert.Equal(1, replacements);
    }

    [Fact]
    public async Task DatabaseRulesResolveAVerifierLazilyAndOncePerRequest()
    {
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"); connection.Open();
        using (var command = connection.CreateCommand())
        { command.CommandText = "create table users(id integer primary key); insert into users values (1)"; command.ExecuteNonQuery(); }
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        var resolutions = 0; var calls = 0;
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddTransient<IPresenceVerifier>(builder.Services, _ =>
        { Interlocked.Increment(ref resolutions); return new SqlitePresenceVerifier(connection); });
        await using var app = builder.Build();
        app.MapLaravelPost("/members", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["id"] = "integer|exists:users,id", ["other"] = "exists:users,id" });
        app.MapLaravelPost("/configured-members", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["id"] = "exists:users,id" }, options => options.PresenceVerifier = new SqlitePresenceVerifier(connection));
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalidType = await client.PostAsJsonAsync("/members", new { id = "bad" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalidType.StatusCode); Assert.Equal(0, resolutions);
        using var missing = await client.PostAsJsonAsync("/members", new { id = 99, other = 1 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, missing.StatusCode); Assert.Equal(1, resolutions);
        var errors = await missing.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal(new[] { "The selected id is invalid." }, errors!.Errors["id"]);
        using var valid = await client.PostAsJsonAsync("/members", new { id = 1, other = 1 });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode); Assert.Equal(2, resolutions);
        using var configured = await client.PostAsJsonAsync("/configured-members", new { id = 1 });
        Assert.Equal(HttpStatusCode.NoContent, configured.StatusCode); Assert.Equal(2, resolutions); Assert.Equal(2, calls);
    }

    [Fact]
    public async Task FluentDatabaseRulesKeepMembershipCallbacksAndSoftDeleteConditions()
    {
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"); connection.Open();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "create table users(id integer primary key,type text,deleted_at text); insert into users values (1,'foo',null),(2,'bar','2024-01-01'),(3,'baz',null)";
            command.ExecuteNonQuery();
        }
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/eligible-members", (JsonElement input) => { calls++; return Results.NoContent(); })
            .WithJsonValidation(new Dictionary<string, string> { ["id"] = "required|integer|eligible_id" }, options =>
            {
                options.PresenceVerifier = new SqlitePresenceVerifier(connection);
                options.DatabaseRules.Add("eligible_id", new ExistsRule("users", "id").WhereIn("type", new[] { "foo", "bar" }).WithoutTrashed());
            });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        foreach (var id in new[] { 2, 3 })
        {
            using var invalid = await client.PostAsJsonAsync("/eligible-members", new { id });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
            var errors = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
            Assert.Equal(new[] { "The selected id is invalid." }, errors!.Errors["id"]);
        }
        using var valid = await client.PostAsJsonAsync("/eligible-members", new { id = 1 });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode); Assert.Equal(1, calls);
    }

    // ValidationExceptionTest::testExceptionSummarizesZeroErrors through testExceptionSummarizesThreeOrMoreErrors.
    [Theory]
    [InlineData(0, "The given data was invalid.")]
    [InlineData(1, "first")]
    [InlineData(2, "first (and 1 more error)")]
    [InlineData(3, "first (and 2 more errors)")]
    public void SummarizesMessagesAcrossFields(int count, string expected)
    {
        var bag = new MessageBag().AddIf(count > 0, "foo", "first")
            .AddIf(count > 1, "foo", "second").AddIf(count > 2, "bar", "third");
        Assert.Equal(expected, ValidationErrorResponse.FromMessages(bag).Message);
    }

    [Fact]
    public async Task InvalidJsonFieldsReturn422AndOnlyValidRequestsReachTheHandler()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        int calls = 0;
        app.MapLaravelPost("/orders", (JsonElement body) =>
        {
            Interlocked.Increment(ref calls);
            return body.GetProperty("name").GetString();
        }).WithJsonValidation(new Dictionary<string, string> { ["name"] = "required|string", ["notify"] = "boolean" });
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

        using var invalid = await client.PostAsJsonAsync("/orders", new { notify = "no" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        Assert.Equal("application/json", invalid.Content.Headers.ContentType?.MediaType);
        var response = await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>();
        Assert.Equal("The name field is required. (and 1 more error)", response!.Message);
        Assert.Equal(["The name field is required."], response.Errors["name"]);
        Assert.Equal(["The notify field must be true or false."], response.Errors["notify"]);
        using var scalar = await client.PostAsJsonAsync("/orders", "text");
        Assert.Equal(HttpStatusCode.BadRequest, scalar.StatusCode);

        using var valid = await client.PostAsJsonAsync("/orders", new { name = "order", notify = false });
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.Equal("order", await valid.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
    }
}
