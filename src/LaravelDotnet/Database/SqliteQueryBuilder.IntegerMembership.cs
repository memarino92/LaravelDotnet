using System.Globalization;
using LaravelDotnet.Support;

namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder WhereIntegerInRaw<T>(string column, IEnumerable<T> values) => AddIntegerMembership("and", column, values, false);
    public SqliteQueryBuilder OrWhereIntegerInRaw<T>(string column, IEnumerable<T> values) => AddIntegerMembership("or", column, values, false);
    public SqliteQueryBuilder WhereIntegerNotInRaw<T>(string column, IEnumerable<T> values) => AddIntegerMembership("and", column, values, true);
    public SqliteQueryBuilder OrWhereIntegerNotInRaw<T>(string column, IEnumerable<T> values) => AddIntegerMembership("or", column, values, true);

    private SqliteQueryBuilder AddIntegerMembership<T>(string conjunction, string column, IEnumerable<T> values, bool negate)
    {
        ArgumentNullException.ThrowIfNull(values);
        return AddIntegerMembershipSql(conjunction, Wrap(column), values, negate);
    }

    private SqliteQueryBuilder AddIntegerMembershipSql<T>(string conjunction, string identifier, IEnumerable<T> values, bool negate)
    {
        ArgumentNullException.ThrowIfNull(values);
        var integers = Arr.Flatten(values).Select(IntegerMembershipValue).ToArray();
        var predicate = integers.Length == 0 ? (negate ? "1 = 1" : "0 = 1")
            : identifier + (negate ? " not in (" : " in (") + string.Join(", ", integers.Select(value => value.ToString(CultureInfo.InvariantCulture))) + ")";
        AddPredicate(conjunction, predicate);
        return this;
    }

    private static long IntegerMembershipValue(object? value)
    {
        if (value is Enum enumeration) value = Convert.ChangeType(enumeration, Enum.GetUnderlyingType(enumeration.GetType()), CultureInfo.InvariantCulture);
        if (value is char character) value = character.ToString();
        if (value is DBNull) value = null;
        if (value is not (null or string or bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal))
            throw new ArgumentException("Integer membership values must be scalars or enums.", nameof(value));
        return DataNumber.Integer(value, 0, strict: false) ?? 0;
    }
}
