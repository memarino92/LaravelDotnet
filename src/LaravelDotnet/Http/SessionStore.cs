using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;

namespace LaravelDotnet.Http;

public sealed class SessionStore(ISession session)
{
    public void Flash<T>(string key, T value)
    {
        Put(key, value);
        Put("_flash.new", (Get<string[]>("_flash.new") ?? []).Append(key).Distinct().ToArray());
        Put("_flash.old", (Get<string[]>("_flash.old") ?? []).Except(new[] { key }).ToArray());
    }

    public void Now<T>(string key, T value)
    {
        Put(key, value);
        Put("_flash.old", (Get<string[]>("_flash.old") ?? []).Append(key).Distinct().ToArray());
    }

    public void Reflash()
    {
        Keep(Get<string[]>("_flash.old") ?? []);
    }

    public void Keep(params string[] keys)
    {
        Put("_flash.new", (Get<string[]>("_flash.new") ?? []).Concat(keys).Distinct().ToArray());
        Put("_flash.old", (Get<string[]>("_flash.old") ?? []).Except(keys).ToArray());
    }

    public void AgeFlashData()
    {
        Forget(Get<string[]>("_flash.old") ?? []);
        Put("_flash.old", Get<string[]>("_flash.new") ?? []);
        Put("_flash.new", Array.Empty<string>());
    }
    public T? Get<T>(string key, T? defaultValue = default) =>
        session.GetString(key) is { } json ? JsonSerializer.Deserialize<T>(json) : defaultValue;

    public void Put<T>(string key, T value) => session.SetString(key, JsonSerializer.Serialize(value));
    public bool Exists(string key) => session.TryGetValue(key, out _);
    public bool Has(string key) => session.GetString(key) is { } json && json != "null";
    public bool Missing(string key) => !Exists(key);
    public void Forget(params string[] keys) { foreach (var key in keys) session.Remove(key); }
    public void Flush() => session.Clear();

    public T? Pull<T>(string key, T? defaultValue = default)
    {
        var value = Get(key, defaultValue);
        Forget(key);
        return value;
    }

    public void Push<T>(string key, T value)
    {
        var items = Get<List<T>>(key) ?? [];
        items.Add(value);
        Put(key, items);
    }

    public IReadOnlyDictionary<string, JsonElement> All() => session.Keys
        .ToDictionary(key => key, key => JsonSerializer.Deserialize<JsonElement>(session.GetString(key)!));
}

public static class SessionRequestExtensions
{
    public static SessionStore LaravelSession(this HttpContext context) => new(context.Session);

    public static IApplicationBuilder UseLaravelSession(this IApplicationBuilder app)
    {
        app.UseSession();
        return app.Use(async (context, next) =>
        {
            try { await next(context); }
            finally { context.LaravelSession().AgeFlashData(); }
        });
    }
}
