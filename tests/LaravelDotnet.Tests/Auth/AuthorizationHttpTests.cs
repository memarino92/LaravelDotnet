using System.Net;
using LaravelDotnet.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

public sealed class AuthorizationHttpTests
{
    [Fact]
    public async Task AuthorizesBoundArgumentsAndPreservesDenialStatuses()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddLaravelAuthorization((_, gate) =>
        {
            gate.Define("view", (_, args) => (int)args[0]! == 1, allowGuests: true);
            gate.Define("hidden", (_, _) => AuthorizationResponse.DenyAsNotFound(), allowGuests: true);
        });
        await using var app = builder.Build();
        var calls = 0;
        app.MapGet("/posts/{id:int}", (int id) => { calls++; return id; })
            .WithAbility("view", invocation => [invocation.GetArgument<int>(0)]);
        app.MapGet("/hidden", () => "secret").WithAbility("hidden");
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var allowed = await client.GetAsync("/posts/1");
        using var denied = await client.GetAsync("/posts/2");
        using var hidden = await client.GetAsync("/hidden");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Equal(1, calls);
    }
}
