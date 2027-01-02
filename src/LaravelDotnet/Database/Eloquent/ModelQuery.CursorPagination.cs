using System.Globalization;
using LaravelDotnet.Pagination;

namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public CursorPaginator<T> CursorPaginate(int? perPage = null, Cursor? cursor = null, string cursorName = "cursor")
    {
        var size = perPage is null or 0 ? new T().PerPage : perPage.Value;
        ArgumentOutOfRangeException.ThrowIfNegative(size); ArgumentNullException.ThrowIfNull(cursorName);
        PrepareForRead();
        var columns = QueryBuilder.PrepareCursorPage(cursor, Qualify(new T().KeyName)); Limit((long)size + 1);
        return new(ReadPreparedModels(), size, CreateCursorParameterSelector(columns), cursor,
            new Dictionary<string, object?> { ["path"] = "/", ["cursorName"] = cursorName, ["parameters"] = columns.Select(column => column.Parameter).ToArray() });
    }
    /// <summary>Creates a selector without retaining the query/connection in the returned page.</summary>
    protected virtual Func<T, IReadOnlyDictionary<string, object?>> CreateCursorParameterSelector(IReadOnlyList<(string Parameter, string Attribute)> columns)
        => model => SelectCursorParameters(model, columns);
    private static IReadOnlyDictionary<string, object?> SelectCursorParameters(T model, IReadOnlyList<(string Parameter, string Attribute)> columns)
    {
        var parameters = new Dictionary<string, object?>(); var attributes = model.GetAttributes();
        foreach (var column in columns)
        {
            var separator = column.Parameter.LastIndexOf('.'); var table = separator < 0 ? column.Parameter : column.Parameter[..separator];
            object? value = null;
            foreach (var relation in model.GetRelations().Values)
                if (relation is Pivot pivot && pivot.Table == table && pivot.GetAttribute(column.Attribute) is { } pivotValue) { value = pivotValue; break; }
            value ??= attributes.ContainsKey(column.Parameter) ? model.GetAttribute(column.Parameter) : null;
            value ??= model.GetAttribute(column.Attribute);
            parameters[column.Parameter] = value switch
            {
                DateTimeOffset date => date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                DateTime date => date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                LaravelDotnet.Support.Stringable text => text.ToString(), _ => value,
            };
        }
        return parameters;
    }
}
