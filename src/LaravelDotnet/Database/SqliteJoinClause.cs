namespace LaravelDotnet.Database;

public sealed class SqliteJoinClause
{
    private readonly List<string> conditions = [];

    internal SqliteJoinClause() { }

    public SqliteJoinClause On(string first, string second) => On(first, "=", second);

    public SqliteJoinClause On(string first, string comparison, string second) =>
        Add("and", new(first, comparison, second));

    public SqliteJoinClause OrOn(string first, string second) => OrOn(first, "=", second);

    public SqliteJoinClause OrOn(string first, string comparison, string second) =>
        Add("or", new(first, comparison, second));

    private SqliteJoinClause Add(string conjunction, ColumnComparison comparison)
    {
        var predicate = SqliteQueryBuilder.CompileColumnComparison(comparison);
        conditions.Add(conditions.Count == 0 ? predicate : $"{conjunction} {predicate}");
        return this;
    }

    internal string Compile() => conditions.Count == 0 ? "" : " on " + string.Join(" ", conditions);
}
