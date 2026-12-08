namespace LaravelDotnet.Support;

public sealed record Ulid
{
    private readonly string value;

    public Ulid(string value)
    {
        if (!Str.IsUlid(value)) throw new FormatException("Expected a 26-character ULID.");
        this.value = value.ToUpperInvariant();
    }

    public override string ToString() => value;
}
