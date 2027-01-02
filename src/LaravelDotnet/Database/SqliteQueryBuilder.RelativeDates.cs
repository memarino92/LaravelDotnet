using System.Globalization;

namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    private SqliteQueryBuilder AddRelativeDatePredicates(IEnumerable<string> columns, string comparison, bool dateOnly, string conjunction, TimeProvider? timeProvider)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var now = (timeProvider ?? TimeProvider.System).GetUtcNow();
        var value = now.UtcDateTime.ToString(dateOnly ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        foreach (var column in columns)
        {
            if (dateOnly)
            {
                if (conjunction == "or") OrWhereDate(column, comparison, value); else WhereDate(column, comparison, value);
            }
            else
            {
                if (conjunction == "or") OrWhere(column, comparison, value); else Where(column, comparison, value);
            }
        }
        return this;
    }
}
