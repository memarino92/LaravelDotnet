using LaravelDotnet.Support;

namespace LaravelDotnet.Database.Eloquent;

public abstract class UlidModel : UniqueStringIdModel
{
    public override string NewUniqueId() => Str.Ulid().ToLowerInvariant();
    protected override bool IsValidUniqueId(object? value) => Str.IsUlid(value);
}
