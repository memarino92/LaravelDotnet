namespace LaravelDotnet.Database.Eloquent;

public sealed record ModelAttribute(Func<object?, object?>? Get = null, Func<object?, object?>? Set = null,
    bool Cache = false);
