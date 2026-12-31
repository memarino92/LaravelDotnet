# Configuration and array helpers

## Collections

Lazy collections support key membership with `Has` and `HasAny`, and value membership with `Contains` and `DoesntContain`. Use `ContainsBy` for predicates or `ContainsWhere` for field comparisons. A positive membership check stops as soon as it has found the requested matches.

`Search(value)` returns the first matching entry’s key, or null on a miss. Use `strict: true` to distinguish types, or `SearchBy(predicate)` to test the value and optional key. Both stop at the first match.

`Only("first", "email")` streams the first entry for each requested key in source order and stops when all are found. `Except("email")` collects the source on enumeration and removes the specified keys. Use `OnlyFrom` or `ExceptFrom` when an eager collection contains the keys.

`SelectFields("first", "email")` streams a dictionary of selected fields per row under consecutive numeric keys. Missing fields are skipped. A null field list passes through the original rows and keys. Use `SelectFieldsFrom` to supply field names from a collection.

`Pad(size, value)` streams existing entries and appends the value until the collection reaches the requested size. A negative size pads the beginning after collecting the source. Padding never shortens the collection.

`Concat(source)` streams the values of both sequences under consecutive keys starting at zero. It opens the second sequence only after the first is exhausted.

`Reverse()` reads the full source on each enumeration and returns entries in reverse order with their original keys. When a source key repeats, its last value is retained.

`Sort()` and `SortDesc()` order lazy entries by value and preserve their keys. Use `CollectionSortMode.Natural` for values such as T2 and T10. `SortKeys()`, `SortKeysDesc()`, and `SortKeysUsing(comparison)` order entries by key. Sorting collects the source when the result is enumerated.

`SortBy(path)` and `SortByDesc(path)` order rows by field or callback. `SortByMany(new[] { ("team", false), ("rank", true) })` orders by team ascending and breaks ties by rank descending. Entries tied on all fields keep their original order.

`WhereIn(path, values)` and `WhereNotIn(path, values)` capture the candidate values when called and stream matching rows with their original keys. Pass `strict: true` to distinguish numeric strings from numbers, or a null path to compare the row itself.

`WhereBetween(path, bounds)` includes both endpoints. `WhereNotBetween(path, bounds)` returns entries outside that range. Both lazy filters use the first and last supplied bounds and preserve the keys of matching entries.

`WhereNull(path)` selects entries whose field is missing or null. `WhereNotNull(path)` keeps present values, including false and empty strings. Omit the path to check each lazy collection value directly.

`KeyBy(path)` streams whole rows under keys selected from a field. A callback may compute the key from the row and its original key. Repeated keys remain visible during iteration, and `All()` retains the last row for each key.

`CountBy()` counts occurrences of each value. Supply a field path or callback to choose the group. Each enumeration reads the full source, including entries with repeated source keys, and returns counts in the order the groups first appeared.

`Median()` and `Mode()` collect the source immediately and ignore nulls. Supply a field path to summarize values from rows. The median averages the middle pair for even counts. The mode returns every most-frequent value in first-seen order. Both return null when no non-null values remain.

`Sum()` and `Average()` aggregate lazy entries in one pass, including repeated source keys. Both accept a field path or selector. Null values are skipped. An empty sum is zero and an empty average is null.

`Min()` and `Max()` return the smallest and largest selected values in one pass. Supply a field path or callback to compare values from rows. Both return null when there are no non-null selected values.

`GroupBy(path)` collects the source on enumeration and returns an eager `Collection` for each group within the lazy result. Use `GroupByValue` for callback keys or `GroupByMany` for nested groups. Pass `preserveKeys: true` to retain source keys inside groups. An array-valued grouping field places a row in each listed group.

`MapToDictionary` and `MapToGroups` accept a callback returning a group key and a value for each row. Both collect the source on enumeration. `MapToDictionary` returns an array of values per group, while `MapToGroups` wraps each group in a lazy collection.

`Partition(predicate)` reads the lazy source once when called and returns a pair of lazy collections named `Matching` and `Remaining`. Both preserve source keys. You can also partition by a truthy field or a comparison such as `Partition("age", ">=", 18)`.

`Every(predicate)` checks entries in order and stops at the first failure. It returns true for an empty collection. Pass a field path to test truthiness, or use a comparison such as `Every("age", ">=", 18)`.

`Reduce(reducer, initial)` folds lazy entries in source order, passing the accumulator, value and key to the reducer. `ReduceInto` lets the callback update the accumulator by reference. `ReduceSpread` carries an array of results between entries. All three consume the source once and include repeated keys.

`Duplicates()` returns repeated values under their later source keys. Supply a path or callback to compare and return selected values, and `strict: true` to distinguish types. Enumeration first collects the source, so repeated source keys resolve to their last value before the comparison.

`MapWithKeys` takes a selector that returns zero or more key/value pairs per row and streams them in order. `FlatMap` takes a selector that returns groups of values and streams one level of their contents under consecutive numeric keys. Both selectors can also receive the original key.

`Pluck("profile.email")` streams field values with consecutive keys. Supply a second path to select the key from each row, or use `PluckBy` for callback selectors. Enumerating the result preserves duplicate selected keys, and materializing with `All()` keeps the last value for each key.

`Get(key, fallback)` stops at the first loosely matching key and returns its value, including null. `GetOrElse(key, factory)` computes a fallback only when the key is missing. A null key returns null immediately without opening the source.

`First()` and `Last()` return values and accept an optional predicate and fallback. `First` stops at the first match. `Last` tests entries in source order and retains the latest match. Use `FirstOrElse` or `LastOrElse` when the fallback should be computed only on a miss.

`WhereField("age", ">=", 18)` streams matching rows with their original keys. `FirstWhere("material", "paper")` stops at the first matching row and returns null on a miss. Both support dotted paths and the same comparisons as the eager collection. Passing only the path checks the field's truthiness.

`FirstOrFail` returns the first match or throws `KeyNotFoundException`. `Sole` collects up to two matches and requires exactly one resulting key. It throws `KeyNotFoundException` for no matches and `MultipleItemsFoundException` for two distinct keys. Both accept predicates or field comparisons such as `Sole("name", "foo")`.

`Chunk(size)` yields lazy collections containing up to `size` distinct keys. A repeated key updates its value within the current group. With `preserveKeys: false`, each group keeps every value and starts its keys at zero. Nonpositive sizes produce no groups.

`Sliding(size: 2, step: 1)` yields complete windows as lazy collections with the original keys. The default produces adjacent pairs. Smaller steps than the window size allow overlap, and larger steps leave gaps. Both arguments must be positive.

`Nth(step, offset)` selects the entry at the offset and every `step` entries thereafter, reindexing the result from zero. The offset defaults to zero. A negative offset counts back from the end and requires reading the full source. The step must be positive.

`ChunkWhile((value, key, group) => ...)` starts the first group with the first entry. The predicate decides whether each subsequent entry joins the current group or starts the next. For example, `ChunkWhile((value, _, group) => Equals(group.Last(), value))` groups adjacent equal values and preserves their keys.

`SkipWhile`, `SkipUntil`, `TakeWhile`, and `TakeUntil` accept predicates on the value and optional key. Each operates on the leading run and preserves source keys. For example, `SkipUntilValue(3)` includes the first integer 3, and `TakeUntilValue(3)` stops just before it. The value variants use strict equality.

`Skip(count)` skips leading entries. A negative count consumes the entire lazy source. `Slice(offset, length)` preserves keys and streams forward for nonnegative bounds. Omit the length to read the remainder. Negative offsets count from the end and negative lengths exclude trailing entries, so either requires collecting the source at enumeration time.

`Keys()` and `Values()` stream keys or values under consecutive numeric keys starting at zero. Collection keys are represented as strings. `Flip()` swaps keys with string or integer values and skips other values. Duplicate flipped keys remain visible during iteration.

`LazyCollection.Range(from, to, step)` streams integers toward the inclusive end using the magnitude of a nonzero step. `LazyCollection.Times(count, callback)` streams 1 through count and optionally transforms each requested number. Zero and negative counts give an empty sequence.

`Throttle(interval)` spaces out iteration using seconds or a `TimeSpan`. When the consumer resumes after a yield, enumeration waits for the remaining interval, accounting for time spent processing the value. A full traversal includes the wait after the last entry. Supply a `TimeProvider` and a sleep callback to test timing without real delays.

`Remember()` caches entries as readers request them. Each reader starts at the first entry and shares one traversal of the source. Repeated keys retain their positions. The cache grows with the number of entries read and retains the source iterator until exhaustion or failure.

`TakeUntilTimeout(deadline, onTimeout, timeProvider)` checks an absolute deadline in whole Unix seconds before opening the source and after each yielded entry. The optional callback receives the last value and key, or two nulls if enumeration starts at or after the deadline. The optional clock defaults to `TimeProvider.System`.

`WithHeartbeat(interval, callback)` starts a fresh interval on each enumeration. When an entry arrives after at least one interval has elapsed, the callback runs once before that entry is yielded, and the interval starts again. Supply seconds or a `TimeSpan` in whole seconds, and optionally a `TimeProvider` for deterministic timing.

Use `Dot()` to flatten nested lazy collection keys such as `users.0.name` and `Undot()` to rebuild the nested structure. `Dot(depth)` caps the number of levels flattened. Each operation reads the full source when its result is enumerated.

`Shuffle()` reads and shuffles the lazy collection on each enumeration. `Random()` reads immediately and returns one value. `Random(count)` captures a sample once and returns it as a lazy collection. Pass `preserveKeys: true` to retain the sampled entries’ keys.

`Collapse()` streams one level of nested entries with consecutive numeric keys. `CollapseWithKeys()` keeps the inner keys, including repeated keys during iteration. Both skip scalar entries. Calling `All()` keeps the last value for each repeated key.

`Before(value)` and `After(value)` return the adjacent value at the first match in a lazy collection, or null if the match or its neighbor is absent. Pass `strict: true` to distinguish types. `BeforeBy` and `AfterBy` accept predicates on the value and optional key and read only as far as the requested neighbor requires.

On lazy collections, `HasSole()` and `HasMany()` check for exactly one or at least two entries. Both stop at the second match and accept a predicate or field comparison such as `HasMany("age", ">", 18)`. Laravel's older aliases `ContainsOneItem` and `ContainsManyItems` are also available.

`lazy.Unique()` yields the first entry for each distinct value and preserves its key. Supply a field path or selector to compare a derived value. Use `strict: true` to distinguish numeric strings from numbers. Each enumeration tracks its own seen values.

`lazy.Map(selector)`, `Filter(predicate)` and `Reject(predicate)` transform entries as they are read and preserve the source keys. Without a predicate, `Filter()` keeps truthy values and `Reject()` keeps falsy values under Laravel's rules.

`lazy.TapEach((value, key) => ...).Take(5)` runs the callback only as entries are consumed and stops after the fifth entry. A negative count returns the final entries in source order and requires traversing the source to its end.

`rows.Lazy()` snapshots the current entries of a collection. Use `LazyCollection.FromFactory(() => source)` to defer reading a source and start it again on each enumeration. `All()` materializes a dictionary, `Collect()` returns an ordinary collection and `Eager()` freezes the current entries in another lazy collection.

`Every("age", ">=", 18)` checks all rows and `ContainsWhere("age", ">=", 18)` checks for any match. `Partition("age", ">=", 18)` returns the matching and remaining rows as two collections with their original keys.

`HasSole()` checks for exactly one entry and `HasMany()` checks for two or more. Pass a callback or a field comparison such as `HasMany("age", ">", 18)` to count only matching entries.

`FirstWhere("material", "paper")` returns the first matching row or null. It accepts the same field comparisons as `WhereField`, or a predicate over the value and optionally its key. Evaluation stops at the first match.

`WhereField("price", ">=", 10)` filters rows by a field comparison and preserves their keys. The two-argument form uses loose equality. Use `"==="` for strict equality, or pass just the path for Laravel's comparison with true. Use `Filter` for callback predicates.

`WhereBetween("price", bounds)` keeps rows whose field lies between the first and last bounds, including both endpoints. `WhereNotBetween` keeps rows outside that range. Pass a null path to compare whole values. Both methods preserve keys.

`Mode()` returns every most frequent non-null value in first-seen order, or null if there are none. Pass a dotted path to count field values. Integer keys, including equivalent numeric strings, produce a `long` result. Fractional values retain their numeric type.

`Median()` orders the non-null values and returns the middle entry for an odd count or the average of the middle pair for an even count. Pass a dotted field path to find the median of row values. An empty selection returns null.

`Min()` and `Max()` return the smallest or largest value, preserving its type. Pass a dotted field path or selector to compare projected values. Empty collections and projections containing only nulls return null.

`Sum()` and `Average()` aggregate numeric entries. Pass a dotted field path or a selector to aggregate row values. Integral sums and exact integer averages return a boxed `long`. Floating-point results return a boxed `double`. Nulls and missing fields are skipped. With no values, the sum is zero and the average is null.

`WhenEmpty(rows => ...)` and `WhenNotEmpty(rows => ...)` choose a callback based on the number of entries. Both accept an optional second callback for the opposite case. `UnlessEmpty` and `UnlessNotEmpty` provide the inverse conditions.

`When(condition, callback, otherwise)` runs the callback when the condition is truthy under Laravel's rules. `Unless` runs it when the condition is falsy. Both callbacks receive the collection and the original condition. The optional alternative runs when the primary callback is skipped. A null callback result continues the chain with the original collection.

`SelectFields("first", "email")` projects each row into a dictionary with the requested fields, skips missing fields and preserves the outer keys. Pass null to copy all rows or use `SelectFieldsFrom(fields)` with a collection of field names.

`Prepend(value)` inserts a value at the front and renumbers numeric keys. `Prepend(value, key)` places the given key first, replacing any old value for that key. `Unshift(first, second)` inserts multiple values at the front in argument order. All three calls mutate the collection.

Read and write literal collection keys with `rows["name"]` or `rows[0]`. Assigning to `rows[null]` appends an entry. `OffsetExists(key)` checks for a non-null value. `Has(key)` includes stored nulls.

`GetOrPut(key, value)` returns the stored entry, inserting the supplied value only when the key is missing. `GetOrPutWith(key, factory)` computes the value lazily. An existing null counts as present. A null key checks the empty-string key first and appends on a miss.

`Put(key, value)` writes a literal key in place. A null key appends the value. `Push(first, second)` appends values in argument order using numeric keys. Both return the same collection.

`Forget("name", "email")` removes literal top-level keys in place and returns the same collection. Use `ForgetFrom(keys)` when another collection contains the keys to remove.

`Collection.Make(source)` and the constructor copy another collection's entries directly. For custom sources they read an `IArrayable` projection, enumerable entries, encoded JSON from `IJsonable`, or an `IJsonSerializable` projection in that order. A scalar projection becomes one entry. When encoding a row implementing both JSON contracts, `JsonSerialize()` takes precedence over `ToJson()`.

`ToDictionary()` exports collection entries with their keys and asks each `IArrayable` item for its array representation. Nested collections and Fluent rows implement this contract. Custom rows can implement `ToArrayValue()` to control their dictionary and JSON output.

`ToJson()` and `ToString()` encode collections with consecutive numeric keys as JSON arrays and keyed collections as JSON objects. `ToPrettyJson()` uses four-space indentation. Both JSON methods accept serializer options. Derived collections can override `JsonSerialize()` to supply the value to encode.

`Random()` returns one value. `Random(count, preserveKeys: true)` samples distinct entries and keeps their original keys. The count can also be a numeric string or a function of the collection. Requesting more entries than the collection contains throws. `Shuffle()` returns all values in random order with new numeric keys.

`MergeRecursive(other)` combines entries at matching named keys, collecting scalar values into a list and merging nested dictionaries recursively. Numeric entries append in order.

`ReplaceRecursive(other)` returns a new collection with matching keys replaced at each level of nested dictionaries and lists. Unspecified entries retain their positions, including entries at numeric keys. New keys are appended in input order.

`IntersectAssoc(other)` keeps entries with matching keys and values. `DiffAssoc(other)` keeps the remaining entries. The `IntersectAssocUsing` and `DiffAssocUsing` variants take a custom key comparison and compare values by their string representations.

`Intersect(other)` keeps entries whose values occur in the other collection. `Diff(other)` keeps the rest. Both compare string representations and preserve the original keys, order and duplicate entries. Use `IntersectUsing` or `DiffUsing` with a comparison delegate for custom value comparisons.

`IntersectByKeys(other)` keeps entries whose keys also occur in the other collection. `DiffKeys(other)` keeps entries whose keys are absent. Both preserve source values and order. `DiffKeysUsing(other, comparison)` accepts a custom key comparison, such as `StringComparer.OrdinalIgnoreCase.Compare`.

`Collection.Wrap(value)` copies entries from arrays, dictionaries and collections, wraps a scalar or object as one entry, and returns an empty collection for null. Pass a factory as the second argument to construct a derived collection. `Collection.Unwrap(value)` extracts a collection's dictionary or returns the supplied value. `rows.Collect()` creates an independent base collection with the same entries.

`MapInto<T>()` constructs one instance per entry using a public constructor that accepts the value and its key, or just the value. `MapIntoEnum<T>()` resolves each entry to a numeric or string-backed enum member and throws for an unmatched value. Both methods preserve keys.

`GroupByMany(new[] { "skill", "roles" }, preserveKeys: true)` groups rows by skill, then by role within each skill. To mix fields and callbacks, pass a sequence of selectors and use `Collection.FieldSelector(path)` for the field levels.

`GroupBy("team")` returns a collection of groups containing the original rows. `GroupByValue(selector)` computes group names from a value and optionally its key. Return an array of names to place a row in several groups. Pass `preserveKeys: true` to retain the original keys within each group.

`SortByMany([("team", false), ("score", true)])` orders rows by team ascending, then by score descending. Each tuple supplies a field path and its descending flag. Full ties keep their original order. An optional sort mode applies to every field.

`CollectionSortMode.Numeric` compares numbers and numeric strings by their numeric values. `StringIgnoreCase` and `NaturalIgnoreCase` ignore letter case. `LocaleString` follows the current .NET culture.

`SortBy("person.name")` and `SortByDesc("person.name")` order rows by a dotted field path. A selector can also compute a sort key from each value and optionally its original key. Both methods preserve keys and ties and accept the same sort modes as `Sort`.

`Sort()` and `SortDesc()` order values while preserving their keys and the original order of ties. Use `CollectionSortMode.Natural` for labels such as T2 and T10, `CollectionSortMode.String` for ordinal string comparisons, or pass a comparison delegate to `Sort`.

`SortKeys()` and `SortKeysDesc()` return a collection ordered by its keys, keeping each value attached to its key. Numeric keys compare by value. Pass a comparison such as `StringComparer.OrdinalIgnoreCase.Compare` to `SortKeysUsing` for custom ordering.

`Multiply(3)` returns a new collection containing three repetitions of the original values in order, with consecutive numeric keys. A zero or negative multiplier returns an empty collection.

`Splice(offset, length, replacement)` edits a collection in place and returns the removed entries. Omit the length to remove through the end, or use zero to insert without removing anything. Negative offsets count from the end. A negative length leaves that many trailing entries intact.

`Pop()` removes the last entry and `Shift()` removes the first. Both return its value or null on an empty collection. A count greater than one returns a collection of removed values in removal order. Zero returns an empty collection. A negative count is empty for `Pop` and throws for `Shift`.

`Pull("user.name", fallback)` retrieves and removes an entry, including entries inside nested collections. An exact top-level key takes precedence over a dotted path. A missing entry returns the fallback, which defaults to null.

`Transform((value, key) => ...)` replaces values in the same collection and preserves the keys. It also accepts a callback that takes only the value. Other references to the collection see the transformed values.

`Pad(5, value)` appends copies of a value until the collection has five entries. Use a negative size to prepend them. The method returns a new collection and preserves all existing entries.

`Percentage(predicate, precision: 2)` returns the percentage of entries matching a value or value-and-key predicate, rounded to the requested precision. An empty collection returns null.

`Before(value)` and `After(value)` return the neighbor of the first match in iteration order, or null when the match or neighbor is missing. Pass `strict: true` for strict value comparisons. `BeforeBy` and `AfterBy` accept predicates over a value or a value and its key.

`Value("user.name", fallback)` returns a field from the first row containing that path. If every row lacks the field, it returns the supplied fallback, which defaults to null.

`WhereIn("user.id", ids)` keeps rows whose field matches a candidate value. `WhereNotIn` keeps the other rows. Both preserve keys and accept `strict: true` to distinguish numbers from numeric strings. A null path compares each whole entry.

`WhereNull()` keeps null entries and `WhereNotNull()` keeps all other values, including false and empty strings. Pass a dotted path to test a field and return the original rows with their keys. A missing field is treated as null.

`WhereInstanceOf<T>()` keeps values assignable to a .NET type and preserves their keys. `Ensure<T>()` returns the same collection if every entry matches and throws `InvalidOperationException` identifying the first mismatched key otherwise. Both methods also accept multiple `Type` arguments as alternatives.

`Every(predicate)` stops at the first failing entry and returns true for an empty collection. Use `Every("active")` to check field truthiness, or `Every("role", "admin")` to compare a field across all rows.

`Contains(value)` and `DoesntContain(value)` test membership using Laravel value comparison. Pass `strict: true` to distinguish types. `ContainsField("user.id", expected)` checks a nested field, and `ContainsBy((value, key) => ...)` stops at the first matching entry.

`Search(value)` returns the original string key of the first matching entry, or null if no entry matches. Pass `strict: true` to distinguish numbers from numeric strings. `SearchBy` accepts a predicate over the value and optionally its key.

`Reject(predicate)` returns entries for which the predicate is false, preserving their keys. `Reject()` removes truthy values, and `RejectValue(value)` removes entries equal to the supplied value under Laravel's loose comparison rules.

`Sole()` returns the only item in a collection. Supply a predicate or a field and expected value to select the sole matching row. Zero matches throw `KeyNotFoundException`. Multiple matches throw `MultipleItemsFoundException`, whose `Count` gives the number of matches.

`Unique("user.id")` keeps the first row for each ID. `Duplicates("user.id")` returns the repeated IDs under their later source keys. Omit the path to compare whole values or pass a selector to compute a comparison value. Use `strict: true` to distinguish values such as the number 2 and the string `"2"`.

`names.Zip(emails, roles)` groups values at the same position into a collection for each row. Output runs to the longest input and fills missing positions with null. Source keys do not affect pairing.

`sizes.CrossJoin(colors, styles)` returns a collection containing every combination of one value from each input. Rows are arrays in argument order, with the final input varying fastest. An empty input produces an empty result.

`Dot()` turns nested map and list entries into dotted keys such as `meta.tags.0`. Pass a depth to keep deeper values nested. `Undot()` builds a nested collection of attributes from dotted keys.

`Join(", ", " and ")` joins collection values with an optional final separator. Use `Implode("user.email", ",")` to join a field from each row, or pass a selector to compute the text for each entry. The default separator for `Implode` is the empty string.

`Collection.Range(from, to, step)` creates an ascending or descending integer range with a default step of one. `Collection.Times(count, callback)` calls the callback for each integer from one through count. Omit the callback to collect the integers themselves.

`Pipe(callback)` passes the collection to a callback and returns its result. `PipeInto<T>()` constructs a class using a public constructor that accepts the collection. `PipeThrough(stage1, stage2)` sends each result to the next stage, starting with the original collection.

`FlatMap(row => ...)` maps each row and collapses the results by one level. Use the two-argument callback to read the source key. For example, mapping people to their hobby lists produces one collection of hobbies in source order.

`Each((value, key) => ...)` visits entries in insertion order. A callback returning false stops iteration after that entry. `Tap(collection => ...)` calls the callback once with the collection itself. Both methods return the original collection for chaining.

`MapSpread(args => ...)` and `EachSpread(args => ...)` pass the values of each indexed row or nested collection followed by the row's original key. `MapSpread` collects the callback results. `EachSpread` returns the source collection and stops early if the callback returns false.

`Flatten()` collects nested values into a sequential collection. Pass a depth to limit how many levels it unwraps. `Collapse()` merges one level of sequences, skips scalar entries, and reindexes numeric keys. `CollapseWithKeys()` retains inner keys and replaces repeated keys with their last value.

`Merge(source)` overwrites named keys and appends numeric entries with new sequential keys. `Replace(source)` overwrites matching keys, including numeric keys. `Union(source)` keeps existing entries and adds only missing keys. All three return a new collection.

`Concat(source)` appends the values of a sequence, map, or collection in iteration order. The result keeps the original collection's keys and assigns successive integer keys to appended entries.

`Flip()` swaps string and integer values with their original keys, skipping other values. `keys.Combine(values)` pairs the two collections by position, using the first collection's values as keys. The inputs must have equal lengths. For repeated keys, the last value wins.

`Only("name", "email")` selects literal keys in source order. `Except("user.email")` removes a key or dotted path from a copy. Passing null to either method copies all entries. `OnlyFrom` and `ExceptFrom` take another collection whose values supply the keys.

`Nth(3, offset: 1)` takes every third item starting at position one and reindexes the result. A negative offset starts from the end. `Reverse()` reverses the iteration order and preserves the original keys.

`var (free, paid) = courses.Partition("free");` splits entries by the truthiness of a field. Supply a second argument to compare a field with a value, or a predicate for comparisons such as age limits. Both groups preserve their original keys and order.

`CountBy()` counts occurrences of each scalar value. Pass a dotted field path or a selector receiving the row and its key to count by a category. The resulting keys follow the order in which each category first appears.

`Reduce((sum, value, key) => sum + (int)value!, 0)` folds entries in insertion order. Omitting the seed starts with null. `ReduceInto` passes a typed accumulator by reference. `ReduceSpread` passes an array of accumulators and uses the array returned by each callback for the next entry.

`TakeWhile` and `SkipWhile` test consecutive entries from the start. `TakeUntil` stops before the first match, while `SkipUntil` includes that match in its result. Predicates receive the value and original key. The corresponding `Value` methods, such as `SkipUntilValue(3)`, use strict Laravel value comparison.

`Slice(offset, length)`, `Take(count)`, `Skip(count)`, and `ForPage(page, perPage)` preserve entry keys. A negative slice offset starts from the end, and a negative length leaves that many trailing entries out. `Take(-2)` returns the last two entries. Page numbering starts at one.

`Sliding()` returns overlapping pairs with their original keys. Set `size` and `step` to change the window length and the distance between starting positions. Only complete windows are returned, and both arguments must be positive.

`Split(3)` distributes items as evenly as possible among up to three groups, giving the first groups any extra items. Numeric keys restart at zero in each group. `SplitIn(3)` preserves keys and fills each group to the same capacity before starting the next. For ten items the group sizes are 4/3/3 and 4/4/2 respectively.

`Chunk(3)` returns collections of up to three items with their original keys. Use `preserveKeys: false` to number each chunk from zero. `ChunkWhile` keeps consecutive entries together while its callback returns true. The callback receives the next value, its original key, and the current chunk.

`MapToDictionary((value, key) => (groupKey, groupValue))` gathers each group's values into an array in input order. `MapToGroups` takes the same callback and returns a collection for each group, so you can chain collection methods on the result.

`MapWithKeys` builds a collection from the key/value pairs your callback returns for each row. The callback can also receive the original key and can return zero, one, or several pairs. Later values replace earlier values for the same key.

`rows.KeyBy("user.id")` indexes entire rows by a nested field. A selector can compute the new key from the row and its original key. Repeated keys retain the last row, and a missing key field maps to the empty string.

`rows.Pluck("user.email", "user.id")` collects email addresses keyed by user ID. Omit the key path to get sequential keys. Later rows replace earlier values that share a key. `PluckBy` accepts callbacks for computed values or keys.

`Get("user.name")` looks up the literal collection key, including the dot. Supply a fallback value or use `GetOrElse` with a factory. A stored null counts as present. `Has` requires every supplied key and `HasAny` requires at least one.

`First()` and `Last()` return values in insertion order and accept an optional predicate and fallback. Use `FirstOrElse` or `LastOrElse` for a fallback factory. `FirstOrFail` throws `KeyNotFoundException` when no entry matches, and treats a matching null as a value.

`Map` transforms values and `Filter` keeps matching entries. Both preserve keys and return a new collection. Callbacks can receive the value alone or the value and its key. Calling `Filter()` drops values Laravel treats as false, including the string `"0"`. Use `Values()` to reindex the result or `Keys()` to collect the original string keys.

Use `Collection.Make(source)` or `new Collection(source)` to collect a scalar, sequence, or map. Numeric keys use invariant strings. `All()` returns a copy of the keyed items. `Count`, `IsEmpty`, and `IsNotEmpty` describe the collection.

## Fluent attributes

`fluent.Collect()` copies the attributes into a collection. Use `Collect("authors.taylor.products")` to collect a nested value, or `Collect(["users", "email"])` to retain the selected field names.

`fluent.Only("name", "developer.city")` returns a copied map containing the selected paths, retaining present null values and skipping missing paths. `Except` returns a copied map with the specified paths removed.

`fluent.Integer("page.size")` and `fluent.Float("item.price")` accept numbers and numeric prefixes in strings. Pass `strict: true` to require a complete numeric value in the requested format. Both accept a nullable fallback. `IntegerOrElse` and `FloatOrElse` evaluate a fallback factory on demand.

`fluent.String("user.name")` and its alias `Str` return .NET strings. Numeric inputs use invariant formatting and existing strings retain their spelling. Strict mode uses the fallback for arrays and booleans. `StringOrElse` computes the fallback on demand.

`fluent.Boolean("user.active")` recognizes boolean values and strings such as `"on"` and `"yes"`. Use `Boolean(path, null, strict: true)` to distinguish a false value from missing, blank, or unrecognized input. `BooleanOrElse` accepts a fallback factory.

`fluent.Array()` copies all attributes. Pass a list of paths to select fields or one path to read its value as a dictionary. A scalar occupies key `"0"`, a missing field returns an empty dictionary, and a nested `Fluent` supplies its attributes.

`fluent.Clamp("page.size", 1, 100, fallback: 25)` bounds a number or numeric string to the inclusive range. Missing and nonnumeric values use the fallback, which is also clamped.

`fluent.Uuid("user.id")` parses a UUID into a nullable `Guid`. `fluent.Ulid("event.id")` returns a `Ulid` whose string form is uppercase. Both return null for missing or blank fields and throw `FormatException` for invalid identifiers.

`fluent.Enum<Status>("user.status")` reads a numeric enum value or a string mapped with `JsonStringEnumMemberName`. Supply a fallback value or factory for missing fields or valid backing values that have no matching member. Values that cannot be converted to the enum backing type throw `ArgumentException`, following Laravel's native TypeError behavior. `Enums<Status>` returns matching entries with their original keys and applies the same conversion rules to every element. Null list elements coerce to backing zero; false is a valid zero value. `WhenEnum<Status>` calls the supplied function with the parsed value. Runtime overloads accept `Type` and retain lazy fallback callbacks; unsupported non-enum types return the fallback or an empty map.

`fluent.Set("computer.color", "silver")` creates or replaces nested map and list entries and returns the same instance. Use a wildcard such as `users.*.active` to update every existing member of a collection. Indexer assignment treats the entire key literally.

`WhenHas`, `WhenFilled`, and `WhenMissing` run a callback with the selected value when the condition holds. A truthy callback result is returned directly. A falsy result returns the Fluent instance for chaining. An optional fallback callback supplies the result when the condition fails.

`Has` and `Exists` check that every supplied key exists, including null or blank attributes. `Missing` detects an absent key and `HasAny` checks for at least one present key. Use `Filled`, `IsNotFilled`, or `AnyFilled` to check values by dotted path. False, zero, and arrays count as filled.

`new Fluent(new { name = "Taylor", age = 25 })` reads public instance fields and readable properties. Dictionaries keep their keys, and ordinary sequences receive numeric string keys in enumeration order.

`fluent.ToJson()` encodes sequential numeric keys as a JSON array and named or sparse keys as a JSON object. This also applies to nested attribute maps. `ToPrettyJson()` uses four-space indentation. Both accept `JsonSerializerOptions`.

`fluent.Get("user.name")` follows a dotted path through attributes. `fluent.Scope("authors.taylor.products")` returns an independent Fluent instance containing that subtree. A scalar becomes a single indexed attribute. Both methods accept a fallback for missing paths.

`LaravelDotnet.Support.Fluent` holds ordered attributes. Construct it from key/value pairs, read or write literal keys with the indexer, and use `Fill` to merge more attributes. `Value(key, fallback)` uses the fallback only for a missing key. Enumerate the attributes or call `ToDictionary()` for a snapshot.

`Arr.PrependKeysWith(items, "test.")` adds the literal prefix to every top-level key, including numeric list indexes. Nested keys retain their original names.

`Arr.Wrap(value)` returns a dictionary using the port's string keys. Null produces an empty dictionary, a scalar or object becomes the entry at `"0"`, and lists and dictionaries retain their entries.

`Arr.Reject(items, (value, key) => key == "internal")` excludes matching entries and preserves the order and keys of the remaining entries.

`Arr.Every(items, predicate)` and `Arr.Some(items, predicate)` pass the value and key to the predicate and stop as soon as the result is known. On empty input, `Every` returns true and `Some` returns false.

`Arr.Select(rows, "name", "age")` projects each row onto the requested literal keys and keeps its outer key. Missing fields are skipped. Present null dictionary entries are retained, while null object properties are omitted.

`Arr.Take(items, 3)` returns the first three entries. A negative limit takes entries from the end in source order. Integer keys are renumbered from zero, and named keys are preserved.

`Arr.IsList(items)` checks for consecutive keys starting at zero in iteration order. Empty collections qualify. `Arr.IsAssoc(items)` recognizes named, sparse, or out-of-order keys.

`Arr.Join(["a", "b", "c"], ", ", " and ")` returns `a, b and c`. Omit the final separator to use the same separator throughout a string sequence.

`Arr.MapSpread(rows, args => ...)` maps indexed rows of any width. The callback receives the row values in order followed by the outer key. For example, the first row `[1, "a"]` in a list supplies `[1, "a", "0"]`.

`Arr.KeyBy(rows, "id")` indexes complete rows by a field, including dotted paths through nested maps or public object members. A selector can compute the key from the row and original key. Later rows replace earlier ones when their keys match.

`Arr.Pluck(rows, "users.*.first")` extracts a value per row in order. Wildcards collect nested values and missing fields yield null. Pass a null path for complete rows, or use `Arr.PluckPath(rows, "user", "0")` for explicit path segments.

Pass a third argument to index plucked values by another field. For example, `Arr.Pluck(rows, "role", "name")` returns a map of names to roles. When keys repeat, the last row supplies the value.

`Arr.HasAll(items, "name", "user.city")` checks that every supplied path exists. Present null and empty values count. Calling it without any keys returns false.

`Arr.OnlyValues(items, values)` keeps entries matching any supplied value. `Arr.ExceptValues` removes them. Both preserve the original keys and accept a scalar or a list of candidates. Pass `strict: true` to distinguish numeric strings, numbers, and booleans.

`Arr.Random(items)` picks one value. Supply a count to sample entries without replacement in their original order. Pass `preserveKeys: true` to retain the source keys. Requesting more entries than exist throws `ArgumentException`. `Arr.Shuffle(items)` returns the values in random order.

`Arr.ToCssClasses(items)` joins class names in input order. Numeric keys contribute their values, while named keys contribute the class name when their condition is truthy. `Arr.ToCssStyles(items)` applies the same selection to CSS declarations and ends each declaration with a semicolon.

`Arr.String`, `Arr.Boolean`, `Arr.Integer`, and `Arr.Float` read typed scalar values by path. Pass a typed fallback for missing keys. A missing key without a fallback, a present null, or a mismatched type throws `ArgumentException`. Integer and floating-point results use `long` and `double`.

`Arr.Array(items, "settings.roles")` reads a list or dictionary as a copied map with string keys. Indexed entries use keys such as `"0"`. Supply a list or dictionary fallback for missing paths. A present scalar or null throws `ArgumentException`.

`Arr.Map(items, (value, key) => ...)` transforms values and preserves their keys. Use `Arr.MapWithKeys` when each callback supplies its own key-value pairs. Later values replace earlier values with the same key. Both helpers also accept a value-only callback.

`Arr.CrossJoin([sizes, colors])` returns one row per combination, with colors varying fastest. An empty dimension produces no rows. Zero dimensions produce one empty row.

`Arr.Flatten(items)` collects nested dictionary and sequence values into one array in traversal order, including nulls. Supply a depth such as `Arr.Flatten(items, 1)` to flatten just one nested level.

`Arr.Collapse(rows)` merges one level of dictionaries and sequences. Numeric keys are renumbered from zero and later rows replace earlier values at the same string key. Scalar rows are skipped.

`Arr.Prepend(items, value)` puts a value first and renumbers numeric keys. Supply a third argument to prepend under a specific key and preserve all other keys. An explicit null key maps to the empty string.

`Arr.Add(items, "product.price", 100)` returns a copy with a value at a missing or null path. Existing non-null values are preserved. Use string paths such as `"1.1"` for nested numeric keys.

`Arr.Push(items, "office.furniture", "Chair", "Lamp")` appends values to a nested list or map, creating the target when missing. A null path appends to the root. It returns the same mutable dictionary and throws `ArgumentException` for a scalar or null target.

`Arr.First` and `Arr.Last` return the first or last value matching an optional value/key predicate. A matching null is returned as null. Use `FirstOrElse` or `LastOrElse` to compute a fallback only when no match exists.

`Arr.Sole(items, predicate)` returns the unique matching value. Omit the predicate to require a single item in the entire input. Zero matches throw `KeyNotFoundException`. Multiple matches throw `MultipleItemsFoundException` with the match count in `Count`.

`Arr.Where(items, (value, key) => value is string)` selects entries and preserves their keys and order. `Arr.WhereNotNull(items)` removes null entries while retaining zero, false, empty strings, and empty lists.

`var (keys, values) = Arr.Divide(items);` returns parallel arrays in source order. Each string key corresponds to the value at the same index.

`var (passed, failed) = Arr.Partition(items, (value, key) => key == "enabled");` splits a dictionary or list into two ordered dictionaries. Both preserve the original keys. List indexes use their decimal string representation.

`LaravelDotnet.Support.Arr` provides dotted lookups for dictionaries and lists. `Get` prefers literal keys, `Exists` checks a single key without traversal, and `Has` and `HasAny` distinguish missing entries from stored nulls. Use `GetOrElse` for a lazily evaluated default. `Arr.Dot` flattens nested lists and maps with an optional prefix and depth limit. `Arr.Undot` rebuilds a nested structure from dotted keys. `Only` selects literal root keys, while `Except` returns a copy with selected paths removed. `Forget` and `Pull` update a mutable dictionary and preserve sparse numeric keys. [Laravel array helper tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Support/SupportArrTest.php)

`LaravelDotnet.Configuration.ConfigRepository` accepts a dictionary of configuration values. Nested dictionaries and lists support dot notation. Literal top-level keys take precedence, so a stored key named `"app.name"` wins over the nested path. `Has` distinguishes a present null from a missing key. Use `GetValue<T>` for strict type checking, `GetMany` for multiple keys, and `All` for a snapshot.

```csharp
var config = new ConfigRepository(new Dictionary<string, object?>
{
    ["app"] = new Dictionary<string, object?> { ["debug"] = false }
});
bool debug = config.GetValue<bool>("app.debug");
```

Write a dotted path with `config["app.debug"] = true` or update several paths together with `SetMany`. `Push` and `Prepend` create a list when its key is missing. `Unset` assigns null and preserves the key, matching Laravel's configuration repository.

[Laravel configuration tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Config/RepositoryTest.php)

## Number helpers

`Number.Trim(12.0)` returns a boxed `long`, and `Number.Trim(12.30)` returns a boxed `double` equal to 12.3. The integer overload preserves the full 64-bit value. Infinity and NaN remain floating-point values.

`Number.WithLocale("de", () => Number.Format(1234))` returns `1.234` and restores the caller's locale. `WithCurrency` scopes the currency code in the same way. `DefaultCurrency` starts at USD and `UseCurrency` changes it for the current async flow. Both scoped helpers return the callback result and restore the previous setting on exceptions.

`Number.Percentage(12.5, precision: 2)` returns `12.50%`. Supply the value in percentage points. `maxPrecision` trims trailing fractional zeros, and `locale` controls separators and placement of the percent sign.

`Number.ForHumans(1234, precision: 2)` returns `1.23 thousand`, and `Number.Abbreviate(1234, precision: 2)` returns `1.23K`. Both use the active locale for the numeric portion and advance to the next unit when rounding reaches 1,000.

`Number.FileSize(1264, precision: 2)` returns `1.23 KB`. File sizes scale by powers of 1024 through YB and use the current number locale. Use `maxPrecision` to drop trailing zeros.

`Number.Format(1234.5, precision: 2)` returns `1,234.50`. Use `maxPrecision` to omit trailing fractional zeros or `locale: "de"` for German separators. Formatting defaults to English. `Number.UseLocale` changes the default for the current async execution context.

`Number.Pairs(20, 10)` returns the inclusive ranges `(0, 9)`, `(10, 19)`, and `(20, 20)`. Use `start` to set the first lower bound and `offset: 0` for adjacent ranges that share endpoints. Fractional steps are supported.

## String helpers

`Str.Take("A🚀B", 2)` returns `A🚀`. A negative limit takes Unicode code points from the end, so `Str.Take("A🚀B", -2)` returns `🚀B`.

`Str.StartsWith(value, prefixes)` and `Str.EndsWith(value, suffixes)` accept a single candidate or a sequence. Matching is case-sensitive and skips empty candidates. `Str.DoesntStartWith` and `Str.DoesntEndWith` return the inverse.

`Str.SubstrCount("ab🙂cd🙂ef", "🙂", 0, 6)` returns 2. It counts non-overlapping, case-sensitive matches within the optional range. Offset and length use the same Unicode code-point units as `Str.Substr`.

`Str.ParseCallback("Controller@show")` returns the named tuple `(Target: "Controller", Method: "show")`. A callback without a method uses the optional default method or returns null for `Method`. PHP anonymous class names retain their embedded `@anonymous` marker.

`Str.UcSplit("myPHPApp")` returns `["my", "P", "H", "P", "App"]`. Each Unicode uppercase letter starts a new part.

`Str.Mask("person@example.com", "*", 0, 6)` returns `******@example.com`. Index and length count Unicode code points. A negative index counts from the end. Omit the length to mask the remainder. The first code point of the mask supplies each replacement.

`Str.Numbers("(555) 123-4567")` returns `5551234567`. It keeps ASCII digits in order, including leading zeros. Pass a sequence or keyed dictionary to process each string separately.

`Str.PadLeft`, `Str.PadRight`, and `Str.PadBoth` extend a string to a length measured in Unicode code points. Pass a repeating padding string or omit it to use spaces. For example, `Str.PadBoth("Alien", 10, "_")` returns `"__Alien___"`.

`Str.Squish("  Laravel\t PHP  ")` returns `Laravel PHP`. It trims invisible characters at the edges and collapses runs of whitespace and Hangul fillers to a single space.

`Str.Words("Taylor Otwell", 1)` returns `Taylor...`. The default limit is 100 whitespace-delimited words. Pass a third argument to customize the ending. Inputs that fit retain their original whitespace.

`Str.Swap(replacements, subject)` applies a dictionary of literal substitutions in a single pass over the input. When keys overlap at the same position, the longest matching key wins. Replacement text is emitted verbatim.

`Str.ReplaceArray("?", new[] { "first", "second" }, "?/?/?")` returns `first/second/?`. Each original placeholder consumes one replacement. An exhausted sequence leaves the remaining placeholders in place.

`Str.ReplaceStart("http://", "https://", url)` replaces a matching prefix. `Str.ReplaceEnd(".php", ".html", path)` replaces a matching suffix. Both use case-sensitive literal matching.

`Str.ReplaceFirst("red", "blue", "red red")` returns `blue red`. Use `ReplaceLast` to replace the final literal match instead. Empty or missing search text leaves the subject unchanged.

`Str.Position("🚀a🚀b", "🚀", 1)` returns 2. Both the search offset and the result count Unicode code points. The search is case-sensitive and returns null for a missing needle.

`Str.Substr("A🚀BC", 1, -1)` returns `🚀B`. Start and length count Unicode code points. A negative start counts back from the end, and a negative length omits that many trailing code points.

`Str.Length("A🚀")` returns 2. `Str.CharAt(value, index)` uses zero-based Unicode code-point indexes, accepts negative indexes from the end, and returns null outside the string.

`Str.Repeat("ab", 3)` returns `ababab`. The count must be nonnegative. `Str.Reverse("A🚀B")` returns `B🚀A` by reversing Unicode code points.

`Str.Start("assets", "/")` returns `/assets`, and `Str.Finish("assets///", "/")` returns `assets/`. Each helper keeps exactly one copy of the supplied prefix or suffix at that end.

`Str.Wrap("name", "[", "]")` returns `[name]`. `Str.Unwrap` removes each matching side once, including when only one side is present. Omit the third argument to use the same text on both sides.

`Str.Between("[a][b]", "[", "]")` returns `a][b` using the last closing delimiter. `Str.BetweenFirst` returns `a` using the first closing delimiter after the opening match.

`Str.Before("a/b/c", "/")` returns `a`, and `Str.AfterLast("a/b/c", "/")` returns `c`. Use `After` or `BeforeLast` for the other side of the first or last match. An empty or absent delimiter returns the whole input. Integer delimiters use their decimal spelling.

`Str.ChopStart("https://example.com", "http://", "https://")` returns `example.com`. Use `Str.ChopEnd` for suffixes. Both remove the first matching nonempty candidate once, using case-sensitive comparison.

Use `Str.Singular("children")` and `Str.Plural("child")` for English word forms. `Str.Plural("post", 1000, prependCount: true)` returns `1,000 posts`. A collection supplies its count directly. `Str.PluralPascal("ProductCategory")` returns `ProductCategories` by inflecting the final word. CI regenerates the English rule tables and all word pairs from the pinned Doctrine Inflector release.

`fluent-enums` replays the three complete original Fluent enum methods, including callback invocation and return behavior, and adds scalar, array, raw-byte, integer-boundary and numeric string-backed enum matrices. The exporter records the known PHP lossy-conversion/null deprecations and rejects unrelated diagnostics.
