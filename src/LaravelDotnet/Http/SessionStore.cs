using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;

namespace LaravelDotnet.Http;

public sealed class SessionStore(ISession session)
{
    public MessageBag GetErrors(string bag = "default")
    {
        var groups = Get<Dictionary<string, Dictionary<string, string[]>>>("errors");
        return groups?.TryGetValue(bag, out var messages) == true ? new MessageBag(messages) : new MessageBag();
    }

    public void FlashErrors(MessageBag errors, string bag = "default")
    {
        ArgumentNullException.ThrowIfNull(errors);
        var groups = Get<Dictionary<string, Dictionary<string, string[]>>>("errors") ?? new();
        groups[bag] = errors.ToDictionary();
        Flash("errors", groups);
    }

    public void PasswordConfirmed(TimeProvider? clock = null) =>
        Put("auth.password_confirmed_at", (clock ?? TimeProvider.System).GetUtcNow().ToUnixTimeSeconds());

    public void FlashInput(IReadOnlyDictionary<string, object?> input) => Flash("_old_input", input);
    public T? GetOldInput<T>(string? key = null, T? defaultValue = default) =>
        Get(key is null ? "_old_input" : "_old_input." + key, defaultValue);
    public bool HasOldInput(string? key = null) => key is null
        ? Get<Dictionary<string, JsonElement>>("_old_input") is { Count: > 0 }
        : Exists("_old_input." + key);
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
        TryRead(key, out var node) ? (node is null ? default : node.Deserialize<T>()) : defaultValue;

    public void Put<T>(string key, T value)
    {
        if (!key.Contains('.') || session.TryGetValue(key, out _))
        {
            session.SetString(key, JsonSerializer.Serialize(value));
            return;
        }
        var rootKey = key.Split('.')[0];
        var values = ReadRoot(rootKey);
        Arr.SetPath(values, key, value);
        session.SetString(rootKey, JsonSerializer.Serialize(values[rootKey]));
    }
    public bool Exists(params string[] keys) => keys.All(key => TryRead(key, out _));
    public bool Has(params string[] keys) => keys.All(key => TryRead(key, out var node) && node is not null);
    public bool HasAny(params string[] keys) => keys.Any(key => Has(key));
    public bool Missing(params string[] keys) => !Exists(keys);

    public void Put(IReadOnlyDictionary<string, object?> values)
    {
        foreach (var (key, value) in values) Put(key, value);
    }

    public void Replace(IReadOnlyDictionary<string, object?> values) => Put(values);

    public T? Remember<T>(string key, Func<T> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        if (Has(key)) return Get<T>(key);
        var value = factory();
        Put(key, value);
        return value;
    }

    public long Increment(string key, long amount = 1)
    {
        var value = checked(Get<long>(key) + amount);
        Put(key, value);
        return value;
    }

    public long Decrement(string key, long amount = 1) => Increment(key, checked(-amount));

    public IReadOnlyDictionary<string, JsonElement> Only(params string[] keys)
    {
        var selected = keys.ToHashSet(StringComparer.Ordinal);
        return All().Where(entry => selected.Contains(entry.Key)).ToDictionary();
    }

    public IReadOnlyDictionary<string, JsonElement> Except(params string[] keys)
    {
        var values = session.Keys.ToDictionary(key => key,
            key => ReadValue(session.GetString(key)!));
        Arr.Forget(values, keys);
        return values.ToDictionary(entry => entry.Key, entry => JsonSerializer.SerializeToElement(entry.Value));
    }
    public void Forget(params string[] keys)
    {
        foreach (var key in keys)
        {
            if (session.TryGetValue(key, out _)) { session.Remove(key); continue; }
            var parts = key.Split('.');
            if (parts.Length < 2 || session.GetString(parts[0]) is not { } json) continue;
            var values = new Dictionary<string, object?> { [parts[0]] = ReadValue(json) };
            Arr.Forget(values, key);
            session.SetString(parts[0], JsonSerializer.Serialize(values[parts[0]]));
        }
    }

    private bool TryRead(string key, out JsonNode? node)
    {
        if (session.GetString(key) is { } exact) { node = JsonNode.Parse(exact); return true; }
        var values = ReadRoot(key.Split('.')[0]);
        var found = Arr.TryGet(values, key, out var value);
        node = found ? JsonSerializer.SerializeToNode(value) : null;
        return found;
    }

    private Dictionary<string, object?> ReadRoot(string key) => session.GetString(key) is { } json
        ? new() { [key] = ReadValue(json) } : new();

    private static object? ReadValue(string json) => Expand(JsonSerializer.Deserialize<JsonElement>(json));

    // Expand containers for dotted array operations, retaining JSON scalars without numeric coercion.
    private static object? Expand(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(property => property.Name,
            property => Expand(property.Value), StringComparer.Ordinal),
        JsonValueKind.Array => value.EnumerateArray().Select(Expand).ToArray(),
        JsonValueKind.Null => null,
        _ => value
    };

    public void Flush() => session.Clear();

    public T? Pull<T>(string key, T? defaultValue = default)
    {
        var value = Get(key, defaultValue);
        Forget(key);
        return value;
    }

    public T? Remove<T>(string key) => Pull<T>(key);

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
    public static async Task FlashInputAsync(this HttpContext context, IEnumerable<string>? except = null,
        CancellationToken cancellationToken = default)
    {
        var input = await context.Request.ReadLaravelInputAsync(cancellationToken);
        var values = LaravelDotnet.Support.Arr.Except(input.Input(), (except ?? []).ToArray());
        context.LaravelSession().FlashInput(values);
    }

    public static SessionStore LaravelSession(this HttpContext context) => new(context.Session);

    public static IApplicationBuilder UseLaravelSession(this IApplicationBuilder app)
    {
        app.UseSession();
        return app.Use(async (context, next) =>
        {
            var aged = false;
            void AgeFlashData()
            {
                if (aged) return;
                aged = true;
                context.LaravelSession().AgeFlashData();
            }
            context.Response.OnStarting(() => { AgeFlashData(); return Task.CompletedTask; });
            try { await next(context); }
            finally { AgeFlashData(); }
        });
    }
}
