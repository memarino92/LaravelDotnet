using System.Net;
using LaravelDotnet.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests;

public sealed class SessionStoreTests
{
    [Fact]
    public async Task FlashesSelectedOldInputForTheNextRequest()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddDistributedMemoryCache();
        builder.Services.AddSession();
        await using var app = builder.Build();
        app.UseLaravelSession();
        app.MapPost("/submit", async (HttpContext context) =>
        {
            await context.FlashInputAsync(except: ["password"]);
            return Results.NoContent();
        });
        app.MapGet("/old", (HttpContext context) =>
        {
            var session = context.LaravelSession();
            Assert.False(session.HasOldInput("password"));
            return session.GetOldInput("name", "missing");
        });
        await app.StartAsync();
        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(app.Urls.Single()) };
        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["name"] = "Taylor", ["password"] = "secret" });
        using var submitted = await client.PostAsync("/submit", form);
        Assert.Equal(HttpStatusCode.NoContent, submitted.StatusCode);
        Assert.Equal("Taylor", await client.GetStringAsync("/old"));
        Assert.Equal("missing", await client.GetStringAsync("/old"));
    }

    [Fact]
    public async Task AgesFlashDataAndKeepsValuesForAnotherRequest()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddDistributedMemoryCache();
        builder.Services.AddSession();
        await using var app = builder.Build();
        app.UseLaravelSession();
        app.MapPost("/flash", (HttpContext context) =>
        {
            var session = context.LaravelSession();
            session.Flash("message", "Saved");
            session.Now("temporary", "Current request");
            return session.Get<string>("temporary");
        });
        app.MapGet("/keep", (HttpContext context) =>
        {
            context.LaravelSession().Keep("message");
            return "kept";
        });
        app.MapGet("/read", (HttpContext context) =>
        {
            var session = context.LaravelSession();
            Assert.False(session.Exists("temporary"));
            return session.Get("message", "missing");
        });
        await app.StartAsync();
        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(app.Urls.Single()) };
        using var response = await client.PostAsync("/flash", null);
        Assert.Equal("Current request", await response.Content.ReadAsStringAsync());
        Assert.Equal("kept", await client.GetStringAsync("/keep"));
        Assert.Equal("Saved", await client.GetStringAsync("/read"));
        Assert.Equal("missing", await client.GetStringAsync("/read"));
    }

    [Fact]
    public async Task StoresTypedValuesAcrossRequestsAndDistinguishesNull()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddDistributedMemoryCache();
        builder.Services.AddSession();
        await using var app = builder.Build();
        app.UseSession();
        app.MapPost("/store", (HttpContext context) =>
        {
            var session = context.LaravelSession();
            session.Put("name", "Taylor");
            session.Put<string?>("nullable", null);
            session.Push("items", 1);
            session.Push("items", 2);
            session.Put("profile.name", "Taylor");
            session.Put<string?>("profile.optional", null);
            return Results.NoContent();
        });
        app.MapGet("/read", (HttpContext context) =>
        {
            var session = context.LaravelSession();
            Assert.True(session.Exists("nullable"));
            Assert.False(session.Has("nullable"));
            Assert.True(session.Missing("absent"));
            Assert.Equal(new[] { 1, 2 }, session.Get<int[]>("items"));
            Assert.Equal(1, session.Get<int>("items.0"));
            session.Put("items.1", 3);
            session.Put("items.2", 4);
            Assert.Equal(new[] { 1, 3, 4 }, session.Get<int[]>("items"));
            session.Forget("items.0");
            Assert.True(session.Missing("items.0"));
            Assert.Equal(3, session.Get<int>("items.1"));
            Assert.Equal(4, session.Pull<int>("items.2"));
            Assert.True(session.Missing("items.2"));
            session.Put("profile.children.0.name", "Taylor");
            Assert.Equal("Taylor", session.Get<string>("profile.children.0.name"));
            session.Forget("profile.children.0.name");
            Assert.True(session.Missing("profile.children.0.name"));
            Assert.Equal("Taylor", session.Get<string>("profile.name"));
            Assert.True(session.Exists("profile.optional"));
            Assert.False(session.Has("profile.optional"));
            session.Forget("profile.name");
            Assert.False(session.Exists("profile.name"));
            Assert.True(session.Exists("profile.optional"));
            Assert.Equal(4, session.All().Count);
            return session.Pull<string>("name") ?? "missing";
        });
        await app.StartAsync();
        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(app.Urls.Single()) };
        using var stored = await client.PostAsync("/store", null);
        Assert.Equal(HttpStatusCode.NoContent, stored.StatusCode);
        Assert.Equal("Taylor", await client.GetStringAsync("/read"));
    }
}
