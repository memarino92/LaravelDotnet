using System.Data.Common;
using System.Globalization;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class Model
{
    private int quietEventDepth;
    protected virtual IReadOnlyCollection<string> Refreshes => [];

    public int? Increment(DbConnection connection, string column, decimal amount = 1,
        IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        Increment(connection, column, (object)amount, extra, transaction);

    public int? Increment(DbConnection connection, string column, object amount,
        IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        AdjustAttributes(connection, new Dictionary<string, object?> { [column] = amount }, extra, false, transaction);

    public int? Decrement(DbConnection connection, string column, decimal amount = 1,
        IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        Decrement(connection, column, (object)amount, extra, transaction);

    public int? Decrement(DbConnection connection, string column, object amount,
        IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        AdjustAttributes(connection, new Dictionary<string, object?> { [column] = amount }, extra, true, transaction);

    public int? IncrementEach<TAmount>(DbConnection connection, IReadOnlyDictionary<string, TAmount> amounts,
        IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        AdjustAttributes(connection, BoxAmounts(amounts), extra, false, transaction);

    public int? DecrementEach<TAmount>(DbConnection connection, IReadOnlyDictionary<string, TAmount> amounts,
        IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        AdjustAttributes(connection, BoxAmounts(amounts), extra, true, transaction);

    public int IncrementQuietly(DbConnection connection, string column, decimal amount = 1,
        IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        WithoutModelEvents(() => Increment(connection, column, amount, extra, transaction)!.Value);

    public int IncrementQuietly(DbConnection connection, string column, object amount,
        IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        WithoutModelEvents(() => Increment(connection, column, amount, extra, transaction)!.Value);

    public int DecrementQuietly(DbConnection connection, string column, decimal amount = 1,
        IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        WithoutModelEvents(() => Decrement(connection, column, amount, extra, transaction)!.Value);

    public int DecrementQuietly(DbConnection connection, string column, object amount,
        IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        WithoutModelEvents(() => Decrement(connection, column, amount, extra, transaction)!.Value);

    public int IncrementEachQuietly<TAmount>(DbConnection connection, IReadOnlyDictionary<string, TAmount> amounts,
        IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        WithoutModelEvents(() => IncrementEach(connection, amounts, extra, transaction)!.Value);

    public int DecrementEachQuietly<TAmount>(DbConnection connection, IReadOnlyDictionary<string, TAmount> amounts,
        IReadOnlyDictionary<string, object?>? extra = null, DbTransaction? transaction = null) =>
        WithoutModelEvents(() => DecrementEach(connection, amounts, extra, transaction)!.Value);

    private int? AdjustAttributes(DbConnection connection, IReadOnlyDictionary<string, object?> amounts,
        IReadOnlyDictionary<string, object?>? extra, bool decrement, DbTransaction? transaction)
    {
        ArgumentNullException.ThrowIfNull(connection);
        foreach (var column in amounts.Keys) ArgumentException.ThrowIfNullOrEmpty(column);
        var query = new SqliteQueryBuilder(Table);
        if (!Exists)
        {
            if (UsesSoftDeletes) query.SetModelNullScope(DeletedAtColumn);
            return WriteAtomicAdjustment(connection, query, NumericAmounts(amounts), extra, decrement, transaction);
        }

        foreach (var (column, amount) in amounts)
        {
            var cast = DeviableCast(column);
            var value = cast is not null
                ? decrement ? cast.Decrement(this, column, amount, GetAttributes()) : cast.Increment(this, column, amount, GetAttributes())
                : AddNumeric(GetAttribute(column), amount, decrement);
            SetAttribute(column, value);
        }
        var values = extra is null ? new Dictionary<string, object?>() : new Dictionary<string, object?>(extra);
        ForceFill(values);
        var raw = GetAttributes();
        foreach (var key in values.Keys.ToArray())
            if (raw.TryGetValue(key, out var value)) values[key] = value;
        if (!FireEvent("updating")) return null;

        var databaseAmounts = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var (column, amount) in amounts)
        {
            if (DeviableCast(column) is not null)
            {
                var copy = CopyForAttributeWrite();
                copy.SetAttribute(column, amount);
                databaseAmounts[column] = NumericAmount(copy.GetAttributes().GetValueOrDefault(column));
            }
            else databaseAmounts[column] = NumericAmount(amount);
        }
        var affected = WriteAtomicAdjustment(connection, SetKeysForSaveQuery(query), databaseAmounts, values, decrement, transaction);
        RefreshSavedAttributes(connection, transaction);
        SyncChanges();
        FireEvent("updated", false);
        SyncOriginalAttributes(amounts.Keys.Concat(Refreshes).Distinct(StringComparer.Ordinal).ToArray());
        return affected;
    }

    private IDeviableAttributeCast? DeviableCast(string column) =>
        !runtimeCasts.ContainsKey(column) && CustomCasts.TryGetValue(column, out var cast) ? cast as IDeviableAttributeCast : null;

    internal int WriteAtomicAdjustment(DbConnection connection, SqliteQueryBuilder query,
        IReadOnlyDictionary<string, decimal> amounts, IReadOnlyDictionary<string, object?>? extra,
        bool decrement, DbTransaction? transaction, string? qualifier = null)
    {
        var values = AddUpdatedAtValues(extra, qualifier ?? Table);
        return decrement ? query.DecrementEach(connection, amounts, values, transaction)
            : query.IncrementEach(connection, amounts, values, transaction);
    }

    internal IReadOnlyDictionary<string, object?> AddUpdatedAtValues(IReadOnlyDictionary<string, object?>? extra, string qualifier)
    {
        var values = extra is null ? new Dictionary<string, object?>() : new Dictionary<string, object?>(extra);
        if (!UsesTimestamps() || UpdatedAtColumn is not { } column) return values;
        if (!values.TryGetValue(column, out var timestamp))
        {
            timestamp = FreshTimestamp().ToString(DateFormat, CultureInfo.InvariantCulture);
            if ((AttributeAccessors.TryGetValue(column, out var accessor) && accessor.Set is not null)
                || CustomCasts.ContainsKey(column) || TryCast(column, out _))
            {
                var instance = NewInstanceForHydration();
                instance.MergeCasts(runtimeCasts);
                instance.SetAttribute(column, timestamp);
                timestamp = instance.GetAttributes().GetValueOrDefault(column) ?? timestamp;
            }
        }
        values.TryAdd(qualifier + "." + column, timestamp);
        values.Remove(column);
        return values;
    }

    private void RefreshSavedAttributes(DbConnection connection, DbTransaction? transaction)
    {
        if (Refreshes.Count == 0) return;
        var row = SetKeysForSaveQuery(new SqliteQueryBuilder(Table)).Select(Refreshes.ToArray()).First(connection, transaction: transaction)
            ?? throw new ModelNotFoundException(GetType(), [GetKey()]);
        var values = new Dictionary<string, object?>(GetAttributes(), StringComparer.Ordinal);
        foreach (var (key, value) in row) values[key] = value;
        SetRawAttributes(values);
    }

    private Model CopyForAttributeWrite()
    {
        var copy = (Model)MemberwiseClone();
        copy.attributes = new(GetAttributes(), StringComparer.Ordinal);
        copy.original = new(original, StringComparer.Ordinal);
        copy.changes = new(changes, StringComparer.Ordinal);
        copy.accessorCache = new(accessorCache, StringComparer.Ordinal);
        copy.runtimeCasts = new(runtimeCasts, StringComparer.Ordinal);
        copy.relations = new(relations, StringComparer.Ordinal);
        copy.appended = new(appended, StringComparer.Ordinal);
        copy.hidden = hidden is null ? null : new(hidden, StringComparer.Ordinal);
        copy.visible = visible is null ? null : new(visible, StringComparer.Ordinal);
        return copy;
    }

    internal TResult WithoutModelEvents<TResult>(Func<TResult> action)
    {
        quietEventDepth++;
        try { return action(); }
        finally { quietEventDepth--; }
    }

    private static IReadOnlyDictionary<string, object?> BoxAmounts<TAmount>(IReadOnlyDictionary<string, TAmount> amounts)
    {
        ArgumentNullException.ThrowIfNull(amounts);
        return amounts.ToDictionary(pair => pair.Key, pair => (object?)pair.Value, StringComparer.Ordinal);
    }

    private static IReadOnlyDictionary<string, decimal> NumericAmounts(IReadOnlyDictionary<string, object?> amounts) =>
        amounts.ToDictionary(pair => pair.Key, pair => NumericAmount(pair.Value), StringComparer.Ordinal);

    private static decimal NumericAmount(object? amount) => amount switch
    {
        string text when decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) => number,
        byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal =>
            Convert.ToDecimal(amount, CultureInfo.InvariantCulture),
        _ => throw new ArgumentException("An increment or decrement amount must be numeric.", nameof(amount))
    };

    private static object AddNumeric(object? current, object? amount, bool decrement)
    {
        var delta = NumericAmount(amount) * (decrement ? -1 : 1);
        if (current is double or float) return Convert.ToDouble(current, CultureInfo.InvariantCulture) + (double)delta;
        var result = Convert.ToDecimal(current, CultureInfo.InvariantCulture) + delta;
        return current is not decimal && decimal.Truncate(result) == result && result >= long.MinValue && result <= long.MaxValue
            ? (object)(long)result : result;
    }
}
