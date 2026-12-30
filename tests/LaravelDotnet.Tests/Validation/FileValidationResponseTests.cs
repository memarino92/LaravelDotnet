using System.Net;
using System.Net.Http.Json;
using LaravelDotnet.Http;
using LaravelDotnet.Routing;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class FileValidationResponseTests
{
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
