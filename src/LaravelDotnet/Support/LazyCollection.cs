using System.Collections;
using System.Globalization;
using System.Runtime.ExceptionServices;

namespace LaravelDotnet.Support;

public sealed partial class LazyCollection : IEnumerable<KeyValuePair<string, object?>>
{
    private readonly Func<IEnumerable<KeyValuePair<string, object?>>> entries;

    private LazyCollection(Func<IEnumerable<KeyValuePair<string, object?>>> entries) => this.entries = entries;

    public static LazyCollection Range(int from, int to, int step = 1)
    {
        if (step == 0) throw new ArgumentOutOfRangeException(nameof(step));
        var stride = Math.Abs((long)step);
        var increment = from <= to ? stride : -stride;
        return new LazyCollection(Enumerate);

        IEnumerable<KeyValuePair<string, object?>> Enumerate()
        {
            long index = 0;
            for (long value = from; increment > 0 ? value <= to : value >= to; value += increment)
                yield return KeyValuePair.Create<string, object?>((index++).ToString(CultureInfo.InvariantCulture), (int)value);
        }
    }

    public static LazyCollection Times(int count, Func<int, object?>? callback = null)
    {
        if (count < 1) return Make();
        var numbers = Range(1, count);
        return callback is null ? numbers : numbers.Map(value => callback((int)value!));
    }

    public static LazyCollection Make(object? items = null)
    {
        if (items is LazyCollection lazy) return new LazyCollection(() => lazy);
        var snapshot = new Collection(items);
        return new LazyCollection(() => snapshot);
    }

    public static LazyCollection FromFactory(Func<object?> source) => new(() =>
    {
        var items = source();
        return items is IEnumerable sequence && items is not string
            ? Arr.IterableEntries(sequence) : new Collection(items);
    });

    public Dictionary<string, object?> All()
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in this) result[key] = value;
        return result;
    }

    public Collection Collect() => new(All());

    public LazyCollection Reverse() => new(() => Collect().Reverse());

    public LazyCollection Sort(CollectionSortMode mode = CollectionSortMode.Regular) => new(() => Collect().Sort(mode));

    public LazyCollection Sort(Comparison<object?> comparison) => new(() => Collect().Sort(comparison));

    public LazyCollection SortDesc(CollectionSortMode mode = CollectionSortMode.Regular) => new(() => Collect().SortDesc(mode));

    public LazyCollection SortBy(string path, CollectionSortMode mode = CollectionSortMode.Regular, bool descending = false) =>
        SortBy(Collection.FieldSelector(path), mode, descending);

    public LazyCollection SortBy(Func<object?, object?> selector, CollectionSortMode mode = CollectionSortMode.Regular, bool descending = false) =>
        SortBy((row, _) => selector(row), mode, descending);

    public LazyCollection SortBy(Func<object?, string, object?> selector, CollectionSortMode mode = CollectionSortMode.Regular, bool descending = false) =>
        new(() => Collect().SortBy(selector, mode, descending));

    public LazyCollection SortByDesc(string path, CollectionSortMode mode = CollectionSortMode.Regular) =>
        SortBy(path, mode, descending: true);

    public LazyCollection SortByDesc(Func<object?, object?> selector, CollectionSortMode mode = CollectionSortMode.Regular) =>
        SortBy(selector, mode, descending: true);

    public LazyCollection SortByDesc(Func<object?, string, object?> selector, CollectionSortMode mode = CollectionSortMode.Regular) =>
        SortBy(selector, mode, descending: true);

    public LazyCollection SortByMany(IEnumerable<(string Path, bool Descending)> fields, CollectionSortMode mode = CollectionSortMode.Regular)
    {
        var levels = fields.ToArray();
        return new(() => Collect().SortByMany(levels, mode));
    }

    public LazyCollection SortKeys() => new(() => Collect().SortKeys());

    public LazyCollection SortKeysDesc() => new(() => Collect().SortKeysDesc());

    public LazyCollection SortKeysUsing(Comparison<string> comparison) => new(() => Collect().SortKeysUsing(comparison));

    public LazyCollection Concat(IEnumerable source)
    {
        return new(() => Reindex(ValuesInOrder()));

        IEnumerable<object?> ValuesInOrder()
        {
            foreach (var pair in this) yield return pair.Value;
            foreach (var pair in Arr.IterableEntries(source)) yield return pair.Value;
        }
    }

    public LazyCollection Pad(int size, object? value)
    {
        var padding = Arr.Copy(value);
        if (size < 0) return new(() => Collect().Pad(size, padding));
        return new(AppendPadding);

        IEnumerable<KeyValuePair<string, object?>> AppendPadding()
        {
            long count = 0;
            long highestKey = -1;
            foreach (var pair in this)
            {
                count++;
                if (Arr.TryNumericKey(pair.Key, out var index)) highestKey = Math.Max(highestKey, index);
                yield return pair;
            }
            while (count++ < size)
            {
                highestKey = checked(highestKey + 1);
                yield return KeyValuePair.Create(highestKey.ToString(CultureInfo.InvariantCulture), padding);
            }
        }
    }

    public LazyCollection SelectFields(params string[]? fields)
    {
        if (fields is null) return new(() => this);
        var selected = fields.ToArray();
        return new(() => Reindex(this.Select(pair => Arr.SelectRow(pair.Value, selected))));
    }

    public LazyCollection SelectFieldsFrom(Collection fields) => SelectFields(fields.Items.Values.Select(Arr.RowKey).ToArray());

    public LazyCollection Only(params string[]? keys)
    {
        if (keys is null) return new(() => this);
        var requested = keys.ToHashSet(StringComparer.Ordinal);
        return new(Enumerate);

        IEnumerable<KeyValuePair<string, object?>> Enumerate()
        {
            var remaining = new HashSet<string>(requested, StringComparer.Ordinal);
            foreach (var pair in this)
            {
                if (!remaining.Remove(pair.Key)) continue;
                yield return pair;
                if (remaining.Count == 0) yield break;
            }
        }
    }

    public LazyCollection OnlyFrom(Collection keys) => Only(keys.Items.Values.Select(Arr.RowKey).ToArray());

    public LazyCollection Except(params string[]? keys)
    {
        var excluded = keys?.ToArray();
        return new(() => Collect().Except(excluded));
    }

    public LazyCollection ExceptFrom(Collection keys) => new(() => Collect().ExceptFrom(keys));

    public object? Min(string? path = null) => Collection.Extremum(this, Collection.FieldSelector(path), maximum: false);

    public object? Max(string? path = null) => Collection.Extremum(this, Collection.FieldSelector(path), maximum: true);

    public object? Min(Func<object?, object?> selector) => Collection.Extremum(this, (value, _) => selector(value), maximum: false);

    public object? Max(Func<object?, object?> selector) => Collection.Extremum(this, (value, _) => selector(value), maximum: true);

    public object Sum(string? path = null) => Sum(Collection.FieldSelector(path));

    public object Sum(Func<object?, object?> selector) => Sum((value, _) => selector(value));

    public object Sum(Func<object?, string, object?> selector) => Collection.NumericAggregate(this, selector, average: false)!;

    public object? Average(string? path = null) => Average(Collection.FieldSelector(path));

    public object? Average(Func<object?, object?> selector) => Average((value, _) => selector(value));

    public object? Average(Func<object?, string, object?> selector) => Collection.NumericAggregate(this, selector, average: true);

    public object? Median(string? path = null) => Collect().Median(path);

    public object?[]? Mode(string? path = null) => Collect().Mode(path);

    public T Reduce<T>(Func<T, object?, string, T> reducer, T initial) =>
        this.Aggregate(initial, (carry, entry) => reducer(carry, entry.Value, entry.Key));

    public object? Reduce(Func<object?, object?, string, object?> reducer) => Reduce(reducer, null);

    public T ReduceInto<T>(T initial, CollectionAccumulator<T> accumulator)
    {
        foreach (var (key, value) in this) accumulator(ref initial, value, key);
        return initial;
    }

    public object?[] ReduceSpread(Func<object?[], object?, string, object?[]> reducer, params object?[] initial) =>
        Reduce((carry, value, key) => reducer(carry, value, key) ??
            throw new InvalidOperationException("The reducer must return an array of accumulators."), initial);

    public bool Every(Func<object?, string, bool> predicate) => Arr.Every(this, predicate);

    public bool Every(Func<object?, bool> predicate) => Every((value, _) => predicate(value));

    public bool Every(string path)
    {
        var select = Collection.FieldSelector(path);
        return Every((row, key) => Arr.Truthy(select(row, key)));
    }

    public bool Every(string path, object? expected) => Every(path, "=", expected);

    public bool Every(string path, string comparison, object? expected) =>
        Every(Collection.FieldPredicate(path, comparison, expected));

    public (LazyCollection Matching, LazyCollection Remaining) Partition(Func<object?, string, bool> predicate)
    {
        var matching = new Dictionary<string, object?>(StringComparer.Ordinal);
        var remaining = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in this)
        {
            var target = predicate(Arr.Copy(value), key) ? matching : remaining;
            target[key] = value;
        }
        return (Make(matching), Make(remaining));
    }

    public (LazyCollection Matching, LazyCollection Remaining) Partition(Func<object?, bool> predicate) =>
        Partition((value, _) => predicate(value));

    public (LazyCollection Matching, LazyCollection Remaining) Partition(string path)
    {
        var field = Collection.FieldSelector(path);
        return Partition((row, key) => Arr.Truthy(field(row, key)));
    }

    public (LazyCollection Matching, LazyCollection Remaining) Partition(string path, object? expected) =>
        Partition(path, "=", expected);

    public (LazyCollection Matching, LazyCollection Remaining) Partition(string path, string comparison, object? expected) =>
        Partition(Collection.FieldPredicate(path, comparison, expected));

    public LazyCollection MapToDictionary(Func<object?, string, (string Key, object? Value)> selector) =>
        new(() => Collect().MapToDictionary(selector));

    public LazyCollection MapToGroups(Func<object?, string, (string Key, object? Value)> selector) =>
        MapToDictionary(selector).Map(Make);

    public LazyCollection GroupBy(string path, bool preserveKeys = false) =>
        GroupByValue(Collection.FieldSelector(path), preserveKeys);

    public LazyCollection GroupByValue(Func<object?, object?> selector, bool preserveKeys = false) =>
        GroupByValue((row, _) => selector(row), preserveKeys);

    public LazyCollection GroupByValue(Func<object?, string, object?> selector, bool preserveKeys = false) =>
        new(() => Collect().GroupByValue(selector, preserveKeys));

    public LazyCollection GroupByMany(IEnumerable<string> paths, bool preserveKeys = false) =>
        GroupByMany(paths.Select(Collection.FieldSelector), preserveKeys);

    public LazyCollection GroupByMany(IEnumerable<Func<object?, string, object?>> selectors, bool preserveKeys = false)
    {
        var levels = selectors.ToArray();
        return new(() => Collect().GroupByMany(levels, preserveKeys));
    }

    public LazyCollection Duplicates(string? path = null, bool strict = false) =>
        Duplicates(Collection.FieldSelector(path), strict);

    public LazyCollection Duplicates(Func<object?, object?> selector, bool strict = false) =>
        Duplicates((value, _) => selector(value), strict);

    public LazyCollection Duplicates(Func<object?, string, object?> selector, bool strict = false) =>
        new(() => Collect().Duplicates(selector, strict));

    public LazyCollection CountBy(string? path = null) => CountBy(Collection.FieldSelector(path));

    public LazyCollection CountBy(Func<object?, object?> selector) => CountBy((value, _) => selector(value));

    public LazyCollection CountBy(Func<object?, string, object?> selector) => new(() => Collection.CountGroups(this, selector));

    public LazyCollection Pluck(string? valuePath, string? keyPath = null)
    {
        var keySegments = keyPath?.Split('.');
        return PluckBy(valuePath, keySegments is null ? null : row => Arr.ReadRowPath(row, keySegments, 0));
    }

    public LazyCollection PluckBy(string? valuePath, Func<object?, object?>? keySelector)
    {
        var segments = valuePath?.Split('.') ?? [];
        return PluckBy(row => Arr.ReadRowPath(row, segments, 0), keySelector);
    }

    public LazyCollection PluckBy(Func<object?, object?> valueSelector, Func<object?, object?>? keySelector = null)
    {
        if (keySelector is null) return new(() => Reindex(this.Select(pair => valueSelector(pair.Value))));
        return new(() => this.Select(pair =>
        {
            var value = valueSelector(pair.Value);
            return KeyValuePair.Create(Arr.RowKey(keySelector(pair.Value)), value);
        }));
    }

    public LazyCollection KeyBy(string path) => KeyBy(Collection.FieldSelector(path));

    public LazyCollection KeyBy(Func<object?, object?> selector) => KeyBy((row, _) => selector(row));

    public LazyCollection KeyBy(Func<object?, string, object?> selector) =>
        new(() => this.Select(pair => KeyValuePair.Create(
            Collection.SelectedKey(selector(Arr.Copy(pair.Value), pair.Key)), pair.Value)));

    public LazyCollection WhereNull(string? path = null) => WhereField(path, "===", null);

    public LazyCollection WhereNotNull(string? path = null) => WhereField(path, "!==", null);

    public LazyCollection WhereBetween(string? path, object? bounds) =>
        Filter(Collection.RangePredicate(path, bounds, include: true));

    public LazyCollection WhereNotBetween(string? path, object? bounds) =>
        Filter(Collection.RangePredicate(path, bounds, include: false));

    public LazyCollection WhereIn(string? path, object? values, bool strict = false) =>
        Filter(Collection.MembershipPredicate(path, values, strict, include: true));

    public LazyCollection WhereNotIn(string? path, object? values, bool strict = false) =>
        Filter(Collection.MembershipPredicate(path, values, strict, include: false));

    public LazyCollection WhereField(string? path) => WhereField(path, "=", true);

    public LazyCollection WhereField(string? path, object? expected) => WhereField(path, "=", expected);

    public LazyCollection WhereField(string? path, string comparison, object? expected) =>
        Filter(Collection.FieldPredicate(path, comparison, expected));

    public object? FirstWhere(string? path) => FirstWhere(path, "=", true);

    public object? FirstWhere(string? path, object? expected) => FirstWhere(path, "=", expected);

    public object? FirstWhere(string? path, string comparison, object? expected) =>
        First(Collection.FieldPredicate(path, comparison, expected));

    public object? FirstWhere(Func<object?, bool> predicate) => First(predicate);

    public object? FirstWhere(Func<object?, string, bool> predicate) => First(predicate);

    public object? Sole(Func<object?, string, bool>? predicate = null) =>
        (predicate is null ? this : Filter(predicate)).Take(2).Collect().Sole();

    public object? Sole(Func<object?, bool> predicate) => Sole((value, _) => predicate(value));

    public object? Sole(string path, object? expected) => Sole(path, "=", expected);

    public object? Sole(string path, string comparison, object? expected) =>
        Sole(Collection.FieldPredicate(path, comparison, expected));

    public object? FirstOrFail(Func<object?, string, bool>? predicate = null) =>
        FirstOrElse(() => throw new KeyNotFoundException("No matching item was found."), predicate);

    public object? FirstOrFail(Func<object?, bool> predicate) => FirstOrFail((value, _) => predicate(value));

    public object? FirstOrFail(string path, object? expected) => FirstOrFail(path, "=", expected);

    public object? FirstOrFail(string path, string comparison, object? expected) =>
        FirstOrFail(Collection.FieldPredicate(path, comparison, expected));

    public object? First(Func<object?, string, bool>? predicate = null, object? fallback = null) =>
        Arr.First(this, predicate, fallback);

    public object? First(Func<object?, bool> predicate, object? fallback = null) =>
        First((value, _) => predicate(value), fallback);

    public object? FirstOrElse(Func<object?> fallback, Func<object?, string, bool>? predicate = null) =>
        Arr.FirstOrElse(this, fallback, predicate);

    public object? Last(Func<object?, string, bool>? predicate = null, object? fallback = null) =>
        LastOrElse(() => fallback, predicate);

    public object? Last(Func<object?, bool> predicate, object? fallback = null) =>
        Last((value, _) => predicate(value), fallback);

    public object? LastOrElse(Func<object?> fallback, Func<object?, string, bool>? predicate = null)
    {
        var found = false;
        object? last = null;
        foreach (var (key, value) in this)
        {
            if (predicate is not null && !predicate(value, key)) continue;
            found = true;
            last = value;
        }
        return found ? last : fallback();
    }

    public object? Get(string? key, object? fallback = null) =>
        key is null ? null : Arr.First(this, (_, candidate) => Arr.ValuesEqual(candidate, key, strict: false), fallback);

    public object? GetOrElse(string? key, Func<object?> fallback) =>
        key is null ? null : Arr.FirstOrElse(this, fallback, (_, candidate) => Arr.ValuesEqual(candidate, key, strict: false));

    public LazyCollection Nth(int step, int offset = 0)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(step, 1);
        return new LazyCollection(() => Reindex(SelectedValues()));

        IEnumerable<object?> SelectedValues()
        {
            long position = 0;
            foreach (var pair in Slice(offset))
                if (position++ % step == 0) yield return pair.Value;
        }
    }

    public LazyCollection Sliding(int size = 2, int step = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(step, 1);
        return new LazyCollection(() => Reindex(Windows()));

        IEnumerable<LazyCollection> Windows()
        {
            var window = new Dictionary<string, object?>(StringComparer.Ordinal);
            var skip = 0;
            foreach (var (key, value) in this)
            {
                if (skip > 0)
                {
                    skip--;
                    continue;
                }
                window[key] = value;
                if (window.Count < size) continue;
                yield return Make(window);
                window = window.Skip(step).ToDictionary(StringComparer.Ordinal);
                skip = Math.Max(0, step - size);
            }
        }
    }

    public LazyCollection ChunkWhile(Func<object?, string, Collection, bool> continues)
    {
        return new LazyCollection(() => Reindex(Groups()));

        IEnumerable<LazyCollection> Groups()
        {
            var group = new Collection();
            foreach (var (key, value) in this)
            {
                if (group.IsNotEmpty && !continues(Arr.Copy(value), key, group))
                {
                    yield return Make(group);
                    group = new Collection();
                }
                group.Put(key, value);
            }
            if (group.IsNotEmpty) yield return Make(group);
        }
    }

    public LazyCollection Chunk(int size, bool preserveKeys = true)
    {
        if (size <= 0) return Make();
        return new LazyCollection(() => Reindex(Groups()));

        IEnumerable<LazyCollection> Groups()
        {
            var group = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var (key, value) in this)
            {
                group[preserveKeys ? key : group.Count.ToString(CultureInfo.InvariantCulture)] = value;
                if (group.Count < size) continue;
                yield return Make(group);
                group.Clear();
            }
            if (group.Count > 0) yield return Make(group);
        }
    }

    public LazyCollection Values() => new(() => Reindex(this.Select(pair => pair.Value)));

    public LazyCollection Keys() => new(() => Reindex(this.Select(pair => pair.Key)));

    private static IEnumerable<KeyValuePair<string, object?>> Reindex(IEnumerable<object?> values)
    {
        long index = 0;
        foreach (var value in values)
            yield return KeyValuePair.Create((index++).ToString(CultureInfo.InvariantCulture), value);
    }

    public LazyCollection Flip() => new(() => this
        .Where(pair => pair.Value is string || Arr.Integral(pair.Value))
        .Select(pair => KeyValuePair.Create<string, object?>(Arr.RowKey(pair.Value), pair.Key)));

    public LazyCollection Remember()
    {
        var cache = new List<KeyValuePair<string, object?>>();
        var gate = new object();
        IEnumerator<KeyValuePair<string, object?>>? source = GetEnumerator();
        ExceptionDispatchInfo? failure = null;
        return new LazyCollection(Replay);

        IEnumerable<KeyValuePair<string, object?>> Replay()
        {
            for (var index = 0; ; index++)
            {
                KeyValuePair<string, object?> pair;
                lock (gate)
                {
                    if (index == cache.Count)
                    {
                        failure?.Throw();
                        if (source is null) yield break;
                        try
                        {
                            if (!source.MoveNext())
                            {
                                source.Dispose();
                                source = null;
                                yield break;
                            }
                            cache.Add(source.Current);
                        }
                        catch (Exception exception)
                        {
                            failure = ExceptionDispatchInfo.Capture(exception);
                            source?.Dispose();
                            source = null;
                            throw;
                        }
                    }
                    pair = cache[index];
                }
                yield return pair;
            }
        }
    }

    public LazyCollection Shuffle() => new(() => Collect().Shuffle());

    public object? Random() => Collect().Random();

    public LazyCollection Random(int count, bool preserveKeys = false) => Make(Collect().Random(count, preserveKeys));

    public LazyCollection Random(string count, bool preserveKeys = false) => Make(Collect().Random(count, preserveKeys));

    public LazyCollection Random(Func<Collection, int> count, bool preserveKeys = false) =>
        Make(Collect().Random(count, preserveKeys));

    public LazyCollection Collapse() => new(() => CollapseEntries(preserveKeys: false));

    public LazyCollection CollapseWithKeys() => new(() => CollapseEntries(preserveKeys: true));

    private IEnumerable<KeyValuePair<string, object?>> CollapseEntries(bool preserveKeys)
    {
        long index = 0;
        foreach (var row in this)
        {
            if (row.Value is not IEnumerable nested || row.Value is string) continue;
            foreach (var pair in Arr.IterableEntries(nested))
                yield return preserveKeys ? pair : KeyValuePair.Create((index++).ToString(CultureInfo.InvariantCulture), pair.Value);
        }
    }

    public LazyCollection Dot(int depth = int.MaxValue) => new(() => Collect().Dot(depth));

    public LazyCollection Undot() => new(() => Collect().Undot());

    public object? Before(object? expected, bool strict = false) =>
        BeforeBy(value => Arr.ValuesEqual(value, expected, strict));

    public object? After(object? expected, bool strict = false) =>
        AfterBy(value => Arr.ValuesEqual(value, expected, strict));

    public object? BeforeBy(Func<object?, bool> predicate) => BeforeBy((value, _) => predicate(value));

    public object? AfterBy(Func<object?, bool> predicate) => AfterBy((value, _) => predicate(value));

    public object? BeforeBy(Func<object?, string, bool> predicate) => Collection.FindPrevious(this, predicate);

    public object? AfterBy(Func<object?, string, bool> predicate) => Collection.FindNext(this, predicate);

    public bool HasSole() => Take(2).Count() == 1;

    public bool HasMany() => Take(2).Count() == 2;

    public bool HasSole(Func<object?, string, bool> predicate) => Filter(predicate).HasSole();

    public bool HasMany(Func<object?, string, bool> predicate) => Filter(predicate).HasMany();

    public bool HasSole(Func<object?, bool> predicate) => Filter(predicate).HasSole();

    public bool HasMany(Func<object?, bool> predicate) => Filter(predicate).HasMany();

    public bool HasSole(string path, object? expected) => HasSole(path, "=", expected);

    public bool HasMany(string path, object? expected) => HasMany(path, "=", expected);

    public bool HasSole(string path, string comparison, object? expected) =>
        HasSole(Collection.FieldPredicate(path, comparison, expected));

    public bool HasMany(string path, string comparison, object? expected) =>
        HasMany(Collection.FieldPredicate(path, comparison, expected));

    public bool ContainsOneItem() => HasSole();

    public bool ContainsOneItem(Func<object?, bool> predicate) => HasSole(predicate);

    public bool ContainsOneItem(Func<object?, string, bool> predicate) => HasSole(predicate);

    public bool ContainsManyItems() => HasMany();

    public LazyCollection Eager() => Make(All());

    public bool Has(params string[] keys)
    {
        var remaining = keys.ToHashSet(StringComparer.Ordinal);
        foreach (var pair in this)
        {
            remaining.Remove(pair.Key);
            if (remaining.Count == 0) return true;
        }
        return false;
    }

    public bool HasAny(params string[] keys)
    {
        var wanted = keys.ToHashSet(StringComparer.Ordinal);
        return this.Any(pair => wanted.Contains(pair.Key));
    }

    public bool Contains(object? value, bool strict = false) =>
        ContainsBy((candidate, _) => Arr.ValuesEqual(candidate, value, strict));

    public bool DoesntContain(object? value, bool strict = false) => !Contains(value, strict);

    public string? Search(object? expected, bool strict = false) =>
        SearchBy((value, _) => Arr.ValuesEqual(value, expected, strict));

    public string? SearchBy(Func<object?, bool> predicate) => SearchBy((value, _) => predicate(value));

    public string? SearchBy(Func<object?, string, bool> predicate)
    {
        foreach (var (key, value) in this)
            if (predicate(value, key)) return key;
        return null;
    }

    public bool ContainsBy(Func<object?, string, bool> predicate) => this.Any(pair => predicate(pair.Value, pair.Key));

    public bool ContainsBy(Func<object?, bool> predicate) => ContainsBy((value, _) => predicate(value));

    public bool ContainsWhere(string path, string comparison, object? expected) =>
        ContainsBy(Collection.FieldPredicate(path, comparison, expected));

    public bool ContainsField(string path, object? expected, bool strict = false) =>
        ContainsWhere(path, strict ? "===" : "=", expected);

    public LazyCollection Map(Func<object?, string, object?> selector) =>
        new(() => this.Select(pair => KeyValuePair.Create(pair.Key, selector(pair.Value, pair.Key))));

    public LazyCollection Map(Func<object?, object?> selector) => Map((value, _) => selector(value));

    public LazyCollection MapWithKeys<T>(Func<object?, IEnumerable<KeyValuePair<string, T>>> selector) =>
        MapWithKeys((row, _) => selector(row));

    public LazyCollection MapWithKeys<T>(Func<object?, string, IEnumerable<KeyValuePair<string, T>>> selector) =>
        new(() => this.SelectMany(row => selector(row.Value, row.Key),
            (_, entry) => KeyValuePair.Create<string, object?>(entry.Key, entry.Value)));

    public LazyCollection FlatMap(Func<object?, object?> selector) => Map(selector).Collapse();

    public LazyCollection FlatMap(Func<object?, string, object?> selector) => Map(selector).Collapse();

    public LazyCollection Filter(Func<object?, string, bool> predicate) =>
        new(() => this.Where(pair => predicate(Arr.Copy(pair.Value), pair.Key)));

    public LazyCollection Filter(Func<object?, bool> predicate) => Filter((value, _) => predicate(value));

    public LazyCollection Filter() => Filter(Arr.Truthy);

    public LazyCollection Reject(Func<object?, string, bool> predicate) => Filter((value, key) => !predicate(value, key));

    public LazyCollection Reject(Func<object?, bool> predicate) => Reject((value, _) => predicate(value));

    public LazyCollection Reject() => Reject(Arr.Truthy);

    public LazyCollection Unique(string? path = null, bool strict = false) => Unique(Collection.FieldSelector(path), strict);

    public LazyCollection Unique(Func<object?, string, object?> selector, bool strict = false) =>
        new(() => Collection.SelectOccurrences(this, selector, strict, duplicates: false));

    public LazyCollection Unique(Func<object?, object?> selector, bool strict = false) =>
        Unique((value, _) => selector(value), strict);

    public LazyCollection Take(int count) => new(() => count < 0
        ? Enumerable.TakeLast(this, (int)Math.Min(-(long)count, int.MaxValue))
        : Enumerable.Take(this, count));

    public LazyCollection Skip(int count) => new(() => count < 0
        ? Enumerable.SkipWhile(this, _ => true)
        : Enumerable.Skip(this, count));

    public LazyCollection SkipWhile(Func<object?, string, bool> predicate) =>
        new(() => Enumerable.SkipWhile(this, pair => predicate(pair.Value, pair.Key)));

    public LazyCollection TakeWhile(Func<object?, string, bool> predicate) =>
        new(() => Enumerable.TakeWhile(this, pair => predicate(pair.Value, pair.Key)));

    public LazyCollection SkipUntil(Func<object?, string, bool> predicate) =>
        SkipWhile((value, key) => !predicate(value, key));

    public LazyCollection TakeUntil(Func<object?, string, bool> predicate) =>
        TakeWhile((value, key) => !predicate(value, key));

    public LazyCollection SkipWhile(Func<object?, bool> predicate) => SkipWhile((value, _) => predicate(value));
    public LazyCollection TakeWhile(Func<object?, bool> predicate) => TakeWhile((value, _) => predicate(value));
    public LazyCollection SkipUntil(Func<object?, bool> predicate) => SkipUntil((value, _) => predicate(value));
    public LazyCollection TakeUntil(Func<object?, bool> predicate) => TakeUntil((value, _) => predicate(value));

    public LazyCollection SkipWhileValue(object? value) => SkipWhile(item => Arr.ValuesEqual(item, value, strict: true));
    public LazyCollection TakeWhileValue(object? value) => TakeWhile(item => Arr.ValuesEqual(item, value, strict: true));
    public LazyCollection SkipUntilValue(object? value) => SkipUntil(item => Arr.ValuesEqual(item, value, strict: true));
    public LazyCollection TakeUntilValue(object? value) => TakeUntil(item => Arr.ValuesEqual(item, value, strict: true));

    public LazyCollection Slice(int offset, int? length = null)
    {
        if (offset < 0 || length < 0) return new(() => Collect().Slice(offset, length));
        var remaining = Skip(offset);
        return length.HasValue ? remaining.Take(length.Value) : remaining;
    }

    public LazyCollection TapEach(Action<object?, string> callback) => new(() => this.Select(pair =>
    {
        callback(Arr.Copy(pair.Value), pair.Key);
        return pair;
    }));

    public LazyCollection TapEach(Action<object?> callback) => TapEach((value, _) => callback(value));

    public LazyCollection Throttle(double seconds, TimeProvider? timeProvider = null, Action<TimeSpan>? sleep = null) =>
        Throttle(TimeSpan.FromSeconds(seconds), timeProvider, sleep);

    public LazyCollection Throttle(TimeSpan interval, TimeProvider? timeProvider = null, Action<TimeSpan>? sleep = null)
    {
        var clock = timeProvider ?? TimeProvider.System;
        sleep ??= Thread.Sleep;
        return new LazyCollection(Enumerate);

        IEnumerable<KeyValuePair<string, object?>> Enumerate()
        {
            foreach (var pair in this)
            {
                var started = clock.GetUtcNow();
                yield return pair;
                var elapsed = clock.GetUtcNow() - started;
                if (elapsed < interval) sleep(interval - elapsed);
            }
        }
    }

    public LazyCollection WithHeartbeat(TimeSpan interval, Action callback, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(callback);
        var seconds = interval.Ticks / TimeSpan.TicksPerSecond;
        var clock = timeProvider ?? TimeProvider.System;
        return new LazyCollection(Enumerate);

        IEnumerable<KeyValuePair<string, object?>> Enumerate()
        {
            var last = clock.GetUtcNow().ToUnixTimeSeconds();
            foreach (var pair in this)
            {
                var now = clock.GetUtcNow().ToUnixTimeSeconds();
                if (now - last >= seconds)
                {
                    callback();
                    last = now;
                }
                yield return pair;
            }
        }
    }

    public LazyCollection WithHeartbeat(int seconds, Action callback, TimeProvider? timeProvider = null) =>
        WithHeartbeat(TimeSpan.FromSeconds(seconds), callback, timeProvider);

    public LazyCollection TakeUntilTimeout(DateTimeOffset deadline, Action<object?, string?>? onTimeout = null,
        TimeProvider? timeProvider = null)
    {
        var clock = timeProvider ?? TimeProvider.System;
        var deadlineSeconds = deadline.ToUnixTimeSeconds();
        return new LazyCollection(Enumerate);

        IEnumerable<KeyValuePair<string, object?>> Enumerate()
        {
            if (clock.GetUtcNow().ToUnixTimeSeconds() >= deadlineSeconds)
            {
                onTimeout?.Invoke(null, null);
                yield break;
            }
            foreach (var pair in this)
            {
                yield return pair;
                if (clock.GetUtcNow().ToUnixTimeSeconds() < deadlineSeconds) continue;
                onTimeout?.Invoke(pair.Value, pair.Key);
                yield break;
            }
        }
    }

    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
    {
        foreach (var (key, value) in entries()) yield return KeyValuePair.Create(key, Arr.Copy(value));
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
