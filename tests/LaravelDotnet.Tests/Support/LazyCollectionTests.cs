using LaravelDotnet.Support;
using LaravelDotnet.Tests.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class LazyCollectionTests
{
    [Fact]
    public void SortByAcceptsCallbacksAndDescendingOrder()
    {
        var names = LazyCollection.Make(new[] { "taylor", "dayle" });
        Assert.Equal(new object?[] { "dayle", "taylor" }, names.SortBy(value => value).All().Values);
        Assert.Equal(new object?[] { "taylor", "dayle" }, names.SortBy(value => value, descending: true).All().Values);
        Assert.Equal(names.SortByDesc(value => value).All(), names.SortBy(value => value, descending: true).All());
        Assert.Equal(new[] { "1", "0" }, names.SortByDesc((_, key) => key).All().Keys);
    }

    [Fact]
    public void SortByManyBreaksTiesByLaterFieldsAndPreservesKeys()
    {
        var visits = new List<string>();
        var rows = LazyCollection.Make(new[] { new { team = "b", rank = 1 }, new { team = "a", rank = 1 },
            new { team = "a", rank = 2 }, new { team = "a", rank = 1 } }).TapEach((_, key) => visits.Add(key));
        var sorted = rows.SortByMany(new[] { ("team", false), ("rank", true) });
        Assert.Empty(visits);
        Assert.Equal(new[] { "2", "1", "3", "0" }, sorted.All().Keys);
        Assert.Equal(new[] { "0", "1", "2", "3" }, visits);
        Assert.Equal(new[] { "0", "1", "3", "2" }, rows.SortBy("rank").All().Keys);
        Assert.Equal(new[] { "2", "0", "1", "3" }, rows.SortByDesc("rank").All().Keys);
    }

    [Fact]
    public void SortOrdersValuesAndRetainsTheirKeys()
    {
        var numbers = LazyCollection.Make(new[] { 5, 3, 1, 2, 4 });
        Assert.Equal(new object?[] { 1, 2, 3, 4, 5 }, numbers.Sort().All().Values);
        Assert.Equal(new object?[] { 5, 4, 3, 2, 1 }, numbers.SortDesc().All().Values);
        Assert.Equal(new[] { "2", "3", "1", "4", "0" }, numbers.Sort().All().Keys);
        Assert.Equal(numbers.SortDesc().All(), numbers.Sort((a, b) => ((int)b!).CompareTo((int)a!)).All());
        var names = LazyCollection.Make(new[] { "T2", "T1", "T10" });
        Assert.Equal(new object?[] { "T1", "T10", "T2" }, names.Sort().All().Values);
        Assert.Equal(new object?[] { "T2", "T10", "T1" }, names.SortDesc().All().Values);
        Assert.Equal(new object?[] { "T1", "T2", "T10" }, names.Sort(CollectionSortMode.Natural).All().Values);
        Assert.Equal(new object?[] { "T10", "T2", "T1" }, names.SortDesc(CollectionSortMode.Natural).All().Values);
    }

    [Fact]
    public void SortKeysCollectsOnEnumerationAndAcceptsACustomComparison()
    {
        var visits = new List<object?>();
        var rows = LazyCollection.Make(new Dictionary<string, object?> { ["b"] = "dayle", ["a"] = "taylor" }).TapEach(visits.Add);
        var ordered = rows.SortKeys();
        Assert.Empty(visits);
        Assert.Equal("taylor", ordered.First());
        Assert.Equal(new object?[] { "dayle", "taylor" }, visits);
        Assert.Equal(new[] { "a", "b" }, ordered.All().Keys);
        Assert.Equal(new[] { "b", "a" }, rows.SortKeysDesc().All().Keys);
        var mixed = LazyCollection.Make(new Dictionary<string, object?> { ["B"] = "dayle", ["a"] = "taylor" });
        Assert.Equal(new[] { "a", "B" }, mixed.SortKeysUsing(StringComparer.OrdinalIgnoreCase.Compare).All().Keys);
    }

    [Fact]
    public void ReverseRetainsNumericAndNamedKeys()
    {
        var names = LazyCollection.Make(new[] { "zaeed", "alan" }).Reverse().All();
        Assert.Equal(new[] { "1", "0" }, names.Keys);
        Assert.Equal(new object?[] { "alan", "zaeed" }, names.Values);
        var profile = LazyCollection.Make(new Dictionary<string, object?> { ["name"] = "taylor", ["framework"] = "laravel" });
        var reversed = profile.Reverse().All();
        Assert.Equal(new[] { "framework", "name" }, reversed.Keys);
        Assert.Equal(new object?[] { "laravel", "taylor" }, reversed.Values);
    }

    [Fact]
    public void ReverseCollectsOnEachEnumerationAndUsesTheLastValuePerKey()
    {
        var visits = new List<object?>();
        var rows = LazyCollection.Range(1, 3).KeyBy(value => (int)value! % 2).TapEach(visits.Add).Reverse();
        Assert.Empty(visits);
        Assert.Equal(2, rows.First());
        Assert.Equal(new object?[] { 1, 2, 3 }, visits);
        Assert.Equal(new object?[] { 2, 3 }, rows.All().Values);
        Assert.Equal(6, visits.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConcatAppendsArrayAndCollectionValuesWithConsecutiveKeys(bool wrap)
    {
        var letters = new[] { "a", "b", "c" };
        var names = new Dictionary<string, object?> { ["who"] = "Jonny", ["preposition"] = "from", ["where"] = "Laroe" };
        var rows = LazyCollection.Range(4, 6)
            .Concat(wrap ? LazyCollection.Make(letters) : letters)
            .Concat(wrap ? LazyCollection.Make(names) : names)
            .Concat(wrap ? LazyCollection.Make(names) : names).All();
        Assert.Equal(new object?[] { 4, 5, 6, "a", "b", "c", "Jonny", "from", "Laroe", "Jonny", "from", "Laroe" }, rows.Values);
        Assert.Equal(Enumerable.Range(0, 12).Select(i => i.ToString()), rows.Keys);
    }

    [Fact]
    public void ConcatReindexesBothSourcesAndOpensTheSecondOnlyWhenNeeded()
    {
        var visits = new List<object?>();
        var left = LazyCollection.Range(1, 2).KeyBy(_ => "same");
        var right = LazyCollection.Range(3, 5).TapEach(visits.Add);
        var rows = left.Concat(right);
        Assert.Equal(new Dictionary<string, object?> { ["0"] = 1, ["1"] = 2 }, rows.Take(2).All());
        Assert.Empty(visits);
        Assert.Equal(new object?[] { 1, 2, 3 }, rows.Take(3).All().Values);
        Assert.Equal(new object?[] { 3 }, visits);
    }

    [Theory]
    [InlineData(3, 4, new[] { 1, 2, 3, 0 })]
    [InlineData(5, 4, new[] { 1, 2, 3, 4, 5 })]
    [InlineData(3, -4, new[] { 0, 1, 2, 3 })]
    [InlineData(5, -4, new[] { 1, 2, 3, 4, 5 })]
    public void PadExtendsEitherEndWithoutTruncating(int count, int size, int[] expected)
    {
        Assert.Equal(expected.Cast<object?>(), LazyCollection.Times(count).Pad(size, 0).All().Values);
    }

    [Fact]
    public void RightPaddingStreamsOriginalKeysAndCountsDuplicateEntries()
    {
        var visits = new List<object?>();
        var rows = LazyCollection.Range(1, 3).KeyBy(value => (int)value! == 2 ? "name" : "8")
            .TapEach(visits.Add).Pad(5, null);
        Assert.Equal(1, rows.First());
        Assert.Equal(new object?[] { 1 }, visits);
        Assert.Equal(new[] { "8", "name", "8", "9", "10" }, rows.Select(pair => pair.Key));
        Assert.Equal(new object?[] { 1, 2, 3, null, null }, rows.Values().All().Values);
    }

    [Fact]
    public void SelectFieldsProjectsMapsCollectionsAndObjectsAndReindexesTheRows()
    {
        var rows = LazyCollection.Make(new Dictionary<string, object?> {
            ["a"] = new Dictionary<string, object?> { ["first"] = "Taylor", ["last"] = "Otwell", ["email"] = null },
            ["b"] = new Collection(new Dictionary<string, object?> { ["first"] = "Jess", ["email"] = "jess@example.com" }),
            ["c"] = new { first = "Taylor", last = "Otwell", email = (string?)null }
        });
        Assert.Equal(new[] { "a", "b", "c" }, rows.SelectFields(null).All().Keys);
        var selected = rows.SelectFields("first", "email", "missing").All();
        Assert.Equal(new[] { "0", "1", "2" }, selected.Keys);
        Assert.Equal(new Dictionary<string, object?> { ["first"] = "Taylor", ["email"] = null }, Assert.IsType<Dictionary<string, object?>>(selected["0"]));
        Assert.Equal(new Dictionary<string, object?> { ["first"] = "Jess", ["email"] = "jess@example.com" }, Assert.IsType<Dictionary<string, object?>>(selected["1"]));
        Assert.Equal(new Dictionary<string, object?> { ["first"] = "Taylor" }, Assert.IsType<Dictionary<string, object?>>(selected["2"]));
    }

    [Fact]
    public void SelectFieldsFromReadsOnlyRequestedRows()
    {
        var visits = new List<object?>();
        var rows = LazyCollection.Range(1, 3).TapEach(visits.Add).Map(value => new { id = value });
        var projected = rows.SelectFieldsFrom(new Collection(new[] { "id", "missing" }));
        Assert.Empty(visits);
        Assert.Equal(new Dictionary<string, object?> { ["id"] = 1 }, Assert.IsType<Dictionary<string, object?>>(projected.First()));
        Assert.Equal(new object?[] { 1 }, visits);
    }

    [Fact]
    public void OnlyAndExceptAcceptNamedKeysAndCollectionsOfKeys()
    {
        var data = LazyCollection.Make(new Dictionary<string, object?> { ["first"] = "Taylor", ["last"] = "Otwell",
            ["email"] = "taylorotwell@gmail.com" });
        Assert.Equal(data.All(), data.Only(null).All());
        Assert.Equal(data.All(), data.Except(null).All());
        Assert.Equal(new[] { "first" }, data.Only("first", "missing").All().Keys);
        Assert.Equal(new[] { "first" }, data.Except("last", "email", "missing").All().Keys);
        Assert.Equal(new[] { "first", "email" }, data.OnlyFrom(new Collection(new[] { "email", "first" })).All().Keys);
        Assert.Equal(new[] { "first", "email" }, data.ExceptFrom(new Collection(new[] { "last" })).All().Keys);
        Assert.Equal(data.All(), data.ExceptFrom(data.Collect()).All());
    }

    [Fact]
    public void OnlyStopsAfterTheFirstOccurrenceOfEachRequestedKeyWhileExceptCollects()
    {
        var visits = new List<object?>();
        var rows = LazyCollection.Range(1, 5).KeyBy(value => (int)value! < 3 ? "a" : "b").TapEach(visits.Add);
        var selected = rows.Only("b", "a", "a");
        Assert.Equal(new Dictionary<string, object?> { ["a"] = 1, ["b"] = 3 }, selected.All());
        Assert.Equal(new object?[] { 1, 2, 3 }, visits);
        visits.Clear();
        Assert.Equal(selected.All(), new Dictionary<string, object?> { ["a"] = 1, ["b"] = 3 });
        visits.Clear();
        Assert.Equal(5, rows.Except("a").First());
        Assert.Equal(new object?[] { 1, 2, 3, 4, 5 }, visits);
    }

    [Fact]
    public void SearchReturnsTheFirstMatchingKeyAndStopsAtThatEntry()
    {
        var rows = LazyCollection.Make(new Collection(new object[] { 1, 2, 3, 4, 5, 2, 5 }).Put("foo", "bar"));
        var visits = new List<object?>();
        Assert.Equal("1", rows.TapEach(visits.Add).Search("2"));
        Assert.Equal(new object?[] { 1, 2 }, visits);
        Assert.Equal("1", rows.Search(2));
        Assert.Equal("foo", rows.Search("bar"));
        Assert.Equal("4", rows.SearchBy(value => value is int n && n > 4));
        Assert.Equal("foo", rows.SearchBy((value, key) => value is string && key == "foo"));
        Assert.Null(rows.Search(6));
        Assert.Null(rows.Search("foo"));
        Assert.Null(rows.SearchBy(_ => false));
    }

    [Fact]
    public void StrictSearchDistinguishesFalseZeroNumbersStringsAndArrays()
    {
        var rows = LazyCollection.Make(new object[] { false, 0, 1, Array.Empty<int>(), "" });
        Assert.Null(rows.Search("false", true));
        Assert.Null(rows.Search("1", true));
        Assert.Equal("0", rows.Search(false, true));
        Assert.Equal("1", rows.Search(0, true));
        Assert.Equal("2", rows.Search(1, true));
        Assert.Equal("3", rows.Search(Array.Empty<int>(), true));
        Assert.Equal("4", rows.Search("", true));
    }

    [Fact]
    public void ExtremaCompareFieldsAndCallbacksAcrossObjectsAndDictionaries()
    {
        var rows = LazyCollection.Make(new object?[] { new { foo = 10 },
            new Dictionary<string, object?> { ["foo"] = 20 }, new { foo = (int?)null } });
        Assert.Equal(10, rows.Min("foo"));
        Assert.Equal(20, rows.Max("foo"));
        Assert.Equal(10, rows.Min(row => new Fluent(row!).Get("foo")));
        Assert.Equal(20, rows.Max(row => new Fluent(row!).Get("foo")));
        Assert.Null(rows.Min("missing"));
        Assert.Null(rows.Max("missing"));
    }

    [Fact]
    public void ExtremaReadEveryEntryIncludingRepeatedKeysAndIgnoreNullValues()
    {
        var values = LazyCollection.Make(new object?[] { 1, null, 5, 0, 4 }).KeyBy(_ => "same");
        Assert.Equal(0, values.Min());
        Assert.Equal(5, values.Max());
        Assert.Null(LazyCollection.Make().Min());
        Assert.Null(LazyCollection.Make().Max());
    }

    [Fact]
    public void SumUsesValuesFieldsOrCallbacksAndCountsRepeatedSourceKeys()
    {
        var rows = LazyCollection.Make(new[] { new { foo = 50 }, new { foo = 50 } }).KeyBy(_ => "same");
        Assert.Equal(100L, rows.Sum("foo"));
        Assert.Equal(100L, rows.Sum(row => new Fluent(row!).Get("foo")));
        Assert.Equal(15L, LazyCollection.Range(1, 5).Sum());
        Assert.Equal(0L, LazyCollection.Make().Sum("foo"));
    }

    [Fact]
    public void AverageIgnoresNullsAndPreservesIntegralOrFractionalResults()
    {
        var rows = LazyCollection.Make(new object?[] { 10, 20, null }).Map(value => new { foo = value });
        Assert.Equal(15L, rows.Average("foo"));
        Assert.Equal(15L, rows.Average(row => new Fluent(row!).Get("foo")));
        Assert.Equal(3L, LazyCollection.Range(1, 5).Average());
        Assert.Null(LazyCollection.Make().Average());
        Assert.Equal(3L, LazyCollection.Make(new[] { "4", "2" }).Average());
        Assert.Equal(1.5, LazyCollection.Range(1, 2).KeyBy(_ => "same").Average());
        Assert.Equal(0L, LazyCollection.Make(new[] { 0 }).Average());
    }

    [Fact]
    public void MedianReturnsTheMiddleValueOrAverageOfTheMiddlePair()
    {
        Assert.Equal(2L, LazyCollection.Make(new[] { 1, 2, 2, 4 }).Median());
        var rows = LazyCollection.Make(new object?[] { null, 4, 1, 2 }).Map(value => new { foo = value });
        Assert.Equal(2, rows.Median("foo"));
        Assert.Equal(1.5, LazyCollection.Make(new[] { 1, 1, 2, 4 }).Map(value => new { foo = value }).Median("foo"));
        Assert.Null(rows.Median("missing"));
        Assert.Null(LazyCollection.Make().Median());
    }

    [Fact]
    public void ModeKeepsTiesInOrderAndPreservesFractionalValues()
    {
        Assert.Equal(new object?[] { 1L, 2L }, LazyCollection.Make(new[] { 1, 2, 2, 1 }).Mode());
        Assert.Equal(new object?[] { 3L }, LazyCollection.Make(new object?[] { null, 3 }).Mode());
        Assert.Null(LazyCollection.Make(new object?[] { null, null }).Mode());
        Assert.Equal(new object?[] { 1.5 }, LazyCollection.Make(new[] { 1.5, 1.5, 2.5 }).Mode());
        var rows = LazyCollection.Make(new[] { 0.5, 0.7, 0.7 }).Map(value => new { foo = value });
        Assert.Equal(new object?[] { 0.7 }, rows.Mode("foo"));
        Assert.Null(rows.Mode("missing"));
    }

    [Fact]
    public void MedianAndModeUseTheLastValueOfEachRepeatedSourceKey()
    {
        var rows = LazyCollection.Range(1, 3).KeyBy(_ => "same");
        Assert.Equal(3, rows.Median());
        Assert.Equal(new object?[] { 3L }, rows.Mode());
    }

    [Fact]
    public void ReduceAndReduceIntoPassOriginalKeysAndEveryOccurrence()
    {
        var rows = LazyCollection.Range(1, 3);
        Assert.Equal(6, rows.KeyBy(_ => "same").Reduce((carry, value, _) => (int)(carry ?? 0) + (int)value!));
        Assert.Equal(6, rows.ReduceInto(0, (ref int sum, object? value, string _) => sum += (int)value!));
        var named = LazyCollection.Make(new Dictionary<string, object?> { ["foo"] = "bar", ["baz"] = "qux" });
        Assert.Equal("foobarbazqux", named.Reduce((carry, value, key) => carry + key + value, ""));
        Assert.Equal("foobarbazqux", named.ReduceInto("", (ref string text, object? value, string key) => text += key + value));
        var evens = LazyCollection.Range(1, 5).ReduceInto(new List<int>(), (ref List<int> result, object? value, string _) =>
        {
            if ((int)value! % 2 == 0) result.Add((int)value!);
        });
        Assert.Equal(new[] { 2, 4 }, evens);
        Assert.Equal(42, LazyCollection.Make().Reduce((_, _, _) => throw new InvalidOperationException(), 42));
    }

    [Fact]
    public void ReduceSpreadCarriesMultipleAccumulatorsAndRejectsNullResults()
    {
        var rows = LazyCollection.Range(-1, 5);
        var result = rows.ReduceSpread((carry, value, _) => new object?[] {
            (int)carry[0]! + (int)value!, Math.Max((int)carry[1]!, (int)value!), Math.Min((int)carry[2]!, (int)value!)
        }, 0, int.MinValue, int.MaxValue);
        Assert.Equal(new object?[] { 14, 5, -1 }, result);
        Assert.Throws<InvalidOperationException>(() => rows.ReduceSpread((_, _, _) => null!));
    }

    [Fact]
    public void EveryChecksFieldsComparisonsAndPredicatesIncludingEmptySources()
    {
        var empty = LazyCollection.Make();
        Assert.True(empty.Every("key", "value"));
        Assert.True(empty.Every(_ => false));
        var ages = LazyCollection.Make(new[] { 18, 20, 20 }).Map(value => new { age = value });
        Assert.False(ages.Every("age", 18));
        Assert.True(ages.Every("age", ">=", 18));
        Assert.True(ages.Every(row => (int)new Fluent(row!).Get("age")! >= 18));
        Assert.False(ages.Every(row => (int)new Fluent(row!).Get("age")! >= 20));
        Assert.True(LazyCollection.Make(new object?[2]).Every(value => value is null));
        Assert.True(LazyCollection.Make(new[] { true, true }).Map(active => new { active }).Every("active"));
        Assert.False(LazyCollection.Make(new[] { true, true, false }).Map(active => new { active }).Every("active"));
    }

    [Fact]
    public void EveryStopsAtTheFirstFailingKey()
    {
        var visits = new List<object?>();
        var rows = LazyCollection.Range(1, 5).TapEach(visits.Add);
        Assert.False(rows.Every((_, key) => key != "2"));
        Assert.Equal(new object?[] { 1, 2, 3 }, visits);
    }

    [Fact]
    public void PartitionPreservesKeysAndSupportsFieldsComparisonsAndCallbacks()
    {
        var rows = LazyCollection.Make(new Dictionary<string, object?> {
            ["a"] = new { free = true, age = 17, name = "Tim" }, ["b"] = new { free = false, age = 62, name = "Agatha" },
            ["c"] = new { free = true, age = 33, name = "Kristina" }, ["d"] = new { free = false, age = 41, name = "Tim" }
        });
        var (free, premium) = rows.Partition("free");
        Assert.Equal(new[] { "a", "c" }, free.All().Keys);
        Assert.Equal(new[] { "b", "d" }, premium.All().Keys);
        Assert.Equal(new[] { "a", "d" }, rows.Partition("name", "Tim").Matching.All().Keys);
        Assert.Equal(new[] { "b", "c", "d" }, rows.Partition("age", ">=", 18).Matching.All().Keys);
        Assert.Equal(new[] { "b", "c", "d" }, rows.Partition((_, key) => key == "a").Remaining.All().Keys);
        var halves = LazyCollection.Range(1, 10).Partition(value => (int)value! <= 5);
        Assert.Equal(LazyCollection.Range(1, 5).All().Values, halves.Matching.All().Values);
        Assert.Equal(LazyCollection.Range(6, 10).All().Values, halves.Remaining.All().Values);
        var empty = LazyCollection.Make().Partition(_ => true);
        Assert.Empty(empty.Matching);
        Assert.Empty(empty.Remaining);
    }

    [Fact]
    public void PartitionConsumesTheSourceOnceAndResolvesDuplicateKeysInEachGroup()
    {
        var visits = new List<object?>();
        var rows = LazyCollection.Range(1, 3).KeyBy(_ => "same").TapEach(visits.Add);
        var (odd, even) = rows.Partition(value => (int)value! % 2 == 1);
        Assert.Equal(new object?[] { 1, 2, 3 }, visits);
        Assert.Equal(3, odd.Get("same"));
        Assert.Equal(2, even.Get("same"));
        Assert.Equal(3, visits.Count);
    }

    [Fact]
    public void MappedGroupsReturnArraysOrLazyCollectionsInFirstSeenOrder()
    {
        var rows = LazyCollection.Make(new[] { "A", "B", "C", "B" });
        static (string, object?) Select(object? name, string key) => ((string)name!, int.Parse(key) + 1);
        var arrays = rows.MapToDictionary(Select).All();
        Assert.Equal(new[] { "A", "B", "C" }, arrays.Keys);
        Assert.Equal(new object?[] { 1 }, Assert.IsType<object?[]>(arrays["A"]));
        Assert.Equal(new object?[] { 2, 4 }, Assert.IsType<object?[]>(arrays["B"]));
        Assert.Equal(new object?[] { 3 }, Assert.IsType<object?[]>(arrays["C"]));
        var groups = rows.MapToGroups(Select).All();
        foreach (var (key, values) in arrays)
            Assert.Equal((object?[])values!, Assert.IsType<LazyCollection>(groups[key]).All().Values);
    }

    [Fact]
    public void MappedGroupsKeepNumericKeysAndReadTheSourceOnEnumeration()
    {
        var visits = new List<object?>();
        var rows = LazyCollection.Make(new[] { 1, 2, 3, 2, 1 });
        var groups = rows.TapEach(visits.Add).MapToGroups((value, key) => (value!.ToString()!, key));
        Assert.Empty(visits);
        var all = groups.All();
        Assert.Equal(new object?[] { 1, 2, 3, 2, 1 }, visits);
        Assert.Equal(new[] { "1", "2", "3" }, all.Keys);
        Assert.Equal(new object?[] { "0", "4" }, Assert.IsType<LazyCollection>(all["1"]).All().Values);
        Assert.Equal(new object?[] { "1", "3" }, Assert.IsType<LazyCollection>(all["2"]).All().Values);
        Assert.Equal(new object?[] { "2" }, Assert.IsType<LazyCollection>(all["3"]).All().Values);
        Assert.Equal(visits, rows.All().Values);
    }

    [Fact]
    public void GroupByBuildsOrderedGroupsAndOptionallyPreservesSourceKeys()
    {
        var rows = LazyCollection.Make(new Dictionary<string, object?> {
            ["10"] = new { rating = 1, url = "1" }, ["20"] = new { rating = 1, url = "1" },
            ["30"] = new { rating = 2, url = "2" }
        });
        var visited = new List<string>();
        var groups = rows.TapEach((_, key) => visited.Add(key)).GroupBy("rating", preserveKeys: true);
        Assert.Empty(visited);
        Assert.Equal(new[] { "10", "20" }, Assert.IsType<Collection>(groups.First()).All().Keys);
        Assert.Equal(new[] { "10", "20", "30" }, visited);
        Assert.Equal(new[] { "0", "1" }, Assert.IsType<Collection>(rows.GroupBy("url").First()).All().Keys);
        Assert.Equal(rows.Collect().GroupBy("rating", true).ToJson(), groups.Collect().ToJson());
    }

    [Fact]
    public void GroupBySupportsMultipleMembershipsNestedFieldsAndEnumKeys()
    {
        var rows = LazyCollection.Make(new[] {
            new { staff = Staff.Joe, roles = new[] { "author", "reviewer" } },
            new { staff = Staff.Joe, roles = new[] { "reviewer" } }
        });
        var nested = Assert.IsType<Collection>(rows.GroupByMany(new[] { "staff", "roles" }, true).Get("1"));
        Assert.Equal(new[] { "0" }, Assert.IsType<Collection>(nested.Get("author")).All().Keys);
        Assert.Equal(new[] { "0", "1" }, Assert.IsType<Collection>(nested.Get("reviewer")).All().Keys);
        Assert.Equal(new[] { "group-0", "group-1" }, rows.GroupByValue((_, key) => $"group-{key}").All().Keys);
    }

    [Fact]
    public void DuplicatesRetainLaterKeysAndRespectStrictComparison()
    {
        var rows = LazyCollection.Make(new object?[] { 1, 2, 1, "laravel", null, "laravel", "php", null });
        var expected = new Dictionary<string, object?> { ["2"] = 1, ["5"] = "laravel", ["7"] = null };
        Assert.Equal(expected, rows.Duplicates().All());
        Assert.Equal(expected, rows.Duplicates(strict: true).All());
        var mixed = LazyCollection.Make(new object?[] { 2, "2", Array.Empty<int>(), null });
        Assert.Equal(new Dictionary<string, object?> { ["1"] = "2", ["3"] = null }, mixed.Duplicates().All());
        Assert.Empty(mixed.Duplicates(strict: true));
        var same = LazyCollection.Make(new[] { "laravel" });
        var objects = LazyCollection.Make(new object?[] { LazyCollection.Make(new[] { "laravel" }), same, same, "2", "2" });
        Assert.Equal(new Dictionary<string, object?> { ["2"] = same, ["4"] = "2" }, objects.Duplicates(strict: true).All());
    }

    [Fact]
    public void DuplicatesCollectsTheSourceBeforeReturningRepeatedSelectedValues()
    {
        var visits = new List<object?>();
        var rows = LazyCollection.Make(new[] { "vue", "laravel", "laravel", "php" })
            .TapEach(visits.Add).Map(value => new { framework = value });
        var duplicates = rows.Duplicates("framework");
        Assert.Empty(visits);
        Assert.Equal(new Dictionary<string, object?> { ["2"] = "laravel" }, duplicates.Take(1).All());
        Assert.Equal(4, visits.Count);
        Assert.Equal(duplicates.All(), rows.Duplicates(row => new Fluent(row!).Get("framework")).All());
        Assert.Empty(rows.KeyBy(_ => "same").Duplicates("framework"));
    }

    [Fact]
    public void CountByCountsValuesAndFieldsInOrderOfFirstAppearance()
    {
        var words = LazyCollection.Make(new[] { "foo", "foo", "foo", "bar", "bar", "foobar" });
        Assert.Equal(new Dictionary<string, object?> { ["foo"] = 3, ["bar"] = 2, ["foobar"] = 1 }, words.CountBy().All());
        Assert.Equal(new Dictionary<string, object?> { ["1"] = 2, ["0"] = 3 },
            LazyCollection.Make(new[] { true, true, false, false, false }).CountBy().All());
        Assert.Equal(new Dictionary<string, object?> { ["1"] = 3, ["5"] = 3 },
            LazyCollection.Make(new[] { 1, 5, 1, 5, 5, 1 }).CountBy().All());
        var rows = LazyCollection.Make(new[] { "a", "a", "a", "a", "b", "b", "b" }).Map(value => new { key = value });
        Assert.Equal(new Dictionary<string, object?> { ["a"] = 4, ["b"] = 3 }, rows.CountBy("key").All());
        var staff = LazyCollection.Make(new[] { Staff.Taylor, Staff.Joe, Staff.Joe });
        Assert.Equal(new Dictionary<string, object?> { ["0"] = 1, ["1"] = 2 }, staff.CountBy().All());
        Assert.Equal(staff.CountBy().All(), staff.Map(value => new { status = value }).CountBy("status").All());
    }

    [Fact]
    public void CountByIncludesRepeatedSourceKeysAndRecountsOnEnumeration()
    {
        var visits = new List<object?>();
        var rows = LazyCollection.Range(1, 3).KeyBy(_ => "same").TapEach(visits.Add);
        var counts = rows.CountBy((_, key) => key);
        Assert.Empty(visits);
        Assert.Equal(3, counts.First());
        Assert.Equal(new object?[] { 1, 2, 3 }, visits);
        Assert.Equal(3, counts.Get("same"));
        Assert.Equal(6, visits.Count);
    }

    [Fact]
    public void MapWithKeysAcceptsMultipleEntriesAndPassesTheOriginalKey()
    {
        var rows = LazyCollection.Make(new Dictionary<string, object?> { ["3"] = "A", ["5"] = "B", ["4"] = "C" });
        var mapped = rows.MapWithKeys((value, key) => new Dictionary<string, object?> { [key] = value, [(string)value!] = key });
        Assert.Equal(new[] { "3", "A", "5", "B", "4", "C" }, mapped.All().Keys);
        Assert.Equal(new object?[] { "A", "3", "B", "5", "C", "4" }, mapped.All().Values);
        var types = LazyCollection.Make(new[] { new { name = "Blastoise", type = "Water" }, new { name = "Charmander", type = "Fire" },
            new { name = "Dragonair", type = "Dragon" } }).MapWithKeys(row =>
            new Dictionary<string, object?> { [(string)new Fluent(row!).Get("name")!] = new Fluent(row!).Get("type") });
        Assert.Equal(new Dictionary<string, object?> { ["Blastoise"] = "Water", ["Charmander"] = "Fire", ["Dragonair"] = "Dragon" }, types.All());
    }

    [Fact]
    public void MapWithKeysCanStopInsideASelectorAndKeepsDuplicateKeysDuringIteration()
    {
        var visits = new List<object?>();
        var rows = LazyCollection.Range(1, 3).TapEach(visits.Add).MapWithKeys(value => new Dictionary<string, object?> {
            ["same"] = value, ["other"] = value
        });
        Assert.Equal(1, rows.First());
        Assert.Equal(new object?[] { 1 }, visits);
        Assert.Equal(new[] { "same", "other", "same", "other", "same", "other" }, rows.Select(pair => pair.Key));
        Assert.Equal(new Dictionary<string, object?> { ["same"] = 3, ["other"] = 3 }, rows.All());
    }

    [Fact]
    public void FlatMapStreamsOneLevelOfSelectedValues()
    {
        var people = LazyCollection.Make(new[] { new { hobbies = new[] { "programming", "basketball" } },
            new { hobbies = new[] { "music", "powerlifting" } } });
        Assert.Equal(new object?[] { "programming", "basketball", "music", "powerlifting" },
            people.FlatMap(person => new Fluent(person!).Get("hobbies")).All().Values);
    }

    [Fact]
    public void PluckReadsFieldsFromObjectsAndMapsAndCanSelectKeys()
    {
        var rows = LazyCollection.Make(new object[] { new { name = "taylor", email = "foo" },
            new Dictionary<string, object?> { ["name"] = "dayle", ["email"] = "bar" } });
        Assert.Equal(new Dictionary<string, object?> { ["taylor"] = "foo", ["dayle"] = "bar" }, rows.Pluck("email", "name").All());
        Assert.Equal(new object?[] { "foo", "bar" }, rows.Pluck("email").All().Values);
        var users = LazyCollection.Make(new[] { new { name = "amir", skill = new { backend = "php/python" } },
            new { name = "taylor", skill = new { backend = "php/asp/java" } } });
        Assert.Equal(new object?[] { "php/python", "php/asp/java" }, users.Pluck("skill.backend").All().Values);
        Assert.Equal(new object?[] { "amir (verified)", "taylor (verified)" },
            users.PluckBy(row => $"{new Fluent(row!).Get("name")} (verified)").All().Values);
        Assert.Equal(users.Pluck("name", "skill.backend").All(), users.PluckBy("name", row => new Fluent(row!).Get("skill.backend")).All());
    }

    [Fact]
    public void PluckStreamsDuplicateKeysUntilMaterialized()
    {
        var rows = LazyCollection.Make(new[] { new { brand = "Tesla", color = "red" }, new { brand = "Pagani", color = "white" },
            new { brand = "Tesla", color = "black" }, new { brand = "Pagani", color = "orange" } });
        var visited = new List<string>();
        var colors = rows.TapEach((_, key) => visited.Add(key)).Pluck("color", "brand");
        Assert.Equal("red", colors.First());
        Assert.Equal(new[] { "0" }, visited);
        Assert.Equal(new[] { "Tesla", "Pagani", "Tesla", "Pagani" }, colors.Select(pair => pair.Key));
        Assert.Equal(new Dictionary<string, object?> { ["Tesla"] = "black", ["Pagani"] = "orange" }, colors.All());
    }

    [Fact]
    public void KeyByUsesAttributesCallbacksEnumsAndCollectionKeys()
    {
        var users = new[] { new { rating = 1, name = (string?)"Taylor", status = Staff.Taylor },
            new { rating = 2, name = (string?)null, status = Staff.Joe } };
        var rows = LazyCollection.Make(users);
        Assert.Equal(users, rows.KeyBy("rating").All().Values.Cast<object>());
        Assert.Equal(new[] { "1", "2" }, rows.KeyBy("rating").All().Keys);
        Assert.Equal(new[] { "2", "4" }, rows.KeyBy(row => (int)new Fluent(row!).Get("rating")! * 2).All().Keys);
        Assert.Equal(new[] { "Taylor", "" }, rows.KeyBy("name").All().Keys);
        Assert.Equal(new[] { "0", "1" }, rows.KeyBy("status").All().Keys);
        Assert.Equal(new[] { "0-Taylor", "1-" }, rows.KeyBy((row, key) => $"{key}-{new Fluent(row!).Get("name")}").All().Keys);
        Assert.Equal(new[] { "[0,\"Taylor\"]", "[1,null]" }, rows.KeyBy((row, key) =>
            LazyCollection.Make(new object?[] { int.Parse(key), new Fluent(row!).Get("name") })).All().Keys);
    }

    [Fact]
    public void KeyByStreamsCollisionsAndAllKeepsTheLastValue()
    {
        var visits = new List<object?>();
        var rows = LazyCollection.Range(1, 3).TapEach(visits.Add).KeyBy(_ => "same");
        Assert.Equal(new[] { "same", "same" }, rows.Take(2).Select(pair => pair.Key));
        Assert.Equal(new object?[] { 1, 2 }, visits);
        Assert.Equal(3, rows.All()["same"]);
    }

    [Fact]
    public void NullFiltersCheckTheFieldWithoutDiscardingFalseOrEmptyStrings()
    {
        var rows = LazyCollection.Make(new object?[] { "Taylor", null, "Bert", false, "" }).Map(name => new { name });
        Assert.Equal(new[] { "1" }, rows.WhereNull("name").All().Keys);
        Assert.Equal(new[] { "0", "2", "3", "4" }, rows.WhereNotNull("name").All().Keys);
        Assert.Empty(rows.WhereNull());
        Assert.Equal(rows.All(), rows.WhereNotNull().All());
        Assert.Equal(rows.All(), rows.WhereNull("missing").All());
    }

    [Fact]
    public void NullFiltersWithoutAPathCheckTheValueAndPreserveKeys()
    {
        var visits = new List<object?>();
        var rows = LazyCollection.Make(new object?[] { 1, null, 3, "null", false, true });
        var matches = rows.TapEach(visits.Add).WhereNull();
        Assert.Empty(visits);
        Assert.Equal(new Dictionary<string, object?> { ["1"] = null }, matches.Take(1).All());
        Assert.Equal(new object?[] { 1, null }, visits);
        Assert.Equal(new Dictionary<string, object?> { ["0"] = 1, ["2"] = 3, ["3"] = "null", ["4"] = false, ["5"] = true },
            rows.WhereNotNull().All());
    }

    [Fact]
    public void RangeFiltersIncludeBothEndpointsAndCompareNumericStrings()
    {
        var rows = LazyCollection.Make(new object[] { 1, 2, 3, "3", 4 }).Map(value => new { v = value });
        Assert.Equal(new[] { "0" }, rows.WhereNotBetween("v", new[] { 2, 4 }).All().Keys);
        Assert.Equal(new[] { "1", "2", "3", "4" }, rows.WhereNotBetween("v", new[] { -1, 1 }).All().Keys);
        Assert.Equal(new[] { "0", "1", "4" }, rows.WhereNotBetween("v", new[] { 3, 3 }).All().Keys);
        var bounds = new Collection(new[] { 2, 3 });
        Assert.Equal(new[] { "0", "4" }, rows.WhereNotBetween("v", bounds).All().Keys);
        Assert.Equal(new[] { "1", "2", "3" }, rows.WhereBetween("v", bounds).All().Keys);
    }

    [Fact]
    public void RangeFiltersCaptureFirstAndLastBoundsAndDeferSourceReads()
    {
        var visits = new List<object?>();
        var bounds = new Collection(new[] { 2, 99, 3 });
        var rows = LazyCollection.Range(1, 5).TapEach(visits.Add).WhereBetween(null, bounds);
        bounds.Put("0", 5);
        Assert.Empty(visits);
        Assert.Equal(2, rows.First());
        Assert.Equal(new object?[] { 1, 2 }, visits);
    }

    [Fact]
    public void MembershipFiltersComposeAndPreserveKeysUnderLooseAndStrictComparison()
    {
        var rows = LazyCollection.Make(new object[] { 1, 2, 3, "3", 4 }).Map(value => new { v = value });
        var candidates = new[] { 1, 3 };
        Assert.Equal(new[] { "0", "2", "3" }, rows.WhereIn("v", candidates).All().Keys);
        Assert.Equal(new[] { "0", "2" }, rows.WhereIn("v", candidates, strict: true).All().Keys);
        Assert.Equal(new[] { "1", "4" }, rows.WhereNotIn("v", candidates).All().Keys);
        Assert.Equal(new[] { "1", "3", "4" }, rows.WhereNotIn("v", candidates, strict: true).All().Keys);
        Assert.Empty(rows.WhereIn("v", new[] { 2 }).WhereIn("v", candidates));
        Assert.Equal("0", Assert.Single(rows.WhereIn("v", new[] { 1 }).WhereIn("v", candidates)).Key);
        Assert.Equal("4", Assert.Single(rows.WhereNotIn("v", new[] { 2 }).WhereNotIn("v", candidates)).Key);
    }

    [Fact]
    public void MembershipSnapshotsCandidatesAndReadsRowsOnDemand()
    {
        var candidates = new Collection(new[] { 2 });
        var visits = new List<object?>();
        var rows = LazyCollection.Range(1, 5).TapEach(visits.Add).WhereIn(null, candidates);
        candidates.Put("0", 4);
        Assert.Empty(visits);
        Assert.Equal(2, rows.First());
        Assert.Equal(new object?[] { 1, 2 }, visits);
    }

    private enum Staff { Taylor, Joe, James }

    [Fact]
    public void FirstWhereFindsFieldsAndStopsAtTheFirstMatchingRow()
    {
        var book = new { material = "paper", type = "book" };
        var gasket = new { material = "rubber", type = "gasket" };
        var rows = LazyCollection.Make(new[] { book, gasket });
        Assert.Same(book, rows.FirstWhere("material", "paper"));
        Assert.Same(gasket, rows.FirstWhere("material", "rubber"));
        Assert.Null(rows.FirstWhere("material", "nonexistent"));
        Assert.Null(rows.FirstWhere("nonexistent", "key"));
        Assert.Same(book, rows.FirstWhere(value => ReferenceEquals(value, book) ? true : throw new InvalidOperationException()));
        Assert.Same(gasket, rows.FirstWhere((_, key) => key == "1"));
        Assert.Null(rows.FirstWhere(_ => false));
    }

    [Fact]
    public void WhereFieldStreamsComparisonsAndFirstWhereRecognizesEnumValues()
    {
        var staff = new[] { new { id = 1, name = Staff.Taylor }, new { id = 2, name = Staff.Joe },
            new { id = 3, name = Staff.James } };
        var visited = new List<string>();
        var rows = LazyCollection.Make(staff).TapEach((_, key) => visited.Add(key));
        var selected = rows.WhereField("id", ">", 1);
        Assert.Empty(visited);
        Assert.Equal(new[] { "1" }, selected.Take(1).All().Keys);
        Assert.Equal(new[] { "0", "1" }, visited);
        Assert.Same(staff[0], rows.FirstWhere("name", Staff.Taylor));
        Assert.Same(staff[1], rows.FirstWhere("name", Staff.Joe));
        Assert.Same(staff[2], rows.FirstWhere("name", Staff.James));
        Assert.Same(staff[0], rows.FirstWhere("id"));
    }

    [Fact]
    public void RequiredLookupsAcceptFieldComparisonsAndCallbacks()
    {
        var foo = new { name = "foo" };
        var users = LazyCollection.Make(new[] { foo, new { name = "bar" } });
        Assert.Equal(foo, users.Sole("name", "foo"));
        Assert.Equal(foo, users.Sole("name", "=", "foo"));
        Assert.Equal(foo, users.FirstOrFail("name", "foo"));
        Assert.Equal(foo, users.FirstOrFail("name", "=", "foo"));
        var rows = LazyCollection.Make(new[] { "foo", "bar", "baz" });
        Assert.Equal("bar", rows.Sole(value => Equals(value, "bar")));
        Assert.Equal("bar", rows.FirstOrFail(value => Equals(value, "bar")));
        Assert.Throws<KeyNotFoundException>(() => rows.Sole(_ => false));
        Assert.Throws<KeyNotFoundException>(() => rows.FirstOrFail(_ => false));
        Assert.Throws<KeyNotFoundException>(() => LazyCollection.Make().Sole());
        Assert.Throws<KeyNotFoundException>(() => LazyCollection.Make().FirstOrFail());
        Assert.Null(LazyCollection.Make(new object?[] { null }).FirstOrFail());
    }

    [Fact]
    public void RequiredLookupsReadOnlyEnoughEntriesToDecide()
    {
        var visited = new List<object?>();
        var rows = LazyCollection.Make(new[] { "foo", "bar", "bar", "baz" }).TapEach(visited.Add);
        Assert.Equal("bar", rows.FirstOrFail(value => Equals(value, "bar")));
        Assert.Equal(new object?[] { "foo", "bar" }, visited);
        visited.Clear();
        Assert.Throws<MultipleItemsFoundException>(() => rows.Sole(value => Equals(value, "bar")));
        Assert.Equal(new object?[] { "foo", "bar", "bar" }, visited);
        var sameKey = LazyCollection.FromFactory(() => new[] {
            KeyValuePair.Create<string, object?>("a", 1), KeyValuePair.Create<string, object?>("a", 2)
        });
        Assert.Equal(2, sameKey.Sole());
    }

    [Fact]
    public void FirstStopsAtTheMatchAndDefaultsOnlyWhenMissing()
    {
        var visited = new List<object?>();
        var rows = LazyCollection.Make(new[] { "foo", "bar", "baz" }).TapEach(visited.Add);
        Assert.Equal("foo", rows.First());
        visited.Clear();
        Assert.Equal("bar", rows.First(value => Equals(value, "bar")));
        Assert.Equal(new object?[] { "foo", "bar" }, visited);
        Assert.Equal("default", rows.First((_, key) => key == "3", "default"));
        Assert.Equal("default", LazyCollection.Make().First(fallback: "default"));
        Assert.Equal("foo", rows.First(fallback: "default"));
        Assert.Null(LazyCollection.Make(new object?[] { null }).FirstOrElse(() => throw new InvalidOperationException()));
    }

    [Fact]
    public void LastEvaluatesInSourceOrderAndReturnsTheLastMatchingValue()
    {
        var rows = LazyCollection.Make(new[] { 100, 200, 300 });
        var keys = new List<string>();
        Assert.Equal(300, rows.Last());
        Assert.Equal(200, rows.Last((_, key) => { keys.Add(key); return key != "2"; }));
        Assert.Equal(new[] { "0", "1", "2" }, keys);
        Assert.Equal(200, rows.Last(value => (int)value! < 250));
        Assert.Null(rows.Last(value => (int)value! > 300));
        Assert.Equal("default", rows.Last(_ => false, "default"));
        Assert.Equal("default", LazyCollection.Make().Last(fallback: "default"));
        Assert.Null(LazyCollection.Make().Last());
        Assert.Null(LazyCollection.Make(new object?[] { 1, null }).LastOrElse(() => throw new InvalidOperationException()));
    }

    [Fact]
    public void GetReturnsTheFirstMatchingValueAndOnlyDefaultsWhenAbsent()
    {
        var rows = LazyCollection.Make(new Dictionary<string, object?> { ["name"] = "taylor", ["framework"] = "laravel", ["email"] = null });
        Assert.Equal("taylor", rows.Get("name"));
        Assert.Equal(34, rows.Get("age", 34));
        Assert.Equal("taylor@example.com", rows.GetOrElse("missing", () => "taylor@example.com"));
        Assert.Null(rows.GetOrElse("email", () => throw new InvalidOperationException()));
        var unopened = LazyCollection.FromFactory(() => throw new InvalidOperationException());
        Assert.Null(unopened.Get(null, 34));
        Assert.Null(unopened.GetOrElse(null, () => throw new InvalidOperationException()));
    }

    [Fact]
    public void GetUsesLooseKeyComparisonAndStopsAtTheFirstDuplicate()
    {
        var visited = new List<object?>();
        var rows = LazyCollection.FromFactory(() => new[] { KeyValuePair.Create<string, object?>("a", "skip"),
            KeyValuePair.Create<string, object?>("01", "first"), KeyValuePair.Create<string, object?>("1", "second")
        }).TapEach(visited.Add);
        Assert.Equal("first", rows.Get("1"));
        Assert.Equal(new object?[] { "skip", "first" }, visited);
    }

    [Theory]
    [InlineData(4, 0, "ae")]
    [InlineData(4, 1, "bf")]
    [InlineData(4, 2, "c")]
    [InlineData(4, 3, "d")]
    [InlineData(2, 2, "ce")]
    [InlineData(1, 2, "cdef")]
    [InlineData(1, -2, "ef")]
    [InlineData(2, -4, "ce")]
    [InlineData(4, -2, "e")]
    [InlineData(2, -2, "e")]
    public void NthSelectsPositionsFromTheOffsetAndReindexes(int step, int offset, string expected)
    {
        var rows = LazyCollection.Make(new Dictionary<string, object?> {
            ["6"] = "a", ["4"] = "b", ["7"] = "c", ["1"] = "d", ["5"] = "e", ["3"] = "f"
        });
        var result = rows.Nth(step, offset).All();
        Assert.Equal(expected.Select(letter => letter.ToString()), result.Values);
        Assert.Equal(Enumerable.Range(0, expected.Length).Select(index => index.ToString()), result.Keys);
    }

    [Fact]
    public void NthValidatesStepAndStreamsForwardSelections()
    {
        var visited = new List<object?>();
        var rows = LazyCollection.Range(1, 10).TapEach(visited.Add);
        Assert.Throws<ArgumentOutOfRangeException>(() => rows.Nth(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => rows.Nth(-1));
        Assert.Equal(new object?[] { 2, 5 }, rows.Nth(3, 1).Take(2).All().Values);
        Assert.Equal(new object?[] { 1, 2, 3, 4, 5 }, visited);
    }

    [Theory]
    [InlineData(0, 2, 1, 0)]
    [InlineData(1, 2, 1, 0)]
    [InlineData(2, 2, 1, 1)]
    [InlineData(3, 2, 1, 2)]
    [InlineData(1, 2, 3, 0)]
    [InlineData(2, 2, 3, 1)]
    [InlineData(3, 2, 3, 1)]
    [InlineData(4, 2, 3, 1)]
    [InlineData(5, 2, 3, 2)]
    [InlineData(2, 3, 1, 0)]
    [InlineData(3, 3, 1, 1)]
    [InlineData(4, 3, 1, 2)]
    [InlineData(2, 3, 2, 0)]
    [InlineData(3, 3, 2, 1)]
    [InlineData(4, 3, 2, 1)]
    [InlineData(5, 3, 2, 2)]
    [InlineData(6, 3, 2, 2)]
    public void SlidingEmitsCompleteKeyedWindows(int count, int size, int step, int expectedCount)
    {
        var rows = LazyCollection.Times(count);
        var windows = rows.Sliding(size, step).All();
        Assert.Equal(expectedCount, windows.Count);
        for (var i = 0; i < expectedCount; i++)
            Assert.Equal(rows.Slice(i * step, size).All(), Assert.IsType<LazyCollection>(windows[i.ToString()]).All());
    }

    [Fact]
    public void SlidingFillsByDistinctKeysAndStopsAsSoonAsRequestedWindowIsFull()
    {
        var visited = new List<object?>();
        var rows = LazyCollection.FromFactory(() => new[] { KeyValuePair.Create<string, object?>("x", 1),
            KeyValuePair.Create<string, object?>("x", 2), KeyValuePair.Create<string, object?>("y", 3),
            KeyValuePair.Create<string, object?>("z", 4) }).TapEach(visited.Add);
        var window = Assert.IsType<LazyCollection>(rows.Sliding().Take(1).All()["0"]);
        Assert.Equal(new Dictionary<string, object?> { ["x"] = 2, ["y"] = 3 }, window.All());
        Assert.Equal(new object?[] { 1, 2, 3 }, visited);
        Assert.Throws<ArgumentOutOfRangeException>(() => rows.Sliding(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => rows.Sliding(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => rows.Sliding(2, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => rows.Sliding(2, -1));
    }

    [Fact]
    public void ChunkWhileGroupsEqualNeighborsAndPreservesTheirKeys()
    {
        var rows = LazyCollection.Make(new Dictionary<string, object?> {
            ["a"] = "A", ["b"] = "A", ["c"] = "B", ["d"] = "B", ["e"] = "C", ["f"] = "C", ["g"] = "C"
        });
        var chunks = rows.ChunkWhile((value, _, group) => Equals(group.Last(), value)).All();
        Assert.Equal(3, chunks.Count);
        Assert.Equal(rows.Take(2).All(), Assert.IsType<LazyCollection>(chunks["0"]).All());
        Assert.Equal(rows.Slice(2, 2).All(), Assert.IsType<LazyCollection>(chunks["1"]).All());
        Assert.Equal(rows.Skip(4).All(), Assert.IsType<LazyCollection>(chunks["2"]).All());
    }

    [Fact]
    public void ChunkWhileGroupsConsecutiveIntegersAndReadsOnlyToTheBoundary()
    {
        var visited = new List<object?>();
        var rows = LazyCollection.Make(new[] { 1, 4, 9, 10, 11, 12, 15, 16, 19, 20, 21 }).TapEach(visited.Add);
        var chunks = rows.ChunkWhile((value, _, group) => (int)value! == (int)group.Last()! + 1);
        Assert.Empty(visited);
        var first = Assert.IsType<LazyCollection>(chunks.Take(1).All()["0"]);
        Assert.Equal(1, first.All()["0"]);
        Assert.Equal(new object?[] { 1, 4 }, visited);
        var groups = chunks.Select(pair => Assert.IsType<LazyCollection>(pair.Value).All()).ToArray();
        Assert.Equal(5, groups.Length);
        Assert.Equal(new object?[] { 1 }, groups[0].Values);
        Assert.Equal(new object?[] { 4 }, groups[1].Values);
        Assert.Equal(new object?[] { 9, 10, 11, 12 }, groups[2].Values);
        Assert.Equal(new object?[] { 15, 16 }, groups[3].Values);
        Assert.Equal(new object?[] { 19, 20, 21 }, groups[4].Values);
    }

    [Fact]
    public void ChunkYieldsLazyGroupsWithOriginalKeysAndAPartialFinalGroup()
    {
        var rows = LazyCollection.Range(1, 10);
        var chunks = rows.Chunk(3).All();
        Assert.Equal(4, chunks.Count);
        Assert.Equal(rows.Take(3).All(), Assert.IsType<LazyCollection>(chunks["0"]).All());
        Assert.Equal(new Dictionary<string, object?> { ["9"] = 10 }, Assert.IsType<LazyCollection>(chunks["3"]).All());
        Assert.Empty(rows.Chunk(0));
        Assert.Empty(rows.Chunk(-1));
    }

    [Fact]
    public void ChunkFillsByDistinctKeysUnlessReindexingAndStopsWhenFull()
    {
        var visited = new List<object?>();
        var rows = LazyCollection.FromFactory(() => new[] {
            KeyValuePair.Create<string, object?>("a", 1), KeyValuePair.Create<string, object?>("a", 2),
            KeyValuePair.Create<string, object?>("b", 3), KeyValuePair.Create<string, object?>("c", 4)
        }).TapEach(visited.Add);
        var first = Assert.IsType<LazyCollection>(rows.Chunk(2).Take(1).All()["0"]);
        Assert.Equal(new Dictionary<string, object?> { ["a"] = 2, ["b"] = 3 }, first.All());
        Assert.Equal(new object?[] { 1, 2, 3 }, visited);
        visited.Clear();
        var reindexed = Assert.IsType<LazyCollection>(rows.Chunk(2, preserveKeys: false).Take(1).All()["0"]);
        Assert.Equal(new Dictionary<string, object?> { ["0"] = 1, ["1"] = 2 }, reindexed.All());
        Assert.Equal(new object?[] { 1, 2 }, visited);
    }

    [Fact]
    public void SkipWhileAndUntilKeepTheFirstEntryAtTheBoundary()
    {
        var rows = LazyCollection.Make(new[] { 1, 1, 2, 2, 3, 3, 4, 4 });
        Assert.Equal(rows.All(), rows.SkipUntilValue(1).All());
        Assert.Equal(rows.Skip(4).All(), rows.SkipUntilValue(3).All());
        Assert.Empty(rows.SkipUntilValue(5));
        Assert.Equal(rows.Skip(2).All(), rows.SkipWhileValue(1).All());
        Assert.Equal(rows.All(), rows.SkipWhileValue(2).All());
        Assert.Equal(rows.All(), rows.SkipWhileValue(5).All());
        Assert.Equal(rows.Skip(4).All(), rows.SkipWhile(value => (int)value! < 3).All());
        Assert.Equal(rows.Skip(4).All(), rows.SkipUntil((_, key) => key == "4").All());
    }

    [Fact]
    public void TakeUntilAndWhileExcludeTheBoundaryAndStopReading()
    {
        var visits = new List<object?>();
        var rows = LazyCollection.Range(1, 4);
        var prefix = rows.TapEach(visits.Add).TakeUntilValue(3);
        Assert.Equal(rows.Take(2).All(), prefix.All());
        Assert.Equal(new object?[] { 1, 2, 3 }, visits);
        Assert.Equal(rows.Take(2).All(), rows.TakeUntil(item => (int)item! >= 3).All());
        Assert.Equal(rows.Take(2).All(), rows.TakeWhile((_, key) => key != "2").All());
        Assert.Equal(rows.All(), rows.TakeUntilValue(99).All());
        Assert.Equal(rows.All(), rows.TakeUntilValue("3").All());
        Assert.Empty(rows.TakeWhileValue(2));
        Assert.Empty(rows.TakeWhile(item => Equals(item, 99)));
        Assert.Equal(new object?[] { 1, 1 }, LazyCollection.Make(new[] { 1, 1, 2, 2, 3, 3 }).TakeWhileValue(1).All().Values);
    }

    [Theory]
    [InlineData(3, null, new[] { 4, 5, 6, 7, 8 })]
    [InlineData(-3, null, new[] { 6, 7, 8 })]
    [InlineData(3, 3, new[] { 4, 5, 6 })]
    [InlineData(3, -1, new[] { 4, 5, 6, 7 })]
    [InlineData(-5, 3, new[] { 4, 5, 6 })]
    [InlineData(-6, -2, new[] { 3, 4, 5, 6 })]
    public void SliceSupportsOffsetsAndLengthsFromEitherEnd(int offset, int? length, int[] expected)
    {
        var slice = LazyCollection.Range(1, 8).Slice(offset, length).All();
        Assert.Equal(expected.Cast<object?>(), slice.Values);
        Assert.Equal(expected.Select(value => (value - 1).ToString()), slice.Keys);
    }

    [Fact]
    public void ForwardSlicesStopAtTheirLengthAndNegativeSkipConsumesTheSource()
    {
        var visited = new List<object?>();
        var rows = LazyCollection.Range(1, 5).TapEach(visited.Add);
        var slice = rows.Slice(1, 2);
        Assert.Empty(visited);
        Assert.Equal(new object?[] { 2, 3 }, slice.All().Values);
        Assert.Equal(new object?[] { 1, 2, 3 }, visited);
        visited.Clear();
        Assert.Empty(rows.Skip(-1));
        Assert.Equal(new object?[] { 1, 2, 3, 4, 5 }, visited);
    }

    [Fact]
    public void KeysAndValuesReindexTheRequestedEntries()
    {
        var rows = LazyCollection.Make(new Dictionary<string, object?> { ["name"] = "taylor", ["framework"] = "laravel" });
        Assert.Equal(new object?[] { "name", "framework" }, rows.Keys().All().Values);
        Assert.Equal(new object?[] { "0", "1" }, rows.Values().Keys().All().Values);
        var visited = new List<object?>();
        var filtered = rows.TapEach(visited.Add).Filter(value => Equals(value, "laravel")).Values();
        Assert.Empty(visited);
        Assert.Equal(new Dictionary<string, object?> { ["0"] = "laravel" }, filtered.All());
        visited.Clear();
        Assert.Equal("name", rows.TapEach(visited.Add).Keys().Take(1).All()["0"]);
        Assert.Single(visited);
    }

    [Fact]
    public void FlipStreamsEveryValidKeyIncludingDuplicates()
    {
        Assert.Empty(LazyCollection.Make().Flip());
        var rows = LazyCollection.Make(new Dictionary<string, object?> { ["name"] = "taylor", ["framework"] = "laravel" });
        Assert.Equal(new Dictionary<string, object?> { ["taylor"] = "name", ["laravel"] = "framework" }, rows.Flip().All());
        var flipped = LazyCollection.Make(new object?[] { "x", true, "x", 2, null }).Flip();
        Assert.Equal(new[] { "x", "x", "2" }, flipped.Select(pair => pair.Key));
        Assert.Equal(new object?[] { "0", "2", "3" }, flipped.Values().All().Values);
    }

    [Theory]
    [InlineData(1, 5, 1, new[] { 1, 2, 3, 4, 5 })]
    [InlineData(-2, 2, 1, new[] { -2, -1, 0, 1, 2 })]
    [InlineData(-4, -2, 1, new[] { -4, -3, -2 })]
    [InlineData(5, 1, 1, new[] { 5, 4, 3, 2, 1 })]
    [InlineData(2, -2, 1, new[] { 2, 1, 0, -1, -2 })]
    [InlineData(-2, -4, 1, new[] { -2, -3, -4 })]
    [InlineData(1, 6, -2, new[] { 1, 3, 5 })]
    [InlineData(5, 2, 8, new[] { 5 })]
    public void RangeStreamsInEitherDirection(int from, int to, int step, int[] expected)
    {
        Assert.Equal(expected.Cast<object?>(), LazyCollection.Range(from, to, step).All().Values);
    }

    [Fact]
    public void RangeRejectsZeroStepAndCanReadPartOfTheFullIntegerRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LazyCollection.Range(1, 5, 0));
        var first = LazyCollection.Range(int.MinValue, int.MaxValue).Take(2).All();
        Assert.Equal(new Dictionary<string, object?> { ["0"] = int.MinValue, ["1"] = int.MinValue + 1 }, first);
    }

    [Fact]
    public void TimesInvokesItsCallbackOnlyForRequestedEntries()
    {
        var visits = new List<int>();
        var rows = LazyCollection.Times(2, number => { visits.Add(number); return $"slug-{number}"; });
        Assert.Empty(visits);
        Assert.Equal("slug-1", rows.Take(1).All()["0"]);
        Assert.Equal(new object?[] { "slug-1", "slug-2" }, rows.All().Values);
        Assert.Equal(new[] { 1, 1, 2 }, visits);
        Assert.Empty(LazyCollection.Times(0));
        Assert.Empty(LazyCollection.Times(-4));
        Assert.Equal(new object?[] { 1, 2, 3, 4, 5 }, LazyCollection.Times(5).All().Values);
    }

    [Theory]
    [InlineData(2, 0, 2)]
    [InlineData(3, 1, 2)]
    [InlineData(3, 4, 0)]
    public void ThrottleSleepsOnlyForTimeRemainingAfterEachValue(int interval, int work, int secondDelay)
    {
        var clock = new ManualClock();
        var waits = new List<TimeSpan>();
        var rows = LazyCollection.Make(new[] { 1, 2, 3 }).Throttle(interval, clock, waits.Add)
            .TapEach((_, key) =>
            {
                if (key == "1") clock.Advance(TimeSpan.FromSeconds(work));
            });
        Assert.Equal(new object?[] { 1, 2, 3 }, rows.All().Values);
        var expected = new[] { interval, secondDelay, interval }.Where(s => s > 0).Select(s => TimeSpan.FromSeconds(s));
        Assert.Equal(expected, waits);
    }

    [Fact]
    public void ThrottleDoesNotSleepWhenTheConsumerStopsAtTheFirstValue()
    {
        var waits = new List<TimeSpan>();
        var rows = LazyCollection.Make(new Dictionary<string, object?> { ["first"] = 1, ["last"] = 2 })
            .Throttle(TimeSpan.FromMilliseconds(500), new ManualClock(), waits.Add);
        Assert.Equal(new[] { "first" }, rows.Take(1).All().Keys);
        Assert.Empty(waits);
    }

    [Fact]
    public void RememberReplaysEntriesAfterTheSourceChanges()
    {
        var source = new[] { 1, 2, 3, 4 };
        var rows = LazyCollection.FromFactory(() => source).Remember();
        Assert.Equal(source.Cast<object?>(), rows.All().Values);
        source = [];
        Assert.Equal(new object?[] { 1, 2, 3, 4 }, rows.All().Values);
    }

    [Fact]
    public void RememberSharesOneTraversalAcrossIndependentReadersIncludingDuplicateKeys()
    {
        var visits = new List<object?>();
        var rows = LazyCollection.FromFactory(() => Enumerable.Range(1, 4)
            .Select(value => KeyValuePair.Create<string, object?>("key", value))).TapEach(visits.Add).Remember();
        using var a = rows.GetEnumerator();
        using var b = rows.GetEnumerator();
        Assert.Empty(visits);
        foreach (var (reader, expected) in new[] { (a, 1), (b, 1), (b, 2), (b, 3), (a, 2), (a, 3), (a, 4), (b, 4) })
        {
            Assert.True(reader.MoveNext());
            Assert.Equal(KeyValuePair.Create<string, object?>("key", expected), reader.Current);
        }
        Assert.False(b.MoveNext());
        Assert.False(a.MoveNext());
        Assert.Equal(new object?[] { 1, 2, 3, 4 }, visits);
    }

    [Fact]
    public void RememberReplaysTheCachedPrefixAndSourceFailure()
    {
        var reads = 0;
        var rows = LazyCollection.Make(new[] { 1, 2 }).TapEach(value =>
        {
            reads++;
            if (Equals(value, 2)) throw new InvalidOperationException();
        }).Remember();
        Assert.Throws<InvalidOperationException>(() => rows.All());
        Assert.Equal(1, rows.Take(1).All()["0"]);
        Assert.Throws<InvalidOperationException>(() => rows.All());
        Assert.Equal(2, reads);
    }

    [Fact]
    public void HeartbeatFiresBeforeTheCurrentValueAtEachElapsedInterval()
    {
        var clock = new ManualClock();
        var start = clock.GetUtcNow();
        var output = new List<object?>();
        var numbers = LazyCollection.Make(Enumerable.Range(1, 10).ToArray())
            .TapEach(value => clock.Advance(TimeSpan.FromMinutes(value switch
            {
                3 => 2, 4 => 3, 6 => 2, 9 => 4, _ => 0
            })))
            .WithHeartbeat(TimeSpan.FromMinutes(5), () => output.Add(clock.GetUtcNow()), clock)
            .TapEach(output.Add);
        Assert.Equal(Enumerable.Range(1, 10).Cast<object?>(), numbers.All().Values);
        Assert.Equal(new object?[] { 1, 2, 3, start.AddMinutes(5), 4, 5, 6, 7, 8, start.AddMinutes(11), 9, 10 }, output);
    }

    [Fact]
    public void HeartbeatStartsItsIntervalWhenEachEnumerationBegins()
    {
        var clock = new ManualClock();
        var calls = 0;
        var rows = LazyCollection.Make(new Dictionary<string, object?> { ["a"] = 1, ["b"] = 2 })
            .TapEach(_ => clock.Advance(TimeSpan.FromSeconds(1)))
            .WithHeartbeat(2, () => calls++, clock);
        clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(new[] { "a" }, rows.Take(1).All().Keys);
        Assert.Equal(0, calls);
        Assert.Equal(new[] { "a", "b" }, rows.All().Keys);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void TakeUntilTimeoutIncludesAndReportsTheEntryAtTheDeadline()
    {
        var clock = new ManualClock();
        var deadline = clock.GetUtcNow().AddMinutes(2);
        var expired = new List<(object?, string?)>();
        var numbers = LazyCollection.Make(Enumerable.Range(1, 10).ToArray())
            .TapEach(_ => clock.Advance(TimeSpan.FromMinutes(1)))
            .TakeUntilTimeout(deadline, (value, key) => expired.Add((value, key)), clock);
        Assert.Equal(new object?[] { 1, 2 }, numbers.All().Values);
        Assert.Equal(new (object?, string?)[] { (2, "1") }, expired);
    }

    [Fact]
    public void AlreadyExpiredCollectionReportsTimeoutWithoutOpeningSource()
    {
        var clock = new ManualClock();
        var expired = new List<(object?, string?)>();
        var numbers = LazyCollection.FromFactory(() => throw new InvalidOperationException())
            .TakeUntilTimeout(clock.GetUtcNow(), (value, key) => expired.Add((value, key)), clock);
        Assert.Empty(expired);
        Assert.Empty(numbers);
        Assert.Equal(new (object?, string?)[] { (null, null) }, expired);
    }

    [Fact]
    public void RandomCanRetainOriginalKeysAndCapturesTheSampleImmediately()
    {
        var users = new Dictionary<string, object?> { ["first"] = 1, ["second"] = 2, ["third"] = 3 };
        var reads = 0;
        var rows = LazyCollection.FromFactory(() => { reads++; return users; });
        var sample = rows.Random(2, preserveKeys: true);
        Assert.Equal(1, reads);
        Assert.Equal(2, sample.Count());
        Assert.All(sample, pair => Assert.Equal(users[pair.Key], pair.Value));
        Assert.Equal(sample.All(), sample.All());
        Assert.Equal(1, reads);
        Assert.Equal(new[] { "0", "1" }, rows.Random("2").All().Keys);
        Assert.Equal(users, rows.Random(collection => collection.Count, preserveKeys: true).All());
        Assert.Contains(rows.Random(), users.Values);
        Assert.Throws<ArgumentException>(() => rows.Random(4));
    }

    [Fact]
    public void ShuffleDefersEnumerationAndKeepsEveryValue()
    {
        var reads = 0;
        var rows = LazyCollection.FromFactory(() => { reads++; return new[] { 1, 2, 3, 4, 5 }; });
        var shuffled = rows.Shuffle();
        Assert.Equal(0, reads);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, shuffled.Select(pair => (int)pair.Value!).Order());
        Assert.Equal(1, reads);
        var users = LazyCollection.Make(new Dictionary<string, object?> {
            ["first"] = new { name = "Taylor" }, ["second"] = new { name = "Jeffrey" }
        }).Shuffle().Collect();
        Assert.Equal(new[] { "0", "1" }, users.All().Keys);
        Assert.True(users.ContainsField("name", "Taylor"));
        Assert.True(users.ContainsField("name", "Jeffrey"));
    }

    [Fact]
    public void CollapseWithKeysStreamsNestedMapsAndLazyCollections()
    {
        var first = new Dictionary<string, object?> { ["a"] = 1, ["b"] = 2 };
        var second = new Dictionary<string, object?> { ["c"] = 3, ["d"] = 4 };
        var rows = LazyCollection.Make(new object?[] { first, second });
        Assert.Equal(new Dictionary<string, object?>(first) { ["c"] = 3, ["d"] = 4 }, rows.CollapseWithKeys().All());

        var nested = LazyCollection.Make(new object?[] { first, LazyCollection.Make(second) });
        Assert.Equal(rows.CollapseWithKeys().All(), nested.CollapseWithKeys().All());
    }

    [Fact]
    public void CollapseReindexesValuesAndCanStopInsideANestedSource()
    {
        var visited = new List<object?>();
        var group = LazyCollection.Make(new Dictionary<string, object?> { ["x"] = 1, ["y"] = 2 }).TapEach(visited.Add);
        var rows = LazyCollection.Make(new object?[] { "skip", null, group, group });
        Assert.Equal(new Dictionary<string, object?> { ["0"] = 1 }, rows.Collapse().Take(1).All());
        Assert.Equal(new object?[] { 1 }, visited);
        Assert.Equal(new[] { "0", "1", "2", "3" }, rows.Collapse().All().Keys);
        Assert.Equal(new[] { "x", "y", "x", "y" }, rows.CollapseWithKeys().Select(pair => pair.Key));
    }

    [Fact]
    public void DotFlattensNestedMapsAndIndexedUsers()
    {
        var taylor = new Dictionary<string, object?> { ["name"] = "Taylor" };
        var jeffrey = new Dictionary<string, object?> { ["name"] = "Jeffrey" };
        var rows = LazyCollection.Make(new Dictionary<string, object?>
        {
            ["foo"] = new Dictionary<string, object?> { ["bar"] = "baz" },
            ["user"] = new Dictionary<string, object?>(taylor)
            {
                ["profile"] = new Dictionary<string, object?> { ["age"] = 30 }
            },
            ["users"] = new[] { taylor, jeffrey }
        });
        var expected = new Dictionary<string, object?>
        {
            ["foo.bar"] = "baz", ["user.name"] = "Taylor", ["user.profile.age"] = 30,
            ["users.0.name"] = "Taylor", ["users.1.name"] = "Jeffrey"
        };
        Assert.Equal(expected, rows.Dot().All());
        Assert.True(rows.Dot(1).Has("user.profile"));
        Assert.Equal(expected, rows.Dot().Undot().Dot().All());
    }

    [Fact]
    public void DottedKeyTransformsReadTheFactoryOnEachEnumeration()
    {
        var calls = 0;
        var rows = LazyCollection.FromFactory(() => new Dictionary<string, object?> { ["a.b"] = ++calls });
        var nested = rows.Undot();
        var flattened = nested.Dot();
        Assert.Equal(0, calls);
        Assert.Equal(1, flattened.All()["a.b"]);
        Assert.Equal(2, flattened.All()["a.b"]);
    }

    [Fact]
    public void NeighborsUseTheFirstMatchAndRespectStrictComparison()
    {
        var rows = LazyCollection.Make(new object?[] { 1, "2", 3, 4 });
        Assert.Equal("2", rows.After(1));
        Assert.Equal(3, rows.After("2", strict: true));
        Assert.Equal(1, rows.Before(2));
        Assert.Null(rows.Before(2, strict: true));
        Assert.Null(rows.Before(1));
        Assert.Null(rows.After(4));
        Assert.Null(rows.After(9));
        Assert.Equal("3", LazyCollection.Make(new object?[] { 1, 2, "3", 4 }).Before(4, strict: true));
    }

    [Fact]
    public void NeighborPredicatesStopAsSoonAsTheNeighborIsKnown()
    {
        var users = new[] { new { name = "Taylor", age = 35 }, new { name = "Jeffrey", age = 45 },
            new { name = "Mohamed", age = 35 }, new { name = "Adam", age = 40 } };
        var visited = new List<string>();
        var rows = LazyCollection.Make(users).TapEach((_, key) => visited.Add(key));
        Assert.Equal(users[0], rows.BeforeBy(value => Equals(value, users[1])));
        Assert.Equal(new[] { "0", "1" }, visited);
        visited.Clear();
        Assert.Equal(users[2], rows.AfterBy((value, key) => key == "1" && Equals(value, users[1])));
        Assert.Equal(new[] { "0", "1", "2" }, visited);
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, true, false)]
    [InlineData(2, false, true)]
    [InlineData(3, false, true)]
    public void CardinalityCountsEntriesIncludingNull(int count, bool one, bool many)
    {
        var rows = LazyCollection.Make(new object?[count]);
        Assert.Equal(one, rows.HasSole());
        Assert.Equal(many, rows.HasMany());
        Assert.Equal(one, rows.ContainsOneItem());
        Assert.Equal(many, rows.ContainsManyItems());
    }

    [Fact]
    public void CardinalityStopsAtTheSecondMatchingEntry()
    {
        var visited = new List<string>();
        var rows = LazyCollection.Make(new[] { 0, 1, 2, 3, 4 }).TapEach((_, key) => visited.Add(key));
        Assert.True(rows.HasMany(value => (int)value! % 2 == 1));
        Assert.Equal(new[] { "0", "1", "2", "3" }, visited);
        visited.Clear();
        Assert.False(rows.HasSole((_, key) => key != "1"));
        Assert.Equal(new[] { "0", "1", "2" }, visited);
        Assert.True(rows.ContainsOneItem((_, key) => key == "3"));
        var users = rows.Map(value => new { age = value });
        Assert.True(users.HasSole("age", 2));
        Assert.True(users.HasMany("age", ">", 1));
    }

    [Fact]
    public void LazyKeyMembershipRequiresEveryDistinctRequestedKey()
    {
        var rows = LazyCollection.FromFactory(() => new[] { KeyValuePair.Create<string, object?>("a", 1),
            KeyValuePair.Create<string, object?>("a", 2), KeyValuePair.Create<string, object?>("c", null) });
        Assert.False(rows.Has("a", "b"));
        Assert.True(rows.Has("a"));
        Assert.True(rows.Has("c", "a", "c"));
        Assert.True(rows.HasAny("missing", "c"));
        Assert.False(rows.HasAny("missing"));
    }

    [Fact]
    public void LazyValueMembershipStopsAtTheFirstMatch()
    {
        var visited = new List<object?>();
        var rows = LazyCollection.Make(new[] { 1, 2, 3, 4, 5 }).TapEach(visited.Add);
        Assert.False(rows.DoesntContain("3"));
        Assert.Equal(new object?[] { 1, 2, 3 }, visited);
        Assert.True(rows.DoesntContain(10));
        Assert.False(rows.Contains("3", strict: true));
        Assert.False(rows.ContainsBy(value => (int)value! > 10));
        Assert.False(rows.ContainsWhere("value", ">", 10));
        var users = LazyCollection.Make(new[] { new { name = "Taylor" }, new { name = "Jeffrey" } });
        Assert.False(users.ContainsField("name", "Adam"));
        Assert.True(users.ContainsField("name", "Taylor"));
    }

    [Fact]
    public void UniqueKeepsTheFirstKeyAndStartsFreshOnEachEnumeration()
    {
        var visited = new List<string>();
        var rows = LazyCollection.Make(new object?[] { 1, "1", 2, 2, 3 });
        var unique = rows.TapEach((_, key) => visited.Add(key)).Unique();
        Assert.Equal(new[] { "0", "2" }, unique.Take(2).All().Keys);
        Assert.Equal(new[] { "0", "1", "2" }, visited);
        Assert.Equal(new[] { "0", "2", "4" }, unique.All().Keys);
        Assert.Equal(new[] { "0", "2", "4" }, unique.All().Keys);
        Assert.Equal(new[] { "0", "1", "2", "4" }, rows.Unique(strict: true).All().Keys);
    }

    [Fact]
    public void UniqueCanSelectIdentityByNestedFieldOrCallback()
    {
        var rows = LazyCollection.Make(new[] { new { user = new { id = 1 } }, new { user = new { id = 1 } },
            new { user = new { id = 2 } } });
        Assert.Equal(new[] { "0", "2" }, rows.Unique("user.id").All().Keys);
        Assert.Equal(new[] { "0", "1" }, rows.Unique((_, key) => int.Parse(key) % 2).All().Keys);
    }

    [Fact]
    public void LazyMapAndFilterPreserveKeysAndOnlyVisitNeededEntries()
    {
        var visited = new List<string>();
        var source = LazyCollection.Make(new Dictionary<string, object?> {
            ["id"] = 1, ["first"] = "taylor", ["last"] = "otwell"
        });
        var names = source.TapEach((_, key) => visited.Add(key)).Filter((_, key) => key != "id")
            .Map((value, key) => key + "-" + new string(((string)value!).Reverse().ToArray()));
        Assert.Empty(visited);
        Assert.Equal(KeyValuePair.Create<string, object?>("first", "first-rolyat"), Assert.Single(names.Take(1)));
        Assert.Equal(new[] { "id", "first" }, visited);
        Assert.Equal(new[] { "first-rolyat", "last-llewto" }, names.All().Values);
        Assert.Equal("taylor", source.All()["first"]);
    }

    [Fact]
    public void LazyFilterAndRejectApplyLaravelTruthiness()
    {
        var rows = LazyCollection.Make(new object?[] { 1, 2, 3, null, false, "", 0, Array.Empty<int>() });
        Assert.Equal(new object?[] { 1, 2, 3 }, rows.Filter().All().Values);
        Assert.Equal(new[] { "3", "4", "5", "6", "7" }, rows.Reject().All().Keys);
        Assert.Equal(new object?[] { 2, 6 }, rows.Filter().Reject(value => Equals(value, 2)).Map(value => (int)value! * 2).All().Values);
    }

    [Fact]
    public void TapEachRunsOnlyForConsumedEntriesAndTakeStopsAtTheLimit()
    {
        var tapped = new Dictionary<string, object?>();
        IEnumerable<int> Source()
        {
            for (var i = 1; i <= 5; i++) yield return i;
            throw new InvalidOperationException("Read past the requested limit.");
        }
        var rows = LazyCollection.FromFactory(Source).TapEach((value, key) => tapped.Add(key, value));
        Assert.Empty(tapped);
        Assert.Empty(rows.Take(0));
        var result = rows.Take(5).All();
        Assert.Equal(new object?[] { 1, 2, 3, 4, 5 }, result.Values);
        Assert.Equal(result, tapped);
    }

    [Fact]
    public void NegativeTakeReturnsTheLastEntriesWithTheirOriginalKeys()
    {
        var visited = new List<object?>();
        var rows = LazyCollection.Make(new Dictionary<string, object?> { ["a"] = 1, ["b"] = 2, ["c"] = 3 });
        var tail = rows.Take(-2).TapEach(visited.Add);
        Assert.Empty(visited);
        Assert.Equal(new[] { "b", "c" }, tail.All().Keys);
        Assert.Equal(new object?[] { 2, 3 }, visited);
        Assert.Equal(rows.ToArray(), rows.Take(int.MinValue).ToArray());
    }

    [Fact]
    public void ConvertingToLazySnapshotsTheOriginalEntries()
    {
        var rows = Collection.Range(1, 5);
        var lazy = rows.Lazy();
        rows.Push(6);
        Assert.Equal(new object?[] { 1, 2, 3, 4, 5 }, lazy.All().Values);
        Assert.Empty(LazyCollection.Make());
        var keyed = new Dictionary<string, object?> { ["a"] = 1, ["b"] = 2 };
        Assert.Equal(keyed, LazyCollection.Make(keyed).All());
        Assert.Equal(keyed, LazyCollection.Make(new Collection(keyed)).Collect().All());
    }

    [Fact]
    public void FactoryIsDeferredAndEagerFreezesItsCurrentValues()
    {
        var values = new List<int> { 1, 2, 3 };
        var calls = 0;
        var lazy = LazyCollection.FromFactory(() => { calls++; return values; });
        Assert.Equal(0, calls);
        var snapshot = lazy.Eager();
        Assert.Equal(1, calls);
        values.Add(4);
        Assert.Equal(new object?[] { 1, 2, 3 }, snapshot.All().Values);
        Assert.Equal(new object?[] { 1, 2, 3, 4 }, lazy.All().Values);
        Assert.Equal(2, calls);
        Assert.Equal("laravel", Assert.Single(LazyCollection.FromFactory(() => "laravel")).Value);
    }

    [Fact]
    public void FactoryStreamsRepeatedKeysAndMaterializationRetainsTheLastValue()
    {
        var lazy = LazyCollection.FromFactory(() => new[] {
            KeyValuePair.Create<string, object?>("a", 1), KeyValuePair.Create<string, object?>("b", 2),
            KeyValuePair.Create<string, object?>("a", 3) });
        Assert.Equal(new[] { "a", "b", "a" }, lazy.Select(pair => pair.Key));
        Assert.Equal(new Dictionary<string, object?> { ["a"] = 3, ["b"] = 2 }, new Collection(lazy).All());
    }
}
