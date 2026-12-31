using System.Collections;
using System.Text.Json;

namespace LaravelDotnet.Support;

public delegate void CollectionAccumulator<T>(ref T result, object? value, string key);

public partial class Collection : IReadOnlyCollection<KeyValuePair<string, object?>>, IArrayable, IJsonSerializable, IJsonable
{
    private Dictionary<string, object?> items;
    private long? removedNumericFloor;
    private bool hasRemovedEntries;

    internal Dictionary<string, object?> Items => items;

    public Collection(object? items = null)
    {
        this.items = items switch
        {
            Collection rows => rows.All(),
            LazyCollection lazy => lazy.All(),
            IArrayable arrayable => Arr.Wrap(arrayable.ToArrayValue()),
            IEnumerable sequence when items is not string => Arr.CopyMap(Arr.IterableEntries(sequence)),
            IJsonable jsonable => Arr.Wrap(JsonData.Decode(jsonable.ToJson())),
            IJsonSerializable serializable => Arr.Wrap(serializable.JsonSerialize()),
            null or string or decimal => Arr.Wrap(items),
            _ when items.GetType().IsPrimitive || items.GetType().IsEnum => Arr.Wrap(items),
            _ => new Fluent(items).ToDictionary()
        };
    }

    public static Collection Make(object? items = null) => new(items);

    public static Collection Wrap(object? value) => Wrap(value, entries => new Collection(entries));

    public static TCollection Wrap<TCollection>(object? value, Func<Dictionary<string, object?>, TCollection> factory)
        where TCollection : Collection =>
        factory(value is Collection rows ? rows.All() : Arr.Wrap(value));

    public static object? Unwrap(object? value) => value is Collection rows ? rows.All() : value;

    public Collection Collect() => new(items);

    public LazyCollection Lazy() => LazyCollection.Make(this);

    public Dictionary<string, object?> ToDictionary() =>
        items.ToDictionary(pair => pair.Key, pair => pair.Value is IArrayable item ? item.ToArrayValue() : Arr.Copy(pair.Value),
            StringComparer.Ordinal);

    object IArrayable.ToArrayValue() => ToDictionary();

    public virtual object? JsonSerialize() => All();

    public string ToJson(JsonSerializerOptions? options = null) => Fluent.SerializeValue(JsonSerialize(), options);

    public string ToPrettyJson(JsonSerializerOptions? options = null) => ToJson(Fluent.PrettyOptions(options));

    public override string ToString() => ToJson();

    public static Collection Range(int from, int to, int step = 1)
    {
        var distance = (long)to - from;
        var stride = Math.Abs((long)step);
        if (step == 0 || (distance > 0 && step < 0) || (distance != 0 && stride > Math.Abs(distance)))
            throw new ArgumentOutOfRangeException(nameof(step));
        var count = checked((int)(Math.Abs(distance) / stride + 1));
        var increment = distance < 0 ? -stride : stride;
        return new Collection(Enumerable.Range(0, count).Select(index => (int)(from + index * increment)));
    }

    public static Collection Times(int count, Func<int, object?>? callback = null)
    {
        if (count < 1) return new Collection();
        var numbers = Enumerable.Range(1, count);
        return callback is null ? new Collection(numbers) : new Collection(numbers.Select(callback));
    }
    public int Count => items.Count;
    public bool IsEmpty => Count == 0;
    public bool IsNotEmpty => Count != 0;

    public object Sum(string? path = null) => Sum(FieldSelector(path));

    public object? Min(string? path = null) => Extremum(this, FieldSelector(path), maximum: false);

    public object? Max(string? path = null) => Extremum(this, FieldSelector(path), maximum: true);

    public object? Median(string? path = null)
    {
        var rows = path is null ? this : Pluck(path);
        var sorted = rows.items.Values.Where(value => value is not null)
            .Order(Comparer<object?>.Create(Arr.CompareValues)).ToArray();
        if (sorted.Length == 0) return null;
        var middle = sorted.Length / 2;
        if (sorted.Length % 2 == 1) return Arr.Copy(sorted[middle]);
        return new Collection(new[] { sorted[middle - 1], sorted[middle] }).Average();
    }

    public object?[]? Mode(string? path = null)
    {
        var rows = path is null ? this : Pluck(path);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var fractions = new Dictionary<string, object>(StringComparer.Ordinal);
        var highest = 0;
        foreach (var value in rows.items.Values)
        {
            if (value is null) continue;
            string key;
            if (value is float or double or decimal)
            {
                key = PhpNumber.FloatText(Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture));
                fractions[key] = value;
            }
            else key = Arr.RowKey(value);
            var count = counts[key] = counts.GetValueOrDefault(key) + 1;
            highest = Math.Max(highest, count);
        }
        if (highest == 0) return null;
        return counts.Where(pair => pair.Value == highest)
            .Select(pair => Arr.TryNumericKey(pair.Key, out var number) ? number : fractions.GetValueOrDefault(pair.Key, pair.Key))
            .ToArray();
    }

    public object? Min(Func<object?, object?> selector) => Extremum(this, (value, _) => selector(value), maximum: false);

    public object? Max(Func<object?, object?> selector) => Extremum(this, (value, _) => selector(value), maximum: true);

    internal static object? Extremum(IEnumerable<KeyValuePair<string, object?>> entries,
        Func<object?, string, object?> selector, bool maximum)
    {
        object? result = null;
        foreach (var (key, item) in entries)
        {
            if (maximum && item is null) continue;
            var value = selector(item, key);
            if (value is null) continue;
            var order = Arr.CompareValues(value, result);
            if (result is null || (maximum ? order > 0 : order < 0)) result = value;
        }
        return result;
    }

    public object Sum(Func<object?, object?> selector) => Sum((value, _) => selector(value));

    public object Sum(Func<object?, string, object?> selector) => NumericAggregate(this, selector, average: false)!;

    public object? Average(string? path = null) => NumericAggregate(this, FieldSelector(path), average: true);

    public object? Average(Func<object?, object?> selector) => NumericAggregate(this, (value, _) => selector(value), average: true);

    internal static object? NumericAggregate(IEnumerable<KeyValuePair<string, object?>> entries,
        Func<object?, string, object?> selector, bool average)
    {
        long whole = 0;
        double? floating = null;
        long count = 0;
        foreach (var (key, value) in entries)
        {
            if (selector(value, key) is not { } resolved) continue;
            count++;
            var number = PhpNumber.ArithmeticValue(resolved);
            if (number is long integer && floating is null)
            {
                var total = (decimal)whole + integer;
                if (total is >= long.MinValue and <= long.MaxValue)
                {
                    whole = (long)total;
                    continue;
                }
            }
            floating = (floating ?? whole) + Convert.ToDouble(number, System.Globalization.CultureInfo.InvariantCulture);
        }
        if (!average) return floating is { } sum ? (object)sum : whole;
        if (count == 0) return null;
        if (floating is null && whole % count == 0) return whole / count;
        return (floating ?? whole) / count;
    }

    public Collection WhenEmpty(Func<Collection, Collection?> callback, Func<Collection, Collection?>? otherwise = null) =>
        (IsEmpty ? callback : otherwise)?.Invoke(this) ?? this;

    public Collection WhenNotEmpty(Func<Collection, Collection?> callback, Func<Collection, Collection?>? otherwise = null) =>
        (IsNotEmpty ? callback : otherwise)?.Invoke(this) ?? this;

    public Collection UnlessEmpty(Func<Collection, Collection?> callback, Func<Collection, Collection?>? otherwise = null) =>
        WhenNotEmpty(callback, otherwise);

    public Collection UnlessNotEmpty(Func<Collection, Collection?> callback, Func<Collection, Collection?>? otherwise = null) =>
        WhenEmpty(callback, otherwise);

    public Collection When(object? condition, Func<Collection, object?, Collection?> callback,
        Func<Collection, object?, Collection?>? otherwise = null) =>
        (Arr.Truthy(condition) ? callback : otherwise)?.Invoke(this, condition) ?? this;

    public Collection Unless(object? condition, Func<Collection, object?, Collection?> callback,
        Func<Collection, object?, Collection?>? otherwise = null) =>
        (Arr.Truthy(condition) ? otherwise : callback)?.Invoke(this, condition) ?? this;

    public Dictionary<string, object?> All() => Arr.CopyMap(items);

    public object? this[string? key]
    {
        get => Get(key);
        set => Put(key, value);
    }

    public object? this[long index]
    {
        get => this[index.ToString(System.Globalization.CultureInfo.InvariantCulture)];
        set => this[index.ToString(System.Globalization.CultureInfo.InvariantCulture)] = value;
    }

    public bool OffsetExists(string? key) => items.TryGetValue(key ?? "", out var value) && value is not null;

    public bool OffsetExists(long index) => OffsetExists(index.ToString(System.Globalization.CultureInfo.InvariantCulture));

    public object? Get(string? key, object? fallback = null) =>
        items.TryGetValue(key ?? "", out var value) ? Arr.Copy(value) : fallback;

    public object? GetOrElse(string? key, Func<object?> fallback) =>
        items.TryGetValue(key ?? "", out var value) ? Arr.Copy(value) : fallback();

    public object? GetOrPut(string? key, object? value) => GetOrPutWith(key, () => value);

    public object? GetOrPutWith(string? key, Func<object?> factory)
    {
        if (items.TryGetValue(key ?? "", out var existing)) return Arr.Copy(existing);
        var value = factory();
        Put(key, value);
        return value;
    }

    public object? Pull(string path, object? fallback = null)
    {
        if (!items.TryGetValue(path, out var value)) return Arr.Pull(items, path, fallback);
        Forget(path);
        return value;
    }

    public Collection Put(string? key, object? value)
    {
        if (key is null) return Push([value]);
        if (!items.ContainsKey(key)) PrepareInsertion();
        items[key] = Arr.Copy(value);
        return this;
    }

    public Collection Push(params object?[]? values)
    {
        values ??= [null];
        if (values.Length == 0) return this;
        var highest = HighestNumericKey(items.Keys);
        if (removedNumericFloor is long floor && (highest is null || floor > highest)) highest = floor;
        var last = checked((highest ?? -1) + values.Length);
        var added = values.Select(Arr.Copy).ToArray();
        PrepareInsertion();
        for (var i = 0; i < added.Length; i++)
        {
            var key = (last - (added.Length - 1 - i)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            items.Add(key, added[i]);
        }
        return this;
    }

    private void PrepareInsertion()
    {
        if (!hasRemovedEntries) return;
        items = new Dictionary<string, object?>(items, StringComparer.Ordinal);
        hasRemovedEntries = false;
    }

    public object? Pop(int count = 1)
    {
        if (count < 1) return new Collection();
        var removed = items.TakeLast(Math.Min(count, Count)).Reverse().ToArray();
        var highest = HighestNumericKey(items.Keys);
        if (removedNumericFloor is long floor && (highest is null || floor > highest)) highest = floor;
        foreach (var pair in removed)
        {
            items.Remove(pair.Key);
            hasRemovedEntries = true;
            if (Arr.TryNumericKey(pair.Key, out var index) && index == highest && index != long.MinValue)
                removedNumericFloor = highest = index - 1;
        }
        return count == 1 ? removed.FirstOrDefault().Value : new Collection(removed.Select(pair => pair.Value));
    }

    public object? Shift(int count = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0) return new Collection();
        var removed = items.Take(count).Select(pair => pair.Value).ToArray();
        var nextIndex = 0;
        items = items.Skip(removed.Length).ToDictionary(
            pair => Arr.ReindexNumericKey(pair.Key, ref nextIndex), pair => pair.Value, StringComparer.Ordinal);
        removedNumericFloor = null;
        hasRemovedEntries = false;
        return count == 1 ? removed.FirstOrDefault() : new Collection(removed);
    }

    public Collection Forget(params string[] keys)
    {
        foreach (var key in keys)
        {
            if (!items.Remove(key)) continue;
            hasRemovedEntries = true;
            if (Arr.TryNumericKey(key, out var index) && (removedNumericFloor is null || index > removedNumericFloor))
                removedNumericFloor = index;
        }
        return this;
    }

    public Collection ForgetFrom(Collection keys) => Forget(keys.items.Values.Select(Arr.RowKey).ToArray());

    public object? Value(string path, object? fallback = null)
    {
        var segments = path.Split('.');
        foreach (var row in items.Values)
            if (Arr.HasRowPath(row, segments))
                return Arr.Copy(Arr.ReadRowPath(row, segments, 0, fallback));
        return fallback;
    }

    public bool Has(params string?[] keys) => keys.All(key => items.ContainsKey(key ?? ""));

    public bool HasAny(params string?[] keys) => keys.Any(key => items.ContainsKey(key ?? ""));

    public Collection Map(Func<object?, string, object?> transform) =>
        new(this.Select(pair => KeyValuePair.Create(pair.Key, transform(pair.Value, pair.Key))));

    public Collection Map(Func<object?, object?> transform) => Map((value, _) => transform(value));

    public Collection MapInto<T>() where T : class
    {
        var type = typeof(T);
        var acceptsKey = type.GetConstructors().Any(constructor => constructor.GetParameters().Length == 2);
        return Map((value, key) =>
        {
            if (acceptsKey)
            {
                try { return Activator.CreateInstance(type, value, key); }
                catch (MissingMethodException) { /* Try a value-only constructor for this entry. */ }
            }
            return Activator.CreateInstance(type, new object?[] { value });
        });
    }

    public Collection MapIntoEnum<T>() where T : struct, Enum =>
        Map(value => EnumValues<T>.Read(value) ?? throw new ArgumentException($"No {typeof(T).Name} member matches the collection value."));

    public Collection Transform(Func<object?, string, object?> transform)
    {
        items = Map(transform).items;
        removedNumericFloor = null;
        return this;
    }

    public Collection Transform(Func<object?, object?> transform) => Transform((value, _) => transform(value));

    public Collection FlatMap(Func<object?, string, object?> transform) => Map(transform).Collapse();

    public Collection FlatMap(Func<object?, object?> transform) => FlatMap((value, _) => transform(value));

    public Collection Filter(Func<object?, string, bool> predicate) =>
        new(this.Where(pair => predicate(pair.Value, pair.Key)));

    public Collection Filter(Func<object?, bool> predicate) => Filter((value, _) => predicate(value));

    public Collection Filter() => Filter(Arr.Truthy);

    public double? Percentage(Func<object?, bool> predicate, int precision = 2) =>
        Percentage((value, _) => predicate(value), precision);

    public double? Percentage(Func<object?, string, bool> predicate, int precision = 2)
    {
        if (IsEmpty) return null;
        var matches = this.Count(pair => predicate(pair.Value, pair.Key));
        var percentage = 100m * matches / Count;
        if (precision >= 0)
            return (double)Math.Round(percentage, Math.Min(precision, 28), MidpointRounding.AwayFromZero);
        if (precision < -2) return 0;
        var scale = precision == -1 ? 10m : 100m;
        return (double)(Math.Round(percentage / scale, MidpointRounding.AwayFromZero) * scale);
    }

    public Collection WhereIn(string? path, object? values, bool strict = false) =>
        Filter(MembershipPredicate(path, values, strict, include: true));

    public Collection WhereField(string? path) => WhereField(path, "=", true);

    public Collection WhereField(string? path, object? expected) => WhereField(path, "=", expected);

    public Collection WhereField(string? path, string comparison, object? expected) =>
        Filter(FieldPredicate(path, comparison, expected));

    internal static Func<object?, string, bool> FieldPredicate(string? path, string comparison, object? expected)
    {
        var select = FieldSelector(path);
        if (expected is Enum member) expected = EnumNames.BackingValue(member);
        return (row, key) =>
        {
            var value = select(row, key);
            return MatchesComparison(value is Enum field ? EnumNames.BackingValue(field) : value, comparison, expected);
        };
    }

    private static bool MatchesComparison(object? left, string comparison, object? right)
    {
        static bool IsObject(object? value) => value is not null and not string && !value.GetType().IsValueType && !Arr.Accessible(value);
        var leftObject = IsObject(left);
        var rightObject = IsObject(right);
        var strict = comparison is "===" or "!==";
        if (leftObject != rightObject)
        {
            if (!strict && leftObject && right is string && DataString.Read(left, strict: true) is { } leftText) left = leftText;
            else if (!strict && rightObject && left is string && DataString.Read(right, strict: true) is { } rightText) right = rightText;
            else return comparison is "!=" or "<>" or "!==";
        }
        return comparison switch
        {
            "<" => Arr.CompareValues(left, right) < 0,
            ">" => Arr.CompareValues(left, right) > 0,
            "<=" => Arr.CompareValues(left, right) <= 0,
            ">=" => Arr.CompareValues(left, right) >= 0,
            "<=>" => Arr.CompareValues(left, right) != 0,
            "===" => leftObject ? ReferenceEquals(left, right) : Arr.ValuesEqual(left, right, strict: true),
            "!==" => leftObject ? !ReferenceEquals(left, right) : !Arr.ValuesEqual(left, right, strict: true),
            "!=" or "<>" => !Arr.ValuesEqual(left, right, strict: false),
            _ => Arr.ValuesEqual(left, right, strict: false)
        };
    }

    public Collection WhereBetween(string? path, object? bounds) => Filter(RangePredicate(path, bounds, include: true));

    public Collection WhereNotBetween(string? path, object? bounds) => Filter(RangePredicate(path, bounds, include: false));

    internal static Func<object?, string, bool> RangePredicate(string? path, object? bounds, bool include)
    {
        var range = bounds as Collection ?? new Collection(bounds);
        var lower = range.IsEmpty ? false : range.First();
        var upper = range.IsEmpty ? false : range.Last();
        var select = FieldSelector(path);
        return (row, key) =>
        {
            var value = select(row, key);
            var inside = Arr.CompareValues(value, lower) >= 0 && Arr.CompareValues(value, upper) <= 0;
            return inside == include;
        };
    }

    public Collection WhereNotIn(string? path, object? values, bool strict = false) =>
        Filter(MembershipPredicate(path, values, strict, include: false));

    internal static Func<object?, string, bool> MembershipPredicate(string? path, object? values, bool strict, bool include)
    {
        var candidates = new Collection(values).items.Values;
        var select = FieldSelector(path);
        return (row, key) =>
        {
            var selected = select(row, key);
            return candidates.Any(candidate => Arr.ValuesEqual(selected, candidate, strict)) == include;
        };
    }

    public Collection WhereNull(string? path = null)
    {
        var select = FieldSelector(path);
        return Filter((row, key) => select(row, key) is null);
    }

    public Collection WhereNotNull(string? path = null)
    {
        var select = FieldSelector(path);
        return Filter((row, key) => select(row, key) is not null);
    }

    public Collection Reject(Func<object?, string, bool> predicate) => Filter((value, key) => !predicate(value, key));

    public Collection Reject(Func<object?, bool> predicate) => Filter(value => !predicate(value));

    public Collection RejectValue(object? expected) => Filter(value => !Arr.ValuesEqual(value, expected, strict: false));

    public Collection Reject() => Reject(Arr.Truthy);

    public (Collection Matching, Collection Remaining) Partition(Func<object?, string, bool> predicate)
    {
        var matching = new Collection();
        var remaining = new Collection();
        foreach (var (key, value) in items)
        {
            var target = predicate(Arr.Copy(value), key) ? matching : remaining;
            target.items.Add(key, Arr.Copy(value));
        }
        return (matching, remaining);
    }

    public (Collection Matching, Collection Remaining) Partition(Func<object?, bool> predicate) =>
        Partition((value, _) => predicate(value));

    public (Collection Matching, Collection Remaining) Partition(string path)
    {
        var segments = path.Split('.');
        return Partition(row => Arr.Truthy(Arr.ReadRowPath(row, segments, 0)));
    }

    public (Collection Matching, Collection Remaining) Partition(string path, object? expected) =>
        Partition(path, "=", expected);

    public (Collection Matching, Collection Remaining) Partition(string path, string comparison, object? expected) =>
        Partition(FieldPredicate(path, comparison, expected));

    public Collection Values() => new(items.Values);

    public Collection Keys() => new(items.Keys);

    public Collection WhereInstanceOf<T>() => WhereInstanceOf(typeof(T));

    public Collection WhereInstanceOf(params Type[] types) =>
        Filter(value => types.Any(type => type.IsInstanceOfType(value)));

    public Collection Ensure<T>() => Ensure(typeof(T));

    public Collection Ensure(params Type[] types)
    {
        foreach (var (key, value) in items)
        {
            if (types.Any(type => type.IsInstanceOfType(value))) continue;
            var expected = string.Join(", ", types.Select(type => type.Name));
            throw new InvalidOperationException($"Collection expected [{expected}] but found {value?.GetType().Name ?? "null"} at key '{key}'.");
        }
        return this;
    }

    public bool Every(Func<object?, string, bool> predicate) => Arr.Every(this, predicate);

    public bool Every(Func<object?, bool> predicate) => Every((value, _) => predicate(value));

    public bool Every(string path)
    {
        var select = FieldSelector(path);
        return Every((row, key) => Arr.Truthy(select(row, key)));
    }

    public bool Every(string path, object? expected) => Every(path, "=", expected);

    public bool Every(string path, string comparison, object? expected) => Every(FieldPredicate(path, comparison, expected));

    public bool Contains(object? value, bool strict = false) => Search(value, strict) is not null;

    public bool DoesntContain(object? value, bool strict = false) => !Contains(value, strict);

    public bool ContainsField(string path, object? expected, bool strict = false) =>
        ContainsWhere(path, strict ? "===" : "=", expected);

    public bool ContainsWhere(string path, string comparison, object? expected) =>
        ContainsBy(FieldPredicate(path, comparison, expected));

    public bool ContainsBy(Func<object?, string, bool> predicate) => SearchBy(predicate) is not null;

    public object? Before(object? expected, bool strict = false) =>
        BeforeBy(value => Arr.ValuesEqual(value, expected, strict));

    public object? After(object? expected, bool strict = false) =>
        AfterBy(value => Arr.ValuesEqual(value, expected, strict));

    public object? BeforeBy(Func<object?, bool> predicate) => BeforeBy((value, _) => predicate(value));

    public object? BeforeBy(Func<object?, string, bool> predicate) => FindPrevious(this, predicate);

    internal static object? FindPrevious(IEnumerable<KeyValuePair<string, object?>> source, Func<object?, string, bool> predicate)
    {
        object? previous = null;
        foreach (var (key, value) in source)
        {
            if (predicate(value, key)) return previous;
            previous = value;
        }
        return null;
    }

    public object? AfterBy(Func<object?, bool> predicate) => AfterBy((value, _) => predicate(value));

    public object? AfterBy(Func<object?, string, bool> predicate) => FindNext(this, predicate);

    internal static object? FindNext(IEnumerable<KeyValuePair<string, object?>> source, Func<object?, string, bool> predicate)
    {
        using var entries = source.GetEnumerator();
        while (entries.MoveNext())
        {
            var (key, value) = entries.Current;
            if (predicate(value, key)) return entries.MoveNext() ? entries.Current.Value : null;
        }
        return null;
    }

    public string? Search(object? expected, bool strict = false) =>
        SearchBy((value, _) => Arr.ValuesEqual(value, expected, strict));

    public string? SearchBy(Func<object?, bool> predicate) => SearchBy((value, _) => predicate(value));

    public string? SearchBy(Func<object?, string, bool> predicate)
    {
        foreach (var (key, value) in this)
            if (predicate(value, key)) return key;
        return null;
    }

    public object? Sole(Func<object?, string, bool>? predicate = null) => Arr.Sole(this, predicate);

    public bool HasSole() => Count == 1;

    public bool HasMany() => Count > 1;

    public bool HasSole(Func<object?, string, bool> predicate) => this.Count(pair => predicate(pair.Value, pair.Key)) == 1;

    public bool HasMany(Func<object?, string, bool> predicate) => this.Count(pair => predicate(pair.Value, pair.Key)) > 1;

    public bool HasSole(Func<object?, bool> predicate) => HasSole((value, _) => predicate(value));

    public bool HasMany(Func<object?, bool> predicate) => HasMany((value, _) => predicate(value));

    public bool HasSole(string path, object? expected) => HasSole(path, "=", expected);

    public bool HasMany(string path, object? expected) => HasMany(path, "=", expected);

    public bool HasSole(string path, string comparison, object? expected) => HasSole(FieldPredicate(path, comparison, expected));

    public bool HasMany(string path, string comparison, object? expected) => HasMany(FieldPredicate(path, comparison, expected));

    public object? Sole(Func<object?, bool> predicate) => Sole((value, _) => predicate(value));

    public object? Sole(string path, object? expected)
    {
        var select = FieldSelector(path);
        return Sole((value, key) => Arr.ValuesEqual(select(value, key), expected, strict: false));
    }

    public Collection Unique(string? path = null, bool strict = false) =>
        Unique(FieldSelector(path), strict);

    public Collection Unique(Func<object?, string, object?> selector, bool strict = false) =>
        SelectOccurrences(selector, strict, duplicates: false);

    public Collection Duplicates(string? path = null, bool strict = false) =>
        Duplicates(FieldSelector(path), strict);

    public Collection Duplicates(Func<object?, string, object?> selector, bool strict = false) =>
        SelectOccurrences(selector, strict, duplicates: true);

    public static Func<object?, string, object?> FieldSelector(string? path)
    {
        if (path is null) return (value, _) => value;
        var segments = path.Split('.');
        return (value, _) => Arr.ReadRowPath(value, segments, 0);
    }

    private Collection SelectOccurrences(Func<object?, string, object?> selector, bool strict, bool duplicates)
        => new(SelectOccurrences(this, selector, strict, duplicates));

    internal static IEnumerable<KeyValuePair<string, object?>> SelectOccurrences(
        IEnumerable<KeyValuePair<string, object?>> source, Func<object?, string, object?> selector, bool strict, bool duplicates)
    {
        var seen = new List<object?>();
        foreach (var (key, value) in source)
        {
            var selected = selector(Arr.Copy(value), key);
            var repeated = seen.Any(previous => previous is Collection a && selected is Collection b
                ? strict ? ReferenceEquals(a, b) : Arr.ValuesEqual(a.items, b.items, false)
                : Arr.ValuesEqual(previous, selected, strict));
            if (!repeated) seen.Add(selected);
            if (repeated == duplicates) yield return KeyValuePair.Create(key, duplicates ? selected : value);
        }
    }

    public Collection Zip(IEnumerable other, params List<IEnumerable> additional)
    {
        var columns = additional.Prepend(other).Select(source => Arr.IterableEntries(source).Select(pair => pair.Value).ToArray())
            .Prepend(items.Values.ToArray()).ToArray();
        var length = columns.Max(column => column.Length);
        return new Collection(Enumerable.Range(0, length).Select(index =>
            new Collection(columns.Select(column => index < column.Length ? column[index] : null))));
    }

    public Collection CrossJoin(params List<IEnumerable> dimensions) =>
        new(Arr.CrossJoin(dimensions.Prepend(items)));

    public Collection Dot(int depth = int.MaxValue) => new(Arr.Dot(items, depth: depth));

    public Collection Undot() => new(Arr.Undot(items));

    public string Join(string separator, string finalSeparator = "") =>
        Arr.Join(items.Values.Select(Str.StringValue), separator, finalSeparator);

    public string Implode(string path, string separator = "") => Pluck(path).Join(separator);

    public string Implode(Func<object?, object?> selector, string separator = "") =>
        string.Join(separator, this.Select(pair => Str.StringValue(selector(pair.Value))));

    public TResult Pipe<TResult>(Func<Collection, TResult> callback) => callback(this);

    public TResult PipeInto<TResult>() where TResult : class =>
        (TResult)Activator.CreateInstance(typeof(TResult), this)!;

    public object? PipeThrough(params Func<object?, object?>[] stages)
    {
        object? result = this;
        foreach (var stage in stages) result = stage(result);
        return result;
    }

    public Collection Each(Func<object?, string, bool> callback)
    {
        foreach (var (key, value) in this)
            if (!callback(value, key)) break;
        return this;
    }

    public Collection Each(Action<object?, string> callback) =>
        Each((value, key) => { callback(value, key); return true; });

    public Collection Tap(Action<Collection> callback)
    {
        callback(this);
        return this;
    }

    public Collection MapSpread<T>(Func<IReadOnlyList<object?>, T> selector) =>
        new(Arr.MapSpread(items, selector));

    public Collection EachSpread(Func<IReadOnlyList<object?>, bool> callback) =>
        Each((value, key) => callback(Arr.SpreadArguments(value, key)));

    public Collection EachSpread(Action<IReadOnlyList<object?>> callback) =>
        EachSpread(args => { callback(args); return true; });

    public Collection Flatten(int depth = int.MaxValue) => new(Arr.Flatten(items, depth));

    public Collection Collapse() => new(Arr.Collapse(items));

    public Collection CollapseWithKeys() => new(Arr.Collapse(items, preserveKeys: true));

    public Collection Multiply(int multiplier)
    {
        if (multiplier <= 0 || IsEmpty) return new Collection();
        return new Collection(Enumerable.Repeat(items.Values, multiplier).SelectMany(values => values));
    }

    public Collection Prepend(object? value)
    {
        items = Arr.Prepend(items, value);
        removedNumericFloor = null;
        return this;
    }

    public Collection Prepend(object? value, string? key)
    {
        items = Arr.Prepend(items, value, key);
        removedNumericFloor = null;
        return this;
    }

    public Collection Unshift(params object?[] values)
    {
        items = new Collection(values).Merge(this).items;
        removedNumericFloor = null;
        return this;
    }

    public Collection Pad(int size, object? value)
    {
        var length = Math.Abs(size);
        if (length <= Count) return new Collection(items);
        var padding = new Collection(Enumerable.Repeat(value, length - Count));
        return size < 0 ? padding.Merge(this) : Merge(padding);
    }

    public Collection Merge(object? source) =>
        new(Arr.Collapse(new[] { this, source as Collection ?? new Collection(source) }));

    public Collection MergeRecursive(object? source)
    {
        var result = Merge(null);
        MergeEntries(result.items, source as Collection ?? new Collection(source));
        return result;
    }

    private static Collection MergeOperand(object? value) =>
        value is null ? new Collection(new object?[] { null }) : new Collection(value);

    private static void MergeEntries(Dictionary<string, object?> target, IEnumerable<KeyValuePair<string, object?>> source)
    {
        var highest = HighestNumericKey(target.Keys);
        foreach (var (key, value) in source)
        {
            if (Arr.TryNumericKey(key, out _))
            {
                highest = checked((highest ?? -1) + 1);
                target.Add(highest.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), Arr.Copy(value));
            }
            else if (target.TryGetValue(key, out var existing))
            {
                var nested = MergeOperand(existing).items;
                MergeEntries(nested, MergeOperand(value));
                target[key] = Arr.IsList(nested) ? nested.Values.ToArray() : nested;
            }
            else target.Add(key, Arr.Copy(value));
        }
    }

    public Collection Replace(object? source)
    {
        var result = new Collection(items);
        foreach (var (key, value) in source as Collection ?? new Collection(source)) result.items[key] = value;
        return result;
    }

    public Collection Union(object? source)
    {
        var result = new Collection(items);
        foreach (var (key, value) in source as Collection ?? new Collection(source)) result.items.TryAdd(key, value);
        return result;
    }

    public Collection ReplaceRecursive(object? source)
    {
        var result = new Collection(items);
        var replacements = source as Collection ?? new Collection(source);
        ReplaceEntries(result.items, replacements);
        return result;
    }

    private static void ReplaceEntries(Dictionary<string, object?> target, IEnumerable<KeyValuePair<string, object?>> replacements)
    {
        foreach (var (key, value) in replacements)
        {
            if (!target.TryGetValue(key, out var current) || !Arr.Accessible(current) || !Arr.Accessible(value))
            {
                target[key] = Arr.Copy(value);
                continue;
            }
            var nested = current as Dictionary<string, object?> ?? Arr.CopyMap(Arr.Entries(current!));
            ReplaceEntries(nested, Arr.Entries(value!));
            target[key] = current is IList && Arr.IsList(nested) ? nested.Values.ToArray() : nested;
        }
    }

    public Collection IntersectByKeys(object? source)
    {
        var other = source as Collection ?? new Collection(source);
        return Filter((_, key) => other.items.ContainsKey(key));
    }

    public Collection Intersect(object? source) => FilterSetValues(source, include: true);

    public Collection Diff(object? source) => FilterSetValues(source, include: false);

    public Collection IntersectAssoc(object? source) => FilterPairs(source, null, include: true);

    public Collection DiffAssoc(object? source) => FilterPairs(source, null, include: false);

    public Collection IntersectAssocUsing(object? source, Comparison<string> compareKeys) =>
        FilterPairs(source, compareKeys, include: true);

    public Collection DiffAssocUsing(object? source, Comparison<string> compareKeys) =>
        FilterPairs(source, compareKeys, include: false);

    private Collection FilterPairs(object? source, Comparison<string>? compareKeys, bool include)
    {
        var other = (source as Collection ?? new Collection(source)).items;
        static bool SameValue(object? left, object? right) =>
            DataString.Read(left, strict: false) == DataString.Read(right, strict: false);
        if (compareKeys is null)
            return Filter((value, key) => (other.TryGetValue(key, out var candidate) && SameValue(value, candidate)) == include);
        return Filter((value, key) => other.Any(pair => compareKeys(key, pair.Key) == 0 && SameValue(value, pair.Value)) == include);
    }

    private Collection FilterSetValues(object? source, bool include)
    {
        var other = source as Collection ?? new Collection(source);
        var values = other.items.Values.Select(value => DataString.Read(value, strict: false)).ToHashSet(StringComparer.Ordinal);
        return Filter(value => values.Contains(DataString.Read(value, strict: false)) == include);
    }

    public Collection IntersectUsing(object? source, Comparison<object?> compare) => FilterSetValues(source, compare, include: true);

    public Collection DiffUsing(object? source, Comparison<object?> compare) => FilterSetValues(source, compare, include: false);

    private Collection FilterSetValues(object? source, Comparison<object?> compare, bool include)
    {
        var other = source as Collection ?? new Collection(source);
        var values = new SortedSet<object?>(other.items.Values, Comparer<object?>.Create(compare));
        return Filter(value => values.Contains(value) == include);
    }

    public Collection DiffKeys(object? source)
    {
        var other = source as Collection ?? new Collection(source);
        return Filter((_, key) => !other.items.ContainsKey(key));
    }

    public Collection DiffKeysUsing(object? source, Comparison<string> compare)
    {
        var other = source as Collection ?? new Collection(source);
        var keys = new SortedSet<string>(other.items.Keys, Comparer<string>.Create(compare));
        return Filter((_, key) => !keys.Contains(key));
    }

    public Collection Concat(IEnumerable source)
    {
        var result = new Collection(items);
        var highest = HighestNumericKey(items.Keys);

        foreach (var (_, value) in Arr.IterableEntries(source))
        {
            highest = checked((highest ?? -1) + 1);
            result.items.Add(highest.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), Arr.Copy(value));
        }
        return result;
    }

    private static long? HighestNumericKey(IEnumerable<string> keys)
    {
        long? highest = null;
        foreach (var key in keys)
            if (Arr.TryNumericKey(key, out var index) && (highest is null || index > highest))
                highest = index;
        return highest;
    }

    public Collection Flip()
    {
        var flipped = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in items)
            if (value is string || Arr.Integral(value)) flipped[Arr.RowKey(value)] = key;
        return new Collection(flipped);
    }

    public Collection Combine(object values)
    {
        var source = values as Collection ?? new Collection(values);
        if (source.Count != Count)
            throw new ArgumentException("The collections must contain the same number of items.", nameof(values));
        var combined = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in items.Values.Zip(source.items.Values))
            combined[DataString.Read(key, strict: false) ?? ""] = value;
        return new Collection(combined);
    }

    public Collection Only(params string[]? keys) => keys is null ? new(items) : new(Arr.Only(items, keys));

    public Collection Except(params string[]? keys) => keys is null ? new(items) : new(Arr.Except(items, keys));

    public Collection OnlyFrom(Collection keys) => Only(keys.items.Values.Select(Arr.RowKey).ToArray());

    public Collection SelectFields(params string[]? fields) =>
        fields is null ? new Collection(items) : new Collection(Arr.Select(items, fields));

    public Collection SelectFieldsFrom(Collection fields) =>
        SelectFields(fields.items.Values.Select(Arr.RowKey).ToArray());

    public Collection ExceptFrom(Collection keys) => Except(keys.items.Values.Select(Arr.RowKey).ToArray());

    public Collection Reverse() => new(items.Reverse());

    public Collection Sort(CollectionSortMode mode = CollectionSortMode.Regular) =>
        new(items.OrderBy(pair => pair.Value, CollectionOrdering.ComparerFor(mode)));

    public Collection SortDesc(CollectionSortMode mode = CollectionSortMode.Regular) =>
        new(items.OrderByDescending(pair => pair.Value, CollectionOrdering.ComparerFor(mode)));

    public Collection Sort(Comparison<object?> comparison) =>
        new(items.OrderBy(pair => pair.Value, Comparer<object?>.Create(comparison)));

    public Collection SortBy(string path, CollectionSortMode mode = CollectionSortMode.Regular, bool descending = false) =>
        SortBy(FieldSelector(path), mode, descending);

    public Collection SortBy(Func<object?, object?> selector, CollectionSortMode mode = CollectionSortMode.Regular, bool descending = false) =>
        SortBy((value, _) => selector(value), mode, descending);

    public Collection SortBy(Func<object?, string, object?> selector, CollectionSortMode mode = CollectionSortMode.Regular, bool descending = false)
    {
        var comparer = CollectionOrdering.ComparerFor(mode);
        object? SelectKey(KeyValuePair<string, object?> pair) => selector(Arr.Copy(pair.Value), pair.Key);
        return new Collection(descending ? items.OrderByDescending(SelectKey, comparer) : items.OrderBy(SelectKey, comparer));
    }

    public Collection SortByDesc(string path, CollectionSortMode mode = CollectionSortMode.Regular) => SortBy(path, mode, descending: true);

    public Collection SortByDesc(Func<object?, object?> selector, CollectionSortMode mode = CollectionSortMode.Regular) =>
        SortBy(selector, mode, descending: true);

    public Collection SortByDesc(Func<object?, string, object?> selector, CollectionSortMode mode = CollectionSortMode.Regular) =>
        SortBy(selector, mode, descending: true);

    public Collection SortByMany(IEnumerable<(string Path, bool Descending)> fields, CollectionSortMode mode = CollectionSortMode.Regular)
    {
        var comparer = CollectionOrdering.ComparerFor(mode);
        IOrderedEnumerable<KeyValuePair<string, object?>>? ordered = null;
        foreach (var (path, descending) in fields)
        {
            var select = FieldSelector(path);
            object? SelectKey(KeyValuePair<string, object?> pair) => select(pair.Value, pair.Key);
            if (ordered is null)
                ordered = descending ? items.OrderByDescending(SelectKey, comparer) : items.OrderBy(SelectKey, comparer);
            else
                ordered = descending ? ordered.ThenByDescending(SelectKey, comparer) : ordered.ThenBy(SelectKey, comparer);
        }
        return ordered is null ? Collect() : new Collection(ordered);
    }

    public object? Random() => Arr.Random(items);

    public Collection Random(int count, bool preserveKeys = false) => new(Arr.Random(items, count, preserveKeys));

    public Collection Random(string count, bool preserveKeys = false) => new(Arr.Random(items, count, preserveKeys));

    public Collection Random(Func<Collection, int> count, bool preserveKeys = false) => Random(count(this), preserveKeys);

    public Collection Shuffle() => new(Arr.Shuffle(items));

    public Collection SortKeys() => SortKeysUsing(Arr.CompareKeys);

    public Collection SortKeysDesc() => SortKeysUsing((left, right) => Arr.CompareKeys(right, left));

    public Collection SortKeysUsing(Comparison<string> compare) =>
        new(items.OrderBy(pair => pair.Key, Comparer<string>.Create(compare)));

    public Collection Nth(int step, int offset = 0)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(step, 1);
        var start = offset < 0 ? Math.Max(Count + offset, 0) : offset;
        return new Collection(items.Values.Skip(start).Where((_, index) => index % step == 0));
    }

    public Collection CountBy() => CountBy((value, _) => value);

    public Collection CountBy(string path)
    {
        var segments = path.Split('.');
        return CountBy((row, _) => Arr.ReadRowPath(row, segments, 0));
    }

    public Collection CountBy(Func<object?, string, object?> selector) => CountGroups(this, selector);

    internal static Collection CountGroups(IEnumerable<KeyValuePair<string, object?>> entries, Func<object?, string, object?> selector)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (key, value) in entries)
        {
            var selected = selector(value, key);
            var group = selected is Enum member ? EnumNames.Key(member) : Arr.RowKey(selected);
            counts[group] = counts.GetValueOrDefault(group) + 1;
        }
        return new Collection(counts);
    }

    public T Reduce<T>(Func<T, object?, string, T> reducer, T initial)
    {
        var result = initial;
        foreach (var (key, value) in this) result = reducer(result, value, key);
        return result;
    }

    public object? Reduce(Func<object?, object?, string, object?> reducer) => Reduce(reducer, null);

    public T ReduceInto<T>(T initial, CollectionAccumulator<T> accumulator)
    {
        foreach (var (key, value) in this) accumulator(ref initial, value, key);
        return initial;
    }

    public object?[] ReduceSpread(Func<object?[], object?, string, object?[]> reducer, params object?[] initial) =>
        Reduce((carry, value, key) => reducer(carry, value, key) ??
            throw new InvalidOperationException("The reducer must return an array of accumulators."), initial);

    public Collection Slice(int offset, int? length = null)
    {
        var start = offset < 0 ? Math.Max(Count + offset, 0) : Math.Min(offset, Count);
        var count = length ?? (Count - start);
        if (count < 0) count = Math.Max(0, Count - start + count);
        return new Collection(items.Skip(start).Take(count));
    }

    public Collection Splice(int offset, int? length = null, object? replacement = null)
    {
        var start = offset < 0 ? Math.Max(Count + offset, 0) : Math.Min(offset, Count);
        var remaining = Count - start;
        var count = length is < 0 ? Math.Max(remaining + length.Value, 0) : Math.Min(length ?? remaining, remaining);
        var inserted = (replacement as Collection ?? new Collection(replacement)).Values();
        var removed = new Collection();
        var retained = new Dictionary<string, object?>(StringComparer.Ordinal);
        var nextIndex = 0;
        var removedIndex = 0;
        foreach (var (key, value) in items.Take(start))
            retained.Add(Arr.ReindexNumericKey(key, ref nextIndex), value);
        foreach (var (key, value) in inserted)
            retained.Add(Arr.ReindexNumericKey(key, ref nextIndex), value);
        foreach (var (key, value) in items.Skip(start).Take(count))
            removed.items.Add(Arr.ReindexNumericKey(key, ref removedIndex), value);
        foreach (var (key, value) in items.Skip(start + count))
            retained.Add(Arr.ReindexNumericKey(key, ref nextIndex), value);
        items = retained;
        removedNumericFloor = null;
        return removed;
    }

    public Collection Skip(int count) => Slice(count);

    public Collection SkipWhile(Func<object?, string, bool> predicate) =>
        new(Enumerable.SkipWhile(this, entry => predicate(entry.Value, entry.Key)));

    public Collection TakeWhile(Func<object?, string, bool> predicate) =>
        new(Enumerable.TakeWhile(this, entry => predicate(entry.Value, entry.Key)));

    public Collection SkipUntil(Func<object?, string, bool> predicate) => SkipWhile((value, key) => !predicate(value, key));

    public Collection TakeUntil(Func<object?, string, bool> predicate) => TakeWhile((value, key) => !predicate(value, key));

    public Collection SkipWhileValue(object? value) => SkipWhile((item, _) => Arr.ValuesEqual(item, value, strict: true));
    public Collection TakeWhileValue(object? value) => TakeWhile((item, _) => Arr.ValuesEqual(item, value, strict: true));
    public Collection SkipUntilValue(object? value) => SkipUntil((item, _) => Arr.ValuesEqual(item, value, strict: true));
    public Collection TakeUntilValue(object? value) => TakeUntil((item, _) => Arr.ValuesEqual(item, value, strict: true));

    public Collection Take(int count) => count < 0 ? Slice(count) : Slice(0, count);

    public Collection ForPage(int page, int perPage)
    {
        var offset = Math.Clamp(((long)page - 1) * perPage, 0, Count);
        return Slice((int)offset, perPage);
    }

    public Collection Sliding(int size = 2, int step = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(step, 1);
        if (Count < size) return new Collection();
        var entries = items.ToArray();
        var windows = 1 + (entries.Length - size) / step;
        return new Collection(Enumerable.Range(0, windows).Select(index =>
            new Collection(new ArraySegment<KeyValuePair<string, object?>>(entries, index * step, size))));
    }

    public Collection Split(int numberOfGroups)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(numberOfGroups, 1);
        var size = Math.DivRem(Count, numberOfGroups, out var remainder);
        var groups = new List<Collection>(Math.Min(Count, numberOfGroups));
        using var entries = items.GetEnumerator();
        for (var i = 0; i < Math.Min(Count, numberOfGroups); i++)
        {
            var group = new Collection();
            var nextIndex = 0;
            var length = size + (i < remainder ? 1 : 0);
            for (var j = 0; j < length; j++)
            {
                entries.MoveNext();
                var (key, value) = entries.Current;
                group.items.Add(Arr.ReindexNumericKey(key, ref nextIndex), Arr.Copy(value));
            }
            groups.Add(group);
        }
        return new Collection(groups);
    }

    public Collection SplitIn(int numberOfGroups)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(numberOfGroups, 1);
        return Chunk((int)Math.Ceiling((double)Count / numberOfGroups));
    }

    public Collection Chunk(int size, bool preserveKeys = true)
    {
        if (size <= 0) return new Collection();
        return new Collection(items.Chunk(size).Select(chunk => preserveKeys
            ? new Collection(chunk)
            : new Collection(chunk.Select(pair => pair.Value))));
    }

    public Collection ChunkWhile(Func<object?, string, Collection, bool> continues)
    {
        var chunks = new List<Collection>();
        var current = new Collection();
        foreach (var (key, value) in this)
        {
            if (current.IsNotEmpty && !continues(Arr.Copy(value), key, current)) current = new Collection();
            if (current.IsEmpty) chunks.Add(current);
            current.items.Add(key, value);
        }
        return new Collection(chunks);
    }

    public Collection MapToDictionary(Func<object?, string, (string Key, object? Value)> selector)
    {
        var groups = this.Select(pair => selector(pair.Value, pair.Key))
            .GroupBy(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        return new(groups.Select(group => KeyValuePair.Create(group.Key, (object?)group.ToArray())));
    }

    public Collection MapToGroups(Func<object?, string, (string Key, object? Value)> selector) =>
        MapToDictionary(selector).Map(values => new Collection(values));

    public Collection GroupBy(string path, bool preserveKeys = false) => GroupByValue(FieldSelector(path), preserveKeys);

    public Collection GroupByMany(IEnumerable<string> paths, bool preserveKeys = false) =>
        GroupByMany(paths.Select(FieldSelector), preserveKeys);

    public Collection GroupByMany(IEnumerable<Func<object?, string, object?>> selectors, bool preserveKeys = false)
    {
        var levels = selectors.ToArray();
        if (levels.Length == 0) return Collect();
        return GroupLevel(this, 0);

        Collection GroupLevel(Collection rows, int level)
        {
            var groups = rows.GroupByValue(levels[level], preserveKeys);
            if (level + 1 == levels.Length) return groups;
            return groups.Map(group => GroupLevel((Collection)group!, level + 1));
        }
    }

    public Collection GroupByValue(Func<object?, object?> selector, bool preserveKeys = false) =>
        GroupByValue((value, _) => selector(value), preserveKeys);

    public Collection GroupByValue(Func<object?, string, object?> selector, bool preserveKeys = false)
    {
        var groups = new Dictionary<string, Collection>(StringComparer.Ordinal);
        foreach (var (key, value) in items)
        {
            var selected = selector(Arr.Copy(value), key);
            IEnumerable<object?> memberships = Arr.Accessible(selected)
                ? Arr.Entries(selected!).Select(entry => entry.Value) : [selected];
            foreach (var membership in memberships)
            {
                var name = membership is Enum member ? EnumNames.Key(member) : Arr.RowKey(membership);
                if (!groups.TryGetValue(name, out var group)) groups[name] = group = new Collection();
                var entryKey = preserveKeys ? key : group.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                group.items[entryKey] = Arr.Copy(value);
            }
        }
        return new Collection(groups);
    }

    public Collection MapWithKeys<T>(Func<object?, IEnumerable<KeyValuePair<string, T>>> selector) =>
        new(Arr.MapWithKeys(items, selector));

    public Collection MapWithKeys<T>(Func<object?, string, IEnumerable<KeyValuePair<string, T>>> selector) =>
        new(Arr.MapWithKeys(items, selector));

    public Collection KeyBy(string path)
    {
        var segments = path.Split('.');
        return KeyBy((row, _) => Arr.ReadRowPath(row, segments, 0));
    }

    public Collection KeyBy(Func<object?, object?> selector) => KeyBy((row, _) => selector(row));

    public Collection KeyBy(Func<object?, string, object?> selector) =>
        new(Arr.KeyBy(items, (row, key) => SelectedKey(selector(Arr.Copy(row), key))));

    internal static string SelectedKey(object? value) => value switch
    {
        Enum member => EnumNames.Key(member),
        Collection collection => collection.ToJson(),
        LazyCollection lazy => lazy.Collect().ToJson(),
        _ => Arr.RowKey(value)
    };

    public Collection Pluck(string? valuePath, string? keyPath = null) =>
        keyPath is null ? new(Arr.Pluck(items, valuePath)) : new(Arr.Pluck(items, valuePath, keyPath));

    public Collection PluckBy(string? valuePath, Func<object?, object?> keySelector)
    {
        var segments = valuePath?.Split('.') ?? [];
        return PluckBy(row => Arr.ReadRowPath(row, segments, 0), keySelector);
    }

    public Collection PluckBy(Func<object?, object?> valueSelector, Func<object?, object?>? keySelector = null)
    {
        if (keySelector is null) return new(this.Select(pair => valueSelector(pair.Value)));
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (_, row) in this)
        {
            var value = valueSelector(row);
            result[Arr.RowKey(keySelector(row))] = value;
        }
        return new(result);
    }

    public object? First(Func<object?, string, bool>? predicate = null, object? fallback = null) =>
        Arr.First(this, predicate, fallback);

    public object? First(Func<object?, bool> predicate, object? fallback = null) =>
        First((value, _) => predicate(value), fallback);

    public object? FirstWhere(string? path) => FirstWhere(path, "=", true);

    public object? FirstWhere(string? path, object? expected) => FirstWhere(path, "=", expected);

    public object? FirstWhere(string? path, string comparison, object? expected) =>
        First(FieldPredicate(path, comparison, expected));

    public object? FirstWhere(Func<object?, bool> predicate) => First(predicate);

    public object? FirstWhere(Func<object?, string, bool> predicate) => First(predicate);

    public object? Last(Func<object?, string, bool>? predicate = null, object? fallback = null) =>
        Arr.Last(this, predicate, fallback);

    public object? Last(Func<object?, bool> predicate, object? fallback = null) =>
        Last((value, _) => predicate(value), fallback);

    public object? FirstOrElse(Func<object?> fallback, Func<object?, string, bool>? predicate = null) =>
        Arr.FirstOrElse(this, fallback, predicate);

    public object? LastOrElse(Func<object?> fallback, Func<object?, string, bool>? predicate = null) =>
        Arr.LastOrElse(this, fallback, predicate);

    public object? FirstOrFail(Func<object?, string, bool>? predicate = null) =>
        FirstOrElse(() => throw new KeyNotFoundException("No matching item was found."), predicate);

    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() =>
        items.Select(pair => KeyValuePair.Create(pair.Key, Arr.Copy(pair.Value))).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
