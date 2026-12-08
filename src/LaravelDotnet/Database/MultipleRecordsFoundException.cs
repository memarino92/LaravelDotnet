namespace LaravelDotnet.Database;

public sealed class MultipleRecordsFoundException(int count) : InvalidOperationException($"{count} records were found.")
{
    public int Count { get; } = count;
}
