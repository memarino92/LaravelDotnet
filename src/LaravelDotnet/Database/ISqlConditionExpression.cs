namespace LaravelDotnet.Database;

/// <summary>A trusted boolean SQL condition whose text is captured when configured.</summary>
public interface ISqlConditionExpression
{
    string Sql { get; }
}
