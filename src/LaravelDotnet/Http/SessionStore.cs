using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Http;

public sealed class SessionStore(ISession session)
{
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
}
