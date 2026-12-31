using System.Net;
using System.Net.Http.Json;
using LaravelDotnet.Http;
using LaravelDotnet.Routing;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class FileValidationResponseTests
{
    [Fact]
    public async Task MultipartFiltersAwaitRulesAndRetainReadableUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var checkedFile = false;
        app.MapLaravelPost("/async-file-rule", async (HttpContext context) =>
        {
            Assert.True(checkedFile); var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            using var reader = new StreamReader(Assert.IsAssignableFrom<IFormFile>(input.File("document")).OpenReadStream());
            return Results.Text(await reader.ReadToEndAsync(context.RequestAborted));
        }).WithFileValidation(new Dictionary<string, object[]> { ["document"] = ["required", "file", JsonValidationRule.Async(async (context, token) =>
        { await Task.Yield(); token.ThrowIfCancellationRequested(); Assert.IsAssignableFrom<IFormFile>(context.NativeValue); checkedFile = true; })] });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var content = new MultipartFormDataContent(); content.Add(new StringContent("original"), "document", "note.txt");
        using var response = await client.PostAsync("/async-file-rule", content);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Assert.Equal("original", await response.Content.ReadAsStringAsync());
        await app.StopAsync();
    }

    [Fact]
    public async Task FluentEmailObjectsApplyAdditionalRulesAndPreserveCompanionUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/fluent-email-object", async (HttpContext context) =>
        {
            calls++; var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted); Assert.Equal("a@example.com", input.Input("address"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("photo")); using var output = new MemoryStream(); await file.CopyToAsync(output, context.RequestAborted); return Results.Bytes(output.ToArray());
        }).WithFileValidation(new Dictionary<string, object[]> { ["address"] = ["required", new EmailValidationRule().RfcCompliant().Rules("ends_with:@example.com")], ["photo"] = ["file"] });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("a@other.com"), "address"); bad.Add(new StringContent("original content"), "photo", "photo.txt");
        using var rejected = await client.PostAsync("/fluent-email-object", bad); Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, calls);
        Assert.Equal(new[] { "The address field must end with one of the following: @example.com." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["address"]);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("a@example.com"), "address"); good.Add(new StringContent("original content"), "photo", "photo.txt");
        using var accepted = await client.PostAsync("/fluent-email-object", good); Assert.Equal(HttpStatusCode.OK, accepted.StatusCode); Assert.Equal("original content", await accepted.Content.ReadAsStringAsync()); Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task ArrayKeyRuleObjectsRestrictMultipartGroupsAndKeepUploadIdentity()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/array-key-object", async (HttpContext context) =>
        {
            calls++; var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("group.photo")); using var output = new MemoryStream(); await file.CopyToAsync(output, context.RequestAborted); return Results.Bytes(output.ToArray());
        }).WithFileValidation(new Dictionary<string, object[]> { ["group"] = ["required", new ArrayKeysValidationRule("photo")], ["group.photo"] = ["file"] });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("original content"), "group[photo]", "photo.txt"); bad.Add(new StringContent("extra"), "group[extra]");
        using var rejected = await client.PostAsync("/array-key-object", bad); Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, calls);
        Assert.Equal(new[] { "The group field must only contain the following keys: photo." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["group"]);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("original content"), "group[photo]", "photo.txt");
        using var accepted = await client.PostAsync("/array-key-object", good); Assert.Equal(HttpStatusCode.OK, accepted.StatusCode); Assert.Equal("original content", await accepted.Content.ReadAsStringAsync()); Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task DimensionRuleObjectsRejectMismatchedImagesAndPreserveAcceptedBytes()
    {
        using var fixture = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-dimensions.json")));
        var bytes = NativeDimensionsValidationTests.Png(fixture); var rule = new DimensionsValidationRule().Width(4).Height(2);
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/dimension-object", async (HttpContext context) =>
        {
            calls++; var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("photo")); using var output = new MemoryStream(); await file.CopyToAsync(output, context.RequestAborted); return Results.Bytes(output.ToArray());
        }).WithFileValidation(new Dictionary<string, object[]> { ["photo"] = ["required", "image", rule] });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new ByteArrayContent(bytes), "photo", "image.png");
        using var rejected = await client.PostAsync("/dimension-object", bad); Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, calls);
        Assert.Equal(new[] { "The photo field has invalid image dimensions." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["photo"]);
        rule.Width(3); using var good = new MultipartFormDataContent(); good.Add(new ByteArrayContent(bytes), "photo", "image.png");
        using var accepted = await client.PostAsync("/dimension-object", good); Assert.Equal(HttpStatusCode.OK, accepted.StatusCode); Assert.Equal(bytes, await accepted.Content.ReadAsByteArrayAsync()); Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task AuthorizationRuleFiltersPassOriginalUploadsToGateAndRefreshEachRequest()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0; var policyCalls = 0; var allowed = false; IFormFile? authorized = null;
        var gate = new LaravelDotnet.Auth.Gate(() => new System.Security.Claims.ClaimsPrincipal()).Define("select", (_, arguments) =>
        { policyCalls++; authorized = Assert.IsAssignableFrom<IFormFile>(Assert.Single(arguments)); return allowed; });
        app.MapLaravelPost("/can-object", async (HttpContext context) =>
        {
            calls++; var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("photo")); Assert.Same(authorized, file); using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted); return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, object[]> { ["photo"] = ["required", "file", new CanValidationRule(gate, "select")] });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("original content"), "photo", "photo.txt");
        using var rejected = await client.PostAsync("/can-object", bad); Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, calls); Assert.Equal(1, policyCalls);
        Assert.Equal(new[] { "The photo field contains an unauthorized value." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["photo"]);
        allowed = true; using var good = new MultipartFormDataContent(); good.Add(new StringContent("original content"), "photo", "photo.txt");
        using var accepted = await client.PostAsync("/can-object", good); Assert.Equal(HttpStatusCode.OK, accepted.StatusCode); Assert.Equal("original content", await accepted.Content.ReadAsStringAsync()); Assert.Equal(1, calls); Assert.Equal(2, policyCalls);
        await app.StopAsync();
    }

    [Fact]
    public async Task ArrayBuilderFiltersBoundMultipartFileGroupsAndPreserveContent()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/array-object", async (HttpContext context) =>
        {
            calls++; var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("photos.0")); using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted); return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, object[]> { ["photos"] = ["required", new ArrayValidationRule().Between(1, 2)], ["photos.*"] = ["file"] });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); for (var index = 0; index < 3; index++) bad.Add(new StringContent("original content"), $"photos[{index}]", "photo.txt");
        using var rejected = await client.PostAsync("/array-object", bad); Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, calls);
        Assert.Equal(new[] { "The photos field must have between 1 and 2 items." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["photos"]);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("original content"), "photos[0]", "photo.txt");
        using var accepted = await client.PostAsync("/array-object", good); Assert.Equal(HttpStatusCode.OK, accepted.StatusCode); Assert.Equal("original content", await accepted.Content.ReadAsStringAsync()); Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task ScalarBuilderFiltersUseNumericSizesAndFormattedDateReferences()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/scalar-objects", async (HttpContext context) =>
        {
            calls++; var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("photo")); using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted); return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, object[]>
        {
            ["count"] = ["required", new NumericValidationRule().Between(2, 10)],
            ["label"] = ["required", new StringValidationRule().Min(2).Uppercase()],
            ["date"] = ["required", new DateValidationRule("d/m/Y").After("start")],
            ["photo"] = ["required", "file"]
        });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("11"), "count"); bad.Add(new StringContent("ok"), "label"); bad.Add(new StringContent("01/01/2024"), "date"); bad.Add(new StringContent("01/01/2024"), "start"); bad.Add(new StringContent("original content"), "photo", "photo.txt");
        using var rejected = await client.PostAsync("/scalar-objects", bad); Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, calls);
        Assert.Equal(new[] { "count", "label", "date" }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors.Keys);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("9"), "count"); good.Add(new StringContent("OK"), "label"); good.Add(new StringContent("15/01/2024"), "date"); good.Add(new StringContent("01/01/2024"), "start"); good.Add(new StringContent("original content"), "photo", "photo.txt");
        using var accepted = await client.PostAsync("/scalar-objects", good); Assert.Equal(HttpStatusCode.OK, accepted.StatusCode); Assert.Equal("original content", await accepted.Content.ReadAsStringAsync()); Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task MembershipBuilderFiltersPreserveQuotedPipesAndAcceptedUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/membership-object", async (HttpContext context) =>
        {
            calls++; var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted); Assert.Equal("red|blue", input.Input("choice"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("photo")); using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted); return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, object[]> { ["choice"] = ["required", new InRule("red|blue", "green"), new NotInRule("green")], ["photo"] = ["required", "file"] });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("green"), "choice"); bad.Add(new StringContent("original content"), "photo", "photo.txt");
        using var rejected = await client.PostAsync("/membership-object", bad); Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, calls);
        Assert.Equal(new[] { "The selected choice is invalid." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["choice"]);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("red|blue"), "choice"); good.Add(new StringContent("original content"), "photo", "photo.txt");
        using var accepted = await client.PostAsync("/membership-object", good); Assert.Equal(HttpStatusCode.OK, accepted.StatusCode); Assert.Equal("original content", await accepted.Content.ReadAsStringAsync()); Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task ConditionalObjectsRefreshForEachRequestAndPreserveUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0; var conditionCalls = 0; var skip = true;
        var condition = new ExcludeIfRule(() => { conditionCalls++; return skip; });
        app.MapLaravelPost("/conditional-object", async (HttpContext context) =>
        {
            calls++; var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            if (input.File("photo") is not IFormFile file) return Results.Text("skipped");
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted); return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, object[]> { ["photo"] = [condition, "required", "file"] });
        await app.StartAsync(); Assert.Equal(0, conditionCalls); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var skipped = await client.PostAsJsonAsync("/conditional-object", new { }); Assert.Equal(HttpStatusCode.OK, skipped.StatusCode); Assert.Equal("skipped", await skipped.Content.ReadAsStringAsync());
        skip = false;
        using var rejected = await client.PostAsJsonAsync("/conditional-object", new { }); Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        Assert.Equal(new[] { "The photo field is required." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["photo"]);
        using var supplied = new MultipartFormDataContent(); supplied.Add(new StringContent("original content"), "photo", "photo.txt");
        using var accepted = await client.PostAsync("/conditional-object", supplied); Assert.Equal(HttpStatusCode.OK, accepted.StatusCode); Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(2, calls); Assert.Equal(3, conditionCalls); await app.StopAsync();
    }

    [Fact]
    public async Task NativeEnumFiltersRejectUnknownValuesAndPreserveAcceptedUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/enum-upload", async (HttpContext context) =>
        {
            calls++; var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted); Assert.Equal("done", input.Input("status"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("photo")); using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, object[]> { ["status"] = ["required", new EnumValidationRule<NativeEnumValidationTests.StringStatus>()], ["photo"] = ["required", "file"] });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("unknown"), "status"); bad.Add(new StringContent("original content"), "photo", "photo.txt");
        using var rejected = await client.PostAsync("/enum-upload", bad); Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        Assert.Equal(new[] { "The selected status is invalid." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["status"]); Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("done"), "status"); good.Add(new StringContent("original content"), "photo", "photo.txt");
        using var accepted = await client.PostAsync("/enum-upload", good); Assert.Equal(HttpStatusCode.OK, accepted.StatusCode); Assert.Equal("original content", await accepted.Content.ReadAsStringAsync()); Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task NativeDatabaseFiltersResolveScopedVerifiersLazilyAndPreserveUploads()
    {
        using var connection = new SqliteConnection("Data Source=:memory:"); connection.Open();
        using (var command = connection.CreateCommand()) { command.CommandText = "create table users (id integer primary key, email text); insert into users values (1, 'taken@example.test');"; command.ExecuteNonQuery(); }
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0"); var resolutions = 0;
        builder.Services.AddScoped<IPresenceVerifier>(_ => { resolutions++; return new SqlitePresenceVerifier(connection); });
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/database-upload", async (HttpContext context) =>
        {
            calls++; var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("photo")); using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, object[]> { ["email"] = ["required", "string", new UniqueRule("users", "email")], ["photo"] = ["required", "file"] });
        app.MapLaravelPost("/database-empty", () => Results.Ok()).WithFileValidation(new Dictionary<string, string> { ["ids"] = "exists:users,id" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var missing = new MultipartFormDataContent(); missing.Add(new StringContent("original content"), "photo", "photo.txt");
        using var missingResponse = await client.PostAsync("/database-upload", missing); Assert.Equal(HttpStatusCode.UnprocessableEntity, missingResponse.StatusCode); Assert.Equal(0, resolutions);
        using var taken = new MultipartFormDataContent(); taken.Add(new StringContent("taken@example.test"), "email"); taken.Add(new StringContent("original content"), "photo", "photo.txt");
        using var rejected = await client.PostAsync("/database-upload", taken); Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        Assert.Equal(new[] { "The email has already been taken." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["email"]);
        using var free = new MultipartFormDataContent(); free.Add(new StringContent("new@example.test"), "email"); free.Add(new StringContent("original content"), "photo", "photo.txt");
        using var accepted = await client.PostAsync("/database-upload", free); Assert.Equal(HttpStatusCode.OK, accepted.StatusCode); Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(2, resolutions); Assert.Equal(1, calls);
        using var empty = await client.PostAsJsonAsync("/database-empty", new { ids = Array.Empty<int>() }); Assert.Equal(HttpStatusCode.OK, empty.StatusCode); Assert.Equal(2, resolutions);
        await app.StopAsync();
    }

    [Fact]
    public async Task ExclusionFiltersPermitDisabledUploadsAndRejectMissingEnabledUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/optional-upload", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            if (input.File("photo") is not IFormFile file) return Results.Text("skipped");
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, object[]> { ["enabled"] = ["required", "boolean"], ["photo"] = ["exclude_if:enabled,0", "required", "file"] });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var disabled = new MultipartFormDataContent(); disabled.Add(new StringContent("0"), "enabled");
        using var skipped = await client.PostAsync("/optional-upload", disabled);
        Assert.Equal(HttpStatusCode.OK, skipped.StatusCode); Assert.Equal("skipped", await skipped.Content.ReadAsStringAsync());
        using var missing = new MultipartFormDataContent(); missing.Add(new StringContent("1"), "enabled");
        using var rejected = await client.PostAsync("/optional-upload", missing);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        Assert.Equal(new[] { "The photo field is required." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["photo"]);
        using var supplied = new MultipartFormDataContent(); supplied.Add(new StringContent("1"), "enabled"); supplied.Add(new StringContent("original content"), "photo", "photo.txt");
        using var accepted = await client.PostAsync("/optional-upload", supplied);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode); Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(2, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task NativeRegexRejectsInvalidCodesAndPreservesAcceptedUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/regex", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            Assert.Equal("FOO", input.Input("code"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, object[]>
        { ["code"] = ["required", "regex:/^(foo|bar)$/i", "not_regex:/bar/i"], ["document"] = ["required", "file"] });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("bar"), "code");
        bad.Add(new StringContent("original content"), "document", "document.txt");
        using var rejected = await client.PostAsync("/regex", bad);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "The code field format is invalid." }, errors["code"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("FOO"), "code");
        good.Add(new StringContent("original content"), "document", "document.txt");
        using var accepted = await client.PostAsync("/regex", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task RuleArraysPreserveLiteralPipesInHttpValidation()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/choices", () => { calls++; return Results.Ok("accepted"); })
            .WithFileValidation(new Dictionary<string, object[]> { ["choice"] = ["required", "in:red|blue,green"] });
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var rejected = await client.PostAsJsonAsync("/choices", new { choice = "red" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "choice" }, errors.Keys);
        Assert.Equal(0, calls);
        using var accepted = await client.PostAsJsonAsync("/choices", new { choice = "red|blue" });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task DistinctPoliciesRejectRepeatedCodesAndPreserveAcceptedSpellingAndUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/unique-codes", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            Assert.Equal("01", input.Input("rows.0.code"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string> { ["rows.*.code"] = "required|distinct", ["document"] = "required|file" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("01"), "rows[0][code]"); bad.Add(new StringContent("1"), "rows[1][code]");
        bad.Add(new StringContent("original content"), "document", "document.txt");
        using var rejected = await client.PostAsync("/unique-codes", bad);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "rows.0.code", "rows.1.code" }, errors.Keys);
        Assert.Equal(new[] { "The rows.0.code field has a duplicate value." }, errors["rows.0.code"]);
        Assert.Equal(new[] { "The rows.1.code field has a duplicate value." }, errors["rows.1.code"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("01"), "rows[0][code]"); good.Add(new StringContent("2"), "rows[1][code]");
        good.Add(new StringContent("original content"), "document", "document.txt");
        using var accepted = await client.PostAsync("/unique-codes", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task DateComparisonsUseBothFieldFormatsAndPreserveUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/date-window", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            Assert.Equal("05/08/2020", input.Input("start"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string>
        { ["start"] = "required|date_format:d/m/Y|before:end", ["end"] = "required|date_format:Y-m-d|after:start", ["document"] = "required|file" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("07/08/2020"), "start"); bad.Add(new StringContent("2020-08-06"), "end");
        bad.Add(new StringContent("original content"), "document", "document.txt");
        using var rejected = await client.PostAsync("/date-window", bad);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "start", "end" }, errors.Keys);
        Assert.Equal(new[] { "The start field must be a date before end." }, errors["start"]);
        Assert.Equal(new[] { "The end field must be a date after start." }, errors["end"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("05/08/2020"), "start"); good.Add(new StringContent("2020-08-06"), "end");
        good.Add(new StringContent("original content"), "document", "document.txt");
        using var accepted = await client.PostAsync("/date-window", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task CalendarAndFormatPoliciesRejectInvalidDatesAndPreserveUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/dates", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            Assert.Equal("2024-02-29", input.Input("day"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string>
        { ["day"] = "required|date|date_format:Y-m-d", ["document"] = "required|file" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("2023-02-29"), "day");
        bad.Add(new StringContent("original content"), "document", "document.txt");
        using var rejected = await client.PostAsync("/dates", bad);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "day" }, errors.Keys);
        Assert.Equal(new[] { "The day field must be a valid date.", "The day field must match the format Y-m-d." }, errors["day"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("2024-02-29"), "day");
        good.Add(new StringContent("original content"), "document", "document.txt");
        using var accepted = await client.PostAsync("/dates", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task TimezonePoliciesValidateSelectedRegionsAndPreserveUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/timezone", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            Assert.Equal("Europe/Kyiv", input.Input("zone"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string>
        { ["zone"] = "required|timezone:per_country,ua", ["document"] = "required|file" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("Europe/London"), "zone");
        bad.Add(new StringContent("original content"), "document", "document.txt");
        using var rejected = await client.PostAsync("/timezone", bad);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "zone" }, errors.Keys);
        Assert.Equal(new[] { "The zone field must be a valid timezone." }, errors["zone"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("Europe/Kyiv"), "zone");
        good.Add(new StringContent("original content"), "document", "document.txt");
        using var accepted = await client.PostAsync("/timezone", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task PrefixAndSuffixPoliciesPreserveAcceptedInvoiceLabelsAndFiles()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/invoices", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            Assert.Equal("INV-2026.txt", input.Input("label"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string>
        { ["label"] = "required|starts_with:INV-|ends_with:.txt|doesnt_start_with:TMP-|doesnt_end_with:.exe", ["document"] = "required|file" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("TMP-2026.exe"), "label");
        bad.Add(new StringContent("original content"), "document", "document.txt");
        using var rejected = await client.PostAsync("/invoices", bad);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "label" }, errors.Keys);
        Assert.Equal(new[] { "The label field must start with one of the following: INV-.", "The label field must end with one of the following: .txt.", "The label field must not start with one of the following: TMP-.", "The label field must not end with one of the following: .exe." }, errors["label"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("INV-2026.txt"), "label");
        good.Add(new StringContent("original content"), "document", "document.txt");
        using var accepted = await client.PostAsync("/invoices", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task ConfirmedFieldsValidateBeforeHandlersAndPreserveUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/confirm", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            Assert.Equal("new-value", input.Input("value"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string>
        { ["value"] = "required|confirmed|different:previous", ["document"] = "required|file" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("new-value"), "value");
        bad.Add(new StringContent("mismatch"), "value_confirmation"); bad.Add(new StringContent("original content"), "document", "document.txt");
        using var rejected = await client.PostAsync("/confirm", bad);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "value" }, errors.Keys);
        Assert.Equal(new[] { "The value confirmation does not match." }, errors["value"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("new-value"), "value");
        good.Add(new StringContent("new-value"), "value_confirmation"); good.Add(new StringContent("old-value"), "previous");
        good.Add(new StringContent("original content"), "document", "document.txt");
        using var accepted = await client.PostAsync("/confirm", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task MembershipAndReferencePoliciesRejectUnlistedSelectionsAndPreserveUploadContent()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/choices", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            Assert.Equal("open", input.Input("status"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string>
        { ["status"] = "required|in:open,pending|not_in:blocked|in_array:allowed.*", ["allowed"] = "contains:open|doesnt_contain:blocked", ["document"] = "required|file" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("blocked"), "status"); bad.Add(new StringContent("blocked"), "allowed[0]");
        bad.Add(new StringContent("original content"), "document", "document.txt");
        using var rejected = await client.PostAsync("/choices", bad);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "status", "allowed" }, errors.Keys);
        Assert.Equal(new[] { "The selected status is invalid." }, errors["status"]);
        Assert.Equal(new[] { "The allowed field is missing a required value.", "The allowed field must not contain any of the following: blocked." }, errors["allowed"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("open"), "status"); good.Add(new StringContent("open"), "allowed[0]");
        good.Add(new StringContent("original content"), "document", "document.txt");
        using var accepted = await client.PostAsync("/choices", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task EmailPoliciesValidateContactDetailsAlongsideUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/contacts", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            Assert.Equal("person@example.net", input.Input("email"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string>
        { ["email"] = "required|email:rfc,dns", ["document"] = "required|file" }, options =>
            options.EmailDnsResolver = (_, _) => new([new("MX", "mail.example.net")]));
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("invalid"), "email");
        bad.Add(new StringContent("original content"), "document", "document.txt");
        using var rejected = await client.PostAsync("/contacts", bad);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "email" }, errors.Keys);
        Assert.Equal(new[] { "The email field must be a valid email address." }, errors["email"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("person@example.net"), "email");
        good.Add(new StringContent("original content"), "document", "document.txt");
        using var accepted = await client.PostAsync("/contacts", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task UrlPoliciesPreserveAcceptedInternationalLinksAndUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/links", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            Assert.Equal("https://例子.测试/receipt", input.Input("link"));
            Assert.Equal("foo://bar", input.Input("backup"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string>
        { ["link"] = "required|url:https", ["backup"] = "url:f.*", ["document"] = "required|file" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("http://example.com"), "link");
        bad.Add(new StringContent("foo://bar"), "backup"); bad.Add(new StringContent("original content"), "document", "document.txt");
        using var rejected = await client.PostAsync("/links", bad);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "link" }, errors.Keys);
        Assert.Equal(new[] { "The link field must be a valid URL." }, errors["link"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("https://例子.测试/receipt"), "link");
        good.Add(new StringContent("foo://bar"), "backup"); good.Add(new StringContent("original content"), "document", "document.txt");
        using var accepted = await client.PostAsync("/links", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task IdentifiersAndAddressesValidateAlongsideUploadedContent()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/identifiers", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            Assert.Equal("01:23:45:67:89:AB", input.Input("mac"));
            Assert.Equal("#1a2B3c", input.Input("color"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string>
        {
            ["address"] = "required|ipv4", ["mac"] = "required|mac_address", ["color"] = "required|hex_color",
            ["id"] = "required|uuid:4", ["event"] = "required|ulid", ["document"] = "required|file"
        });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("127.1"), "address");
        bad.Add(new StringContent("01:23-45:67:89:AB"), "mac"); bad.Add(new StringContent("#12"), "color");
        bad.Add(new StringContent("145a1e72-d11d-11e8-a8d5-f2801f1b9fd1"), "id");
        bad.Add(new StringContent("81gd6r360bp37zj17nxb55yv40"), "event");
        bad.Add(new StringContent("original content"), "document", "document.txt");
        using var rejected = await client.PostAsync("/identifiers", bad);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "address", "mac", "color", "id", "event" }, errors.Keys);
        Assert.Equal(new[] { "The address field must be a valid IPv4 address." }, errors["address"]);
        Assert.Equal(new[] { "The id field must be a valid UUID." }, errors["id"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("127.0.0.1"), "address");
        good.Add(new StringContent("01:23:45:67:89:AB"), "mac"); good.Add(new StringContent("#1a2B3c"), "color");
        good.Add(new StringContent("a0a2a2d2-0b87-4a18-83f2-2529882be2de"), "id");
        good.Add(new StringContent("01gd6r360bp37zj17nxb55yv40"), "event");
        good.Add(new StringContent("original content"), "document", "document.txt");
        using var accepted = await client.PostAsync("/identifiers", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task TextPoliciesRejectInvalidFormFieldsAndPreserveAcceptedValuesAndFiles()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/text", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            Assert.Equal("receipt_01", input.Input("slug"));
            Assert.Equal("नमस्कार", input.Input("label"));
            Assert.Equal("TGFyYXZlbA==", input.Input("encoded"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string>
        {
            ["slug"] = "required|alpha_dash:ascii|lowercase", ["label"] = "required|alpha",
            ["encoded"] = "required|base64", ["document"] = "required|file"
        });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("BadSlug!"), "slug");
        bad.Add(new StringContent("hello world"), "label"); bad.Add(new StringContent("YQ"), "encoded");
        bad.Add(new StringContent("original content"), "document", "document.txt");
        using var rejected = await client.PostAsync("/text", bad);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "slug", "label", "encoded" }, errors.Keys);
        Assert.Equal(new[] { "The slug field must only contain letters, numbers, dashes, and underscores.", "The slug field must be lowercase." }, errors["slug"]);
        Assert.Equal(new[] { "The label field must only contain letters." }, errors["label"]);
        Assert.Equal(new[] { "The encoded field must be a valid Base64 string." }, errors["encoded"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("receipt_01"), "slug");
        good.Add(new StringContent("नमस्कार"), "label"); good.Add(new StringContent("TGFyYXZlbA=="), "encoded");
        good.Add(new StringContent("original content"), "document", "document.txt");
        using var accepted = await client.PostAsync("/text", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task JsonMetadataAndUploadedContentRemainAvailableAfterValidation()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/metadata", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            Assert.Equal("{\"title\":\"receipt\"}", input.Input("metadata"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string> { ["metadata"] = "required|json", ["document"] = "required|file" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("{]"), "metadata");
        bad.Add(new StringContent("original content"), "document", "document.txt");
        using var rejected = await client.PostAsync("/metadata", bad);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "metadata" }, errors.Keys);
        Assert.Equal(new[] { "The metadata field must be a valid JSON string." }, errors["metadata"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("{\"title\":\"receipt\"}"), "metadata");
        good.Add(new StringContent("original content"), "document", "document.txt");
        using var accepted = await client.PostAsync("/metadata", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task MultipartGroupsEnforceListOrderAndAllowedKeysBeforeHandlers()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/groups", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("groups.0.receipt"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string>
        {
            ["groups"] = "required|list|min:1", ["groups.*"] = "array_keys:receipt,title|required_array_keys:receipt,title",
            ["groups.*.receipt"] = "required|file", ["groups.*.title"] = "required|string"
        }, options =>
        {
            options.Attributes["groups.*"] = "Group :position";
            options.Messages["array_keys"] = ":attribute has unexpected keys: :unexpected.";
        });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var extra = new MultipartFormDataContent(); extra.Add(new StringContent("Receipt"), "groups[0][title]");
        extra.Add(new StringContent("true"), "groups[0][admin]"); extra.Add(new StringContent("receipt bytes"), "groups[0][receipt]", "receipt.txt");
        using var denied = await client.PostAsync("/groups", extra);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, denied.StatusCode);
        Assert.Equal(new[] { "Group 1 has unexpected keys: admin." }, (await denied.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["groups.0"]);
        using var sparse = new MultipartFormDataContent(); sparse.Add(new StringContent("Receipt"), "groups[1][title]");
        sparse.Add(new StringContent("receipt bytes"), "groups[1][receipt]", "receipt.txt");
        using var unordered = await client.PostAsync("/groups", sparse);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unordered.StatusCode);
        Assert.Equal(new[] { "The groups field must be a list." }, (await unordered.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["groups"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("Receipt"), "groups[0][title]");
        good.Add(new StringContent("receipt bytes"), "groups[0][receipt]", "receipt.txt");
        using var accepted = await client.PostAsync("/groups", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("receipt bytes", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task DecimalQuantityStepsValidateWithUploadedContent()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/quantity", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string> { ["quantity"] = "required|multiple_of:0.3", ["document"] = "required|file" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent(); bad.Add(new StringContent("1"), "quantity");
        bad.Add(new StringContent("original content"), "document", "document.txt");
        using var rejected = await client.PostAsync("/quantity", bad);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "quantity" }, errors.Keys);
        Assert.Equal(new[] { "The quantity field must be a multiple of 0.3." }, errors["quantity"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("0.9"), "quantity");
        good.Add(new StringContent("original content"), "document", "document.txt");
        using var accepted = await client.PostAsync("/quantity", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task DigitCodesPreserveLeadingZerosAlongsideUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/code", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            Assert.Equal("0012", input.Input("code"));
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string> { ["code"] = "required|digits:4", ["document"] = "required|file" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        foreach (var code in new[] { "12a4", "１２３４", "123" })
        {
            using var form = new MultipartFormDataContent(); form.Add(new StringContent(code), "code");
            form.Add(new StringContent("original content"), "document", "document.txt");
            using var rejected = await client.PostAsync("/code", form);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
            var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
            Assert.Equal(new[] { "code" }, errors.Keys);
            Assert.Equal(new[] { "The code field must be 4 digits." }, errors["code"]);
        }
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent(); good.Add(new StringContent("0012"), "code");
        good.Add(new StringContent("original content"), "document", "document.txt");
        using var accepted = await client.PostAsync("/code", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task ScalarFieldsAndUploadedContentValidateTogether()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/invoice", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string>
        {
            ["title"] = "required|string|min:3", ["amount"] = "required|decimal:2|between:1,1000",
            ["quantity"] = "required|integer|min:1", ["document"] = "required|file"
        });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var bad = new MultipartFormDataContent();
        bad.Add(new StringContent("x"), "title"); bad.Add(new StringContent("0.123"), "amount");
        bad.Add(new StringContent("0"), "quantity"); bad.Add(new StringContent("invoice bytes"), "document", "invoice.txt");
        using var rejected = await client.PostAsync("/invoice", bad);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "title", "amount", "quantity" }, errors.Keys);
        Assert.Equal(new[] { "The title field must be at least 3 characters." }, errors["title"]);
        Assert.Equal(new[] { "The amount field must have 2 decimal places.", "The amount field must be between 1 and 1000." }, errors["amount"]);
        Assert.Equal(new[] { "The quantity field must be at least 1." }, errors["quantity"]);
        Assert.Equal(0, calls);
        using var good = new MultipartFormDataContent();
        good.Add(new StringContent("Invoice"), "title"); good.Add(new StringContent("12.30"), "amount");
        good.Add(new StringContent("2"), "quantity"); good.Add(new StringContent("invoice bytes"), "document", "invoice.txt");
        using var accepted = await client.PostAsync("/invoice", good);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("invoice bytes", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task ConditionalConsentAndUploadsShareValidationAndLeaveAcceptedBytesReadable()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/publish", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string>
        {
            ["consent"] = "accepted_if:mode,publish", ["document"] = "required_if_accepted:consent|file"
        });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        foreach (var consent in new string?[] { null, "no", "YES" })
        {
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent("publish"), "mode");
            form.Add(new StringContent("original document"), "document", "document.txt");
            if (consent is not null) form.Add(new StringContent(consent), "consent");
            using var rejected = await client.PostAsync("/publish", form);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
            var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
            Assert.Equal(new[] { "consent" }, errors.Keys);
            Assert.Equal(new[] { "The consent field must be accepted when mode is publish." }, errors["consent"]);
        }
        Assert.Equal(0, calls);
        using var acceptedForm = new MultipartFormDataContent();
        acceptedForm.Add(new StringContent("publish"), "mode");
        acceptedForm.Add(new StringContent("yes"), "consent");
        acceptedForm.Add(new StringContent("original document"), "document", "document.txt");
        using var accepted = await client.PostAsync("/publish", acceptedForm);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original document", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task ValueConditionedUploadsUseMultipartFlagsAndPreserveContent()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/conditional", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("rows.0.receipt"));
            using var bytes = new MemoryStream(); await file.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string>
        {
            ["rows.*.enabled"] = "boolean", ["rows.*.receipt"] = "required_if:rows.*.enabled,true|file"
        }, options =>
        {
            options.Attributes["rows.*.receipt"] = "Receipt :position";
            options.Attributes["rows.*.enabled"] = "enabled";
        });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var wrongRow = new MultipartFormDataContent();
        wrongRow.Add(new StringContent("1"), "rows[0][enabled]");
        wrongRow.Add(new StringContent("0"), "rows[1][enabled]");
        wrongRow.Add(new StringContent("wrong row"), "rows[1][receipt]", "receipt.txt");
        using var rejected = await client.PostAsync("/conditional", wrongRow);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "rows.0.receipt" }, errors.Keys);
        Assert.Equal(new[] { "The Receipt 1 field is required when enabled is 1." }, errors["rows.0.receipt"]);
        Assert.Equal(0, calls);
        using var matched = new MultipartFormDataContent();
        matched.Add(new StringContent("1"), "rows[0][enabled]");
        matched.Add(new StringContent("original receipt"), "rows[0][receipt]", "receipt.txt");
        using var accepted = await client.PostAsync("/conditional", matched);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original receipt", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task DependentUploadsBindToTheirOwnRowAndPreserveAcceptedContent()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/paired", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var receipt = Assert.IsAssignableFrom<IFormFile>(input.File("rows.0.receipt"));
            using var bytes = new MemoryStream(); await receipt.CopyToAsync(bytes, context.RequestAborted);
            return Results.Bytes(bytes.ToArray());
        }).WithFileValidation(new Dictionary<string, string> { ["rows.*.receipt"] = "required_with:rows.*.photo|file" }, options =>
        {
            options.Attributes["rows.*.receipt"] = "Receipt :position";
            options.Attributes["rows.*.photo"] = "Photo";
            options.Messages["required_with"] = ":attribute requires :values.";
        });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var wrongRow = new MultipartFormDataContent();
        wrongRow.Add(new ByteArrayContent([]), "rows[0][photo]", "empty.txt");
        wrongRow.Add(new StringContent("other row"), "rows[1][receipt]", "receipt.txt");
        using var rejected = await client.PostAsync("/paired", wrongRow);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors;
        Assert.Equal(new[] { "rows.0.receipt" }, errors.Keys);
        Assert.Equal(new[] { "Receipt 1 requires Photo." }, errors["rows.0.receipt"]);
        Assert.Equal(0, calls);
        using var matched = new MultipartFormDataContent();
        matched.Add(new ByteArrayContent([]), "rows[0][photo]", "empty.txt");
        matched.Add(new StringContent("original receipt"), "rows[0][receipt]", "receipt.txt");
        using var accepted = await client.PostAsync("/paired", matched);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original receipt", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task PresencePoliciesRejectBeforeHandlersAndAcceptSelectedEmptyUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        void Map(string path, string rule) => app.MapLaravelPost(path, () => { calls++; return Results.Ok(); })
            .WithFileValidation(new Dictionary<string, string> { ["photo"] = rule });
        Map("/present", "present|nullable|file"); Map("/filled", "filled|file");
        Map("/missing", "missing"); Map("/prohibited", "prohibited|file");
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var absent = new MultipartFormDataContent(); absent.Add(new StringContent("other"), "other");
        using var missingKey = await client.PostAsync("/present", absent);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, missingKey.StatusCode);
        Assert.Equal(new[] { "The photo field must be present." }, (await missingKey.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["photo"]);
        using var blank = new MultipartFormDataContent(); blank.Add(new StringContent(" "), "photo");
        using var unfilled = await client.PostAsync("/filled", blank);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unfilled.StatusCode);
        Assert.Equal(new[] { "The photo field must have a value." }, (await unfilled.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["photo"]);
        using var emptyField = new MultipartFormDataContent(); emptyField.Add(new StringContent(""), "photo");
        using var presentKey = await client.PostAsync("/missing", emptyField);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, presentKey.StatusCode);
        Assert.Equal(new[] { "The photo field must be missing." }, (await presentKey.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["photo"]);
        using var denied = new MultipartFormDataContent(); denied.Add(new ByteArrayContent([]), "photo", "empty.txt");
        using var prohibited = await client.PostAsync("/prohibited", denied);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, prohibited.StatusCode);
        Assert.Equal(new[] { "The photo field is prohibited." }, (await prohibited.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["photo"]);
        Assert.Equal(0, calls);
        using var allowed = new MultipartFormDataContent(); allowed.Add(new ByteArrayContent([]), "photo", "empty.txt");
        using var accepted = await client.PostAsync("/filled", allowed);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task AvifDimensionsRejectBeforeHandlersAndAcceptedImagesRetainEncodedBytes()
    {
        using var fixture = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "avif-dimensions.json")));
        var samples = fixture.RootElement.GetProperty("samples").EnumerateArray().ToDictionary(row => row.GetProperty("name").GetString()!);
        var bytes = Convert.FromBase64String(samples["owned-encoded-alpha"].GetProperty("content").GetString()!);
        var invalid = Convert.FromBase64String(samples["zero-width"].GetProperty("content").GetString()!);
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/avif", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("images.0"));
            using var output = new MemoryStream(); await file.CopyToAsync(output, context.RequestAborted);
            return Results.Bytes(output.ToArray());
        }).WithFileValidation(new Dictionary<string, FileValidationRule>
        { ["images.*"] = new FileValidationRule().Required().Image().Dimensions(new DimensionsValidationRule().Width(31).Height(17)) }, options =>
        {
            options.Attributes["images.*"] = "Image :position";
            options.Messages["dimensions"] = ":attribute needs :width by :height.";
        });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var denied = new MultipartFormDataContent(); denied.Add(new ByteArrayContent(invalid), "images[0]", "image.avif");
        using var rejected = await client.PostAsync("/avif", denied);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        Assert.Equal(new[] { "Image 1 needs 31 by 17." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["images.0"]);
        Assert.Equal(0, calls);
        using var allowed = new MultipartFormDataContent(); allowed.Add(new ByteArrayContent(bytes), "images[0]", "image.avif");
        using var accepted = await client.PostAsync("/avif", allowed);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(bytes, await accepted.Content.ReadAsByteArrayAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task DimensionFailuresRejectBeforeHandlersAndAcceptedImagesKeepTheirBytes()
    {
        using var fixture = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "dimensions-validation.json")));
        var bytes = Convert.FromBase64String(fixture.RootElement.GetProperty("headers")[0].GetProperty("content").GetString()!);
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/dimensions", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("image"));
            using var output = new MemoryStream(); await file.CopyToAsync(output, context.RequestAborted);
            return Results.Bytes(output.ToArray());
        }).WithFileValidation(new Dictionary<string, FileValidationRule>
        { ["image"] = new FileValidationRule().Required().Image().Dimensions(new DimensionsValidationRule().Width(3).Height(2)) });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var wrongSize = (byte[])bytes.Clone(); wrongSize[19] = 4;
        using var invalid = new MultipartFormDataContent(); invalid.Add(new ByteArrayContent(wrongSize), "image", "image.png");
        using var rejected = await client.PostAsync("/dimensions", invalid);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        Assert.Equal(new[] { "The image field has invalid image dimensions." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["image"]);
        Assert.Equal(0, calls);
        using var valid = new MultipartFormDataContent(); valid.Add(new ByteArrayContent(bytes), "image", "image.png");
        using var accepted = await client.PostAsync("/dimensions", valid);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(bytes, await accepted.Content.ReadAsByteArrayAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }
    [Fact]
    public async Task ApplicationFileRulesRejectBeforeHandlersWithWildcardMessages()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/approved", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("documents.0"));
            using var reader = new StreamReader(file.OpenReadStream());
            return Results.Text(await reader.ReadToEndAsync(context.RequestAborted));
        }).WithFileValidation(new Dictionary<string, FileValidationRule>
        { ["documents.*"] = new FileValidationRule().Rules("approved_name:good") }, options =>
        {
            options.CustomRules["approved_name"] = new JsonValidationRule(context =>
            {
                if (context.NativeValue is not IFormFile file || !file.FileName.StartsWith(context.Parameters[0]!, StringComparison.Ordinal)) context.Fail("Unapproved filename.");
            });
            options.Attributes["documents.*"] = "Document :position";
            options.Messages["approved_name"] = ":attribute needs an approved filename.";
        });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var denied = new MultipartFormDataContent(); denied.Add(new StringContent("original"), "documents[0]", "bad.txt");
        using var rejected = await client.PostAsync("/approved", denied);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        Assert.Equal(new[] { "Document 1 needs an approved filename." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["documents.0"]);
        Assert.Equal(0, calls);
        using var allowed = new MultipartFormDataContent(); allowed.Add(new StringContent("original"), "documents[0]", "good.txt");
        using var accepted = await client.PostAsync("/approved", allowed);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task EncodingFailuresRejectBeforeHandlersAndValidUploadsRetainTheirBytes()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/encoding", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var content = new MemoryStream();
            await file.CopyToAsync(content, context.RequestAborted);
            return Results.Bytes(content.ToArray());
        }).WithFileValidation(new Dictionary<string, FileValidationRule> { ["document"] = new FileValidationRule().Required().Encoding("UTF-8") });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = new MultipartFormDataContent(); invalid.Add(new ByteArrayContent([0xf0, 0x28, 0x8c, 0x28]), "document", "text.txt");
        using var rejected = await client.PostAsync("/encoding", invalid);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        Assert.Equal(new[] { "The document field must be encoded in UTF-8." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["document"]);
        Assert.Equal(0, calls);
        var bytes = System.Text.Encoding.UTF8.GetBytes("✌️ original content 👍");
        using var valid = new MultipartFormDataContent(); valid.Add(new ByteArrayContent(bytes), "document", "text.txt");
        using var accepted = await client.PostAsync("/encoding", valid);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(bytes, await accepted.Content.ReadAsByteArrayAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task ImageEndpointsRejectSvgByDefaultAndPreserveExplicitlyAcceptedContent()
    {
        const string svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\"><script>alert('test')</script></svg>";
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        async Task<IResult> Read(HttpContext context)
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("avatar"));
            using var reader = new StreamReader(file.OpenReadStream());
            return Results.Text(await reader.ReadToEndAsync(context.RequestAborted));
        }
        app.MapLaravelPost("/image", Read).WithFileValidation(new Dictionary<string, FileValidationRule> { ["avatar"] = new FileValidationRule().Required().Image() });
        app.MapLaravelPost("/svg", Read).WithFileValidation(new Dictionary<string, FileValidationRule> { ["avatar"] = new FileValidationRule().Required().Image(allowSvg: true) });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var denied = new MultipartFormDataContent(); denied.Add(new StringContent(svg), "avatar", "pretend.png");
        using var rejected = await client.PostAsync("/image", denied);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        Assert.Equal(new[] { "The avatar field must be an image." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["avatar"]);
        Assert.Equal(0, calls);
        using var allowed = new MultipartFormDataContent(); allowed.Add(new StringContent(svg), "avatar", "pretend.txt");
        using var accepted = await client.PostAsync("/svg", allowed);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(svg, await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task ContentSniffingRejectsSpoofedHeadersAndPreservesAcceptedFilesForHandlers()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/content", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("document"));
            using var reader = new StreamReader(file.OpenReadStream());
            return Results.Text(await reader.ReadToEndAsync(context.RequestAborted));
        }).WithFileValidation(new Dictionary<string, FileValidationRule> { ["document"] = new FileValidationRule().Required().Types("txt", "text/plain") });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var spoof = new MultipartFormDataContent();
        var body = new ByteArrayContent("%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\n%%EOF\n"u8.ToArray());
        body.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/plain");
        spoof.Add(body, "document", "pretend.txt");
        using var rejected = await client.PostAsync("/content", spoof);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        Assert.Equal(new[] { "The document field must be a file of type: text/plain.", "The document field must be a file of type: txt." },
            (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["document"]);
        Assert.Equal(0, calls);
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent("original content"), "document", "misleading.png");
        using var accepted = await client.PostAsync("/content", content);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("original content", await accepted.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task MultipartFilesValidateBeforeHandlersAndRetainReadableContent()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/upload", async (HttpContext context) =>
        {
            calls++;
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            var file = Assert.IsAssignableFrom<IFormFile>(input.File("avatar"));
            using var reader = new StreamReader(file.OpenReadStream());
            return Results.Text(await reader.ReadToEndAsync(context.RequestAborted));
        }).WithFileValidation(new Dictionary<string, FileValidationRule> { ["avatar"] = new FileValidationRule().Required().Extensions("txt").Max(1) });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var missingContent = new MultipartFormDataContent();
        missingContent.Add(new StringContent("no file"), "description");
        using var missing = await client.PostAsync("/upload", missingContent);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, missing.StatusCode);
        Assert.Equal(new[] { "The avatar field is required." }, (await missing.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["avatar"]);
        using var invalidContent = new MultipartFormDataContent();
        invalidContent.Add(new ByteArrayContent(new byte[1025]), "avatar", "bad.exe");
        using var invalid = await client.PostAsync("/upload", invalidContent);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        Assert.Equal(new[]
        {
            "The avatar field must have one of the following extensions: txt.",
            "The avatar field must not be greater than 1 kilobytes."
        }, (await invalid.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["avatar"]);
        Assert.Equal(0, calls);
        using var malformedContent = new StringContent("--bad\r\n\r\ninvalid\r\n--bad--");
        malformedContent.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse("multipart/form-data; boundary=bad");
        using var malformed = await client.PostAsync("/upload", malformedContent);
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        Assert.Equal(0, calls);
        using var validContent = new MultipartFormDataContent();
        validContent.Add(new StringContent("original file content"), "avatar", "good.TXT");
        using var valid = await client.PostAsync("/upload", validContent);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.Equal("original file content", await valid.Content.ReadAsStringAsync());
        Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task PerItemFactoriesCompileForEachRequestAndPreserveMultipartUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var handlers = 0; var factories = 0;
        app.MapLaravelPost("/per-item-upload", async (HttpContext context) =>
        {
            handlers++; var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            using var reader = new StreamReader(Assert.IsAssignableFrom<IFormFile>(input.File("documents.0")).OpenReadStream());
            return Results.Text(await reader.ReadToEndAsync(context.RequestAborted));
        }).WithFileValidation(new Dictionary<string, object?> { ["documents.*"] = new ForEachValidationRule(context => { factories++; Assert.IsAssignableFrom<IFormFile>(context.Value); return new FileValidationRule().Extensions("txt").Encoding("UTF-8"); }) });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = new MultipartFormDataContent(); invalid.Add(new StringContent("original"), "documents[0]", "good.txt"); invalid.Add(new StringContent("bad"), "documents[1]", "bad.jpg");
        using var rejected = await client.PostAsync("/per-item-upload", invalid);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, handlers); Assert.Equal(2, factories);
        Assert.Equal(new[] { "documents.1" }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors.Keys);
        using var valid = new MultipartFormDataContent(); valid.Add(new StringContent("original"), "documents[0]", "good.txt");
        using var accepted = await client.PostAsync("/per-item-upload", valid);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode); Assert.Equal("original", await accepted.Content.ReadAsStringAsync()); Assert.Equal(1, handlers); Assert.Equal(3, factories);
        await app.StopAsync();
    }

    [Fact]
    public async Task NativeFilePolicyObjectsEnforceMetadataAndPreserveContent()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/policy-upload", async (HttpContext context) =>
        {
            calls++; var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            using var reader = new StreamReader(Assert.IsAssignableFrom<IFormFile>(input.File("document")).OpenReadStream());
            return Results.Text(await reader.ReadToEndAsync(context.RequestAborted));
        }).WithFileValidation(new Dictionary<string, object[]> { ["document"] = [new FileValidationRule().Required().Extensions("txt").Encoding("UTF-8").Max(1)] });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = new MultipartFormDataContent(); invalid.Add(new StringContent("original"), "document", "bad.jpg");
        using var rejected = await client.PostAsync("/policy-upload", invalid);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, calls);
        Assert.Equal(new[] { "The document field must have one of the following extensions: txt." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["document"]);
        using var valid = new MultipartFormDataContent(); valid.Add(new StringContent("original"), "document", "good.txt");
        using var accepted = await client.PostAsync("/policy-upload", valid);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode); Assert.Equal("original", await accepted.Content.ReadAsStringAsync()); Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task NativeAlternativesRetainUploadsAndRejectBeforeHandlers()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/choice", async (HttpContext context) =>
        {
            calls++; var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            using var reader = new StreamReader(Assert.IsAssignableFrom<IFormFile>(input.File("choice")).OpenReadStream());
            return Results.Text(await reader.ReadToEndAsync(context.RequestAborted));
        }).WithFileValidation(new Dictionary<string, object[]> { ["choice"] = ["required", new AnyOfValidationRule("integer").Or("file", "extensions:txt")] });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var rejected = await client.PostAsJsonAsync("/choice", new { choice = "invalid" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode); Assert.Equal(0, calls);
        Assert.Equal(new[] { "The choice field is invalid." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["choice"]);
        using var content = new MultipartFormDataContent(); content.Add(new StringContent("original"), "choice", "note.txt");
        using var accepted = await client.PostAsync("/choice", content);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode); Assert.Equal("original", await accepted.Content.ReadAsStringAsync()); Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task NativePasswordPoliciesRejectBeforeHandlersAndRetainCompanionUploads()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/password", async (HttpContext context) =>
        {
            calls++; var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            using var reader = new StreamReader(Assert.IsAssignableFrom<IFormFile>(input.File("document")).OpenReadStream());
            return Results.Text(await reader.ReadToEndAsync(context.RequestAborted));
        }).WithFileValidation(new Dictionary<string, object[]> { ["secret"] = [PasswordValidationRule.Required(PasswordValidationRule.Min(4).Numbers())], ["document"] = ["required", "file"] });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var invalid = new MultipartFormDataContent(); invalid.Add(new StringContent("abcd"), "secret"); invalid.Add(new StringContent("original"), "document", "note.txt");
        using var rejected = await client.PostAsync("/password", invalid);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        Assert.Equal(new[] { "The secret field must contain at least one number." }, (await rejected.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["secret"]); Assert.Equal(0, calls);
        using var valid = new MultipartFormDataContent(); valid.Add(new StringContent("abc1"), "secret"); valid.Add(new StringContent("original"), "document", "note.txt");
        using var accepted = await client.PostAsync("/password", valid); Assert.Equal(HttpStatusCode.OK, accepted.StatusCode); Assert.Equal("original", await accepted.Content.ReadAsStringAsync()); Assert.Equal(1, calls);
        await app.StopAsync();
    }

    [Fact]
    public async Task NestedMultipartGroupsAndScalarInputsUseTheSameFieldErrors()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); var calls = 0;
        app.MapLaravelPost("/documents", (HttpContext context) => { calls++; return Results.NoContent(); })
            .WithFileValidation(new Dictionary<string, string> { ["documents.*"] = "required|file|extensions:txt" }, options => options.Attributes["documents.*"] = "Document :position");
        app.MapLaravelPost("/single", (HttpContext context) => { calls++; return Results.NoContent(); })
            .WithFileValidation(new Dictionary<string, string> { ["avatar"] = "required|file" });
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent([1]), "documents[0]", "ok.txt");
        content.Add(new ByteArrayContent([2]), "documents[1]", "bad.jpg");
        using var response = await client.PostAsync("/documents", content);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(new[] { "The Document 2 field must have one of the following extensions: txt." }, (await response.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["documents.1"]);
        using var scalar = await client.PostAsJsonAsync("/single", new { avatar = "pretend.txt" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, scalar.StatusCode);
        Assert.Equal(new[] { "The avatar field must be a file." }, (await scalar.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["avatar"]);
        Assert.Equal(0, calls);
        await app.StopAsync();
    }
}
