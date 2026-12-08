using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class CollectionTests
{
    private sealed record MappedValue(string Value);
    private sealed record MappedEntry(string Value, string Key);
    private enum NumericMember { A = 1, B = 2 }

    [Fact]
    public void MapIntoConstructsAnObjectForEachEntryAndPreservesItsKey()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["a"] = "first", ["b"] = "second" });
        var values = rows.MapInto<MappedValue>();
        Assert.Equal(new MappedValue("first"), values["a"]);
        Assert.Equal(new MappedValue("second"), values["b"]);
        var keyed = rows.MapInto<MappedEntry>();
        Assert.Equal(new MappedEntry("second", "b"), keyed["b"]);
        Assert.Equal("second", rows["b"]);
    }

    [Fact]
    public void MapIntoEnumResolvesNumericAndStringBackedMembers()
    {
        Assert.Equal(new object?[] { NumericMember.A, NumericMember.B },
            new Collection(new[] { 1, 2 }).MapIntoEnum<NumericMember>().All().Values);
        Assert.Equal(new object?[] { Status.A, Status.B },
            new Collection(new[] { "a", "B" }).MapIntoEnum<Status>().All().Values);
        Assert.Throws<ArgumentException>(() => new Collection(new[] { 9 }).MapIntoEnum<NumericMember>());
    }

    [Fact]
    public void IndexersReadReplaceAppendAndRemoveLiteralKeys()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["name"] = "taylor" });
        Assert.Equal("taylor", rows["name"]);
        rows["name"] = "dayle";
        Assert.True(rows.OffsetExists("name"));
        Assert.Equal("dayle", rows["name"]);
        rows.Forget("name");
        Assert.False(rows.OffsetExists("name"));
        rows[null] = "jason";
        Assert.Equal("jason", rows[0]);
        rows[0] = "foo";
        Assert.Equal("foo", rows["0"]);
    }

    [Fact]
    public void OffsetExistsChecksForANonNullValueAtNumericAndNamedKeys()
    {
        var rows = new Collection(new object?[] { "foo", false, null });
        Assert.True(rows.OffsetExists(0));
        Assert.True(rows.OffsetExists(1));
        Assert.False(rows.OffsetExists(2));
        Assert.False(rows.OffsetExists(1000));
        Assert.Null(rows[2]);
        rows["k1"] = "foo";
        rows["k2"] = null;
        Assert.True(rows.OffsetExists("k1"));
        Assert.False(rows.OffsetExists("k2"));
        Assert.True(rows.Has("k2"));
        Assert.False(rows.OffsetExists("k3"));
    }

    [Fact]
    public void GetOrPutReturnsExistingEntriesAndOnlyComputesMissingValues()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["name"] = "taylor", ["email"] = "foo", ["empty"] = null });
        Assert.Equal("taylor", rows.GetOrPut("name", null));
        Assert.Equal("foo", rows.GetOrPutWith("email", () => throw new InvalidOperationException()));
        Assert.Null(rows.GetOrPutWith("empty", () => throw new InvalidOperationException()));
        Assert.Equal("male", rows.GetOrPutWith("gender", () => "male"));
        Assert.Equal("male", rows.Get("gender"));
        Assert.Equal("male", rows.GetOrPut("gender", "other"));
        Assert.Throws<InvalidOperationException>(() => rows.GetOrPutWith("missing", () => throw new InvalidOperationException()));
        Assert.False(rows.Has("missing"));
    }

    [Fact]
    public void GetOrPutWithANullKeyChecksTheEmptyKeyBeforeAppending()
    {
        var names = new Collection(new[] { "taylor", "shawn" });
        Assert.Equal("dayle", names.GetOrPut(null, "dayle"));
        Assert.Equal("john", names.GetOrPutWith(null, () => "john"));
        Assert.Equal(new[] { "taylor", "shawn", "dayle", "john" }, names.All().Values);
        names.Put("", "empty key");
        Assert.Equal("empty key", names.GetOrPut(null, "other"));
        Assert.Equal(5, names.Count);
    }

    [Fact]
    public void PutWritesLiteralKeysAndPushAppendsInArgumentOrder()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["name"] = "taylor", ["email"] = "foo" });
        Assert.Same(rows, rows.Put("name", "dayle").Put("a.b", 1));
        Assert.Equal("dayle", rows.Get("name"));
        Assert.Equal(1, rows.Get("a.b"));
        rows.Put(null, "first").Push("second", "third").Push().Push((object)new[] { "a", "b" });
        Assert.Equal(new[] { "name", "email", "a.b", "0", "1", "2", "3" }, rows.All().Keys);
        Assert.Equal(new object?[] { "a", "b" }, Assert.IsType<object?[]>(rows.Get("3")));
    }

    [Fact]
    public void PushKeepsInsertionOrderAndDistinguishesForgettingFromPopping()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["8"] = "a", ["name"] = "b" });
        rows.Forget("8").Push("c");
        Assert.Equal(new[] { "name", "9" }, rows.All().Keys);
        rows.Pop();
        rows.Push("d");
        Assert.Equal("d", rows.Get("9"));
        rows.Shift();
        rows.Push("e");
        Assert.Equal(new[] { "0", "1" }, rows.All().Keys);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MultiLevelGroupingCombinesFieldsAndCallbacks(bool preserveKeys)
    {
        var rows = new Collection(new Dictionary<string, object?> {
            ["10"] = new { skill = 1, roles = new[] { "Role_1", "Role_3" } },
            ["20"] = new { skill = 1, roles = new[] { "Role_1", "Role_2" } },
            ["30"] = new { skill = 2, roles = new[] { "Role_1" } },
            ["40"] = new { skill = 2, roles = new[] { "Role_2" } }
        });
        var role = Collection.FieldSelector("roles");
        var result = rows.GroupByMany([Collection.FieldSelector("skill"), (row, key) => role(row, key)], preserveKeys);
        var first = Assert.IsType<Collection>(result.Get("1"));
        var second = Assert.IsType<Collection>(result.Get("2"));
        Assert.Equal(new[] { "Role_1", "Role_3", "Role_2" }, first.All().Keys);
        Assert.Equal(new[] { "Role_1", "Role_2" }, second.All().Keys);
        var shared = Assert.IsType<Collection>(first.Get("Role_1"));
        Assert.Equal(preserveKeys ? new[] { "10", "20" } : new[] { "0", "1" }, shared.All().Keys);
        Assert.Same(rows.Get("40"), Assert.Single(Assert.IsType<Collection>(second.Get("Role_2"))).Value);
        Assert.Equal(result.ToJson(), rows.GroupByMany(new[] { "skill", "roles" }, preserveKeys).ToJson());
    }

    [Fact]
    public void GroupByPreservesWholeRowsAndNormalizesGroupKeys()
    {
        var first = new { rating = (object?)1 };
        var second = new { rating = (object?)"1" };
        var third = new { rating = (object?)null };
        var fourth = new { rating = (object?)Status.A };
        var rows = new Collection(new object[] { first, second, third, fourth });
        var groups = rows.GroupBy("rating");
        Assert.Equal(new[] { "1", "", "a" }, groups.All().Keys);
        Assert.Equal(new object[] { first, second }, Assert.IsType<Collection>(groups.Get("1")).All().Values);
        Assert.Same(third, Assert.Single(Assert.IsType<Collection>(groups.Get(""))).Value);
        Assert.Same(fourth, Assert.Single(Assert.IsType<Collection>(groups.Get("a"))).Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GroupingCallbacksCanAssignSeveralOrNoGroups(bool preserveKeys)
    {
        var rows = new Collection(new Dictionary<string, object?> { ["10"] = 1, ["20"] = 2, ["30"] = 3 });
        var groups = rows.GroupByValue((_, key) => key switch {
            "10" => new[] { "one", "three" }, "20" => new[] { "one", "two" }, _ => Array.Empty<string>()
        }, preserveKeys);
        Assert.Equal(new[] { "one", "three", "two" }, groups.All().Keys);
        var shared = Assert.IsType<Collection>(groups.Get("one"));
        Assert.Equal(preserveKeys ? new[] { "10", "20" } : new[] { "0", "1" }, shared.All().Keys);
        Assert.Equal(new object?[] { 1, 2 }, shared.All().Values);
        Assert.Equal(2, Assert.Single(Assert.IsType<Collection>(groups.Get("two"))).Value);
    }

    [Fact]
    public void SortByManyAppliesEachDirectionAndPreservesTiesAndOriginalKeys()
    {
        var rows = new Collection(new[] { new { team = "b", sort = 1 }, new { team = "a", sort = 1 },
            new { team = "a", sort = 3 }, new { team = "a", sort = 3 } });
        Assert.Equal(new[] { "2", "3", "1", "0" },
            rows.SortByMany([("team", false), ("sort", true)]).All().Keys);
        Assert.Equal(rows.SortBy("sort").ToArray(), rows.SortByMany([("sort", false)]).ToArray());
        Assert.Equal(rows.SortByDesc("sort").ToArray(), rows.SortByMany([("sort", true)]).ToArray());
        Assert.Equal(rows.ToArray(), rows.SortByMany([]).ToArray());
    }

    [Fact]
    public void MultiFieldNumericOrderingComparesFractionsWithoutTruncatingThem()
    {
        var rows = new Collection(new object[] { new { price = 1.5 }, new { price = "10.5" }, new { price = 1.2 },
            new { price = "10.2" }, new { price = 1.9 } });
        var expected = new object[] { 1.2, 1.5, 1.9, "10.2", "10.5" };
        Assert.Equal(expected, rows.SortByMany([("price", false)], CollectionSortMode.Numeric).Pluck("price").All().Values);
        Assert.Equal(expected.Reverse(), rows.SortByMany([("price", true)], CollectionSortMode.Numeric).Pluck("price").All().Values);
    }

    [Fact]
    public void NumericSortComparesFractionalValuesAndNumericStrings()
    {
        var rows = new Collection(new object[] { new { price = 1.5 }, new { price = "10.5" }, new { price = 1.2 },
            new { price = "10.2" }, new { price = 1.9 } });
        var expected = new object[] { 1.2, 1.5, 1.9, "10.2", "10.5" };
        Assert.Equal(expected, rows.SortBy("price", CollectionSortMode.Numeric).Pluck("price").All().Values);
        Assert.Equal(expected.Reverse(), rows.SortByDesc("price", CollectionSortMode.Numeric).Pluck("price").All().Values);
    }

    [Fact]
    public void StringSortModesCanIgnoreCaseOrUseTheCurrentCulture()
    {
        var rows = new Collection(new[] { "img1", "Img101", "img10", "Img11" });
        Assert.Equal(new[] { "img1", "img10", "Img11", "Img101" }, rows.Sort(CollectionSortMode.NaturalIgnoreCase).All().Values);
        Assert.Equal(new[] { "img1", "img10", "Img101", "Img11" }, rows.Sort(CollectionSortMode.StringIgnoreCase).All().Values);
        Assert.Equal(rows.ToArray(), rows.Sort(CollectionSortMode.Numeric).ToArray());
        var names = new[] { "Österreich", "Oesterreich", "Zeta" };
        Assert.Equal(names.Order(StringComparer.CurrentCulture), new Collection(names).Sort(CollectionSortMode.LocaleString).All().Values);
    }

    [Fact]
    public void SortByOrdersRowsByNestedFieldsAndPreservesTies()
    {
        var rows = new Collection(new[] { new { person = new { name = "taylor" } },
            new { person = new { name = "dayle" } }, new { person = new { name = "taylor" } } });
        Assert.Equal(new[] { "1", "0", "2" }, rows.SortBy("person.name", CollectionSortMode.String).All().Keys);
        Assert.Equal(new[] { "0", "2", "1" }, rows.SortByDesc("person.name").All().Keys);
        Assert.Equal(rows.SortByDesc("person.name").ToArray(), rows.SortBy("person.name", descending: true).ToArray());
    }

    [Fact]
    public void SortByComputesOneSortKeyPerEntry()
    {
        var rows = new Collection(new[] { "taylor", "dayle" });
        var visited = new List<string>();
        var sorted = rows.SortBy((value, key) => { visited.Add(key); return value; });
        Assert.Equal(new[] { "0", "1" }, visited);
        Assert.Equal(new[] { "dayle", "taylor" }, sorted.All().Values);
        Assert.Equal(new[] { "taylor", "dayle" }, rows.SortByDesc(value => value).All().Values);
        Assert.Equal(new[] { "1", "0" }, rows.SortByDesc((_, key) => key).All().Keys);
    }

    [Fact]
    public void SortAndSortDescPreserveKeysAndSupportCustomComparisons()
    {
        var rows = new Collection(new[] { -1, -3, -2, -4, -5, 0, 5, 3, 1, 2, 4 });
        var expected = Enumerable.Range(-5, 11).ToArray();
        Assert.Equal(expected, rows.Sort().All().Values.Cast<int>());
        Assert.Equal(expected.Reverse(), rows.SortDesc().All().Values.Cast<int>());
        Assert.Equal(rows.Sort().ToArray(), rows.Sort((a, b) => ((int)a!).CompareTo((int)b!)).ToArray());
        Assert.Equal("4", rows.Sort().All().Keys.First());
    }

    [Fact]
    public void NaturalSortingComparesDigitRunsAndKeepsEqualEntriesInOrder()
    {
        var rows = new Collection(new[] { "T2", "T1", "T10", "T2" });
        Assert.Equal(new[] { "T1", "T10", "T2", "T2" }, rows.Sort().All().Values);
        Assert.Equal(new[] { "1", "0", "3", "2" }, rows.Sort(CollectionSortMode.Natural).All().Keys);
        Assert.Equal(new[] { "2", "0", "3", "1" }, rows.SortDesc(CollectionSortMode.Natural).All().Keys);
        Assert.Equal(new[] { "T2", "T1", "T10", "T2" }, rows.All().Values);
    }

    [Fact]
    public void EveryAndContainsUseFieldComparisonOperators()
    {
        var ages = new Collection(new[] { new { age = 18 }, new { age = 20 }, new { age = 20 } });
        Assert.True(ages.Every("age", ">=", 18));
        Assert.False(ages.Every("age", ">=", 20));
        Assert.True(new Collection().Every("age", ">=", 18));
        var rows = new Collection(new object[] { new { v = 1 }, new { v = 3 }, new { v = "4" }, new { v = 5 } });
        Assert.True(rows.ContainsWhere("v", "=", 4));
        Assert.True(rows.ContainsWhere("v", "==", 4));
        Assert.False(rows.ContainsWhere("v", "===", 4));
        Assert.True(rows.ContainsWhere("v", ">", 4));
    }

    [Fact]
    public void PartitionComparesFieldsAndKeepsOriginalKeysInBothGroups()
    {
        var rows = new Collection(new[] { new { name = "Tim", age = 17 }, new { name = "Agatha", age = 62 },
            new { name = "Kristina", age = 33 }, new { name = "Tim", age = 41 } });
        var (adults, minors) = rows.Partition("age", ">=", 18);
        Assert.Equal(new[] { "1", "2", "3" }, adults.All().Keys);
        Assert.Equal("0", Assert.Single(minors).Key);
        var (tims, others) = rows.Partition("name", "Tim");
        Assert.Equal(new[] { "0", "3" }, tims.All().Keys);
        Assert.Equal(new[] { "1", "2" }, others.All().Keys);
    }

    [Fact]
    public void HasSoleAndHasManyCountEntriesIncludingNullValues()
    {
        var rows = new Collection(new object?[] { null, false });
        Assert.True(rows.HasMany());
        Assert.False(rows.HasSole());
        Assert.True(rows.Take(1).HasSole());
        Assert.False(rows.Take(1).HasMany());
        Assert.False(new Collection().HasSole());
        Assert.False(new Collection().HasMany());
    }

    [Fact]
    public void HasSoleAndHasManyCountOnlyMatches()
    {
        var rows = new Collection(new[] { new { age = 2, verified = true }, new { age = 3, verified = true } });
        Assert.True(rows.HasSole("age", 2));
        Assert.False(rows.HasMany("age", 2));
        Assert.False(rows.HasSole("age", ">", 1));
        Assert.True(rows.HasMany("age", ">", 1));
        Assert.False(rows.HasSole("age", "<", 1));
        Assert.False(rows.HasMany("age", "<", 1));
        Assert.True(rows.HasSole((_, key) => key == "1"));
        Assert.False(rows.HasMany((_, key) => key == "1"));
        Assert.True(rows.HasMany(row => Equals(new Fluent(row!).Get("verified"), true)));
        Assert.False(rows.HasSole(_ => true));
    }

    [Fact]
    public void FirstWhereReturnsTheFirstMatchingRowOrNull()
    {
        var book = new { material = "paper", type = "book" };
        var gasket = new { material = "rubber", type = "gasket" };
        var rows = new Collection(new[] { book, gasket });
        Assert.Same(book, rows.FirstWhere("material", "paper"));
        Assert.Same(gasket, rows.FirstWhere("material", "rubber"));
        Assert.Null(rows.FirstWhere("material", "nonexistent"));
        Assert.Null(rows.FirstWhere("nonexistent", "key"));
        Assert.Same(book, rows.FirstWhere(value => ReferenceEquals(value, book) ? true : throw new InvalidOperationException()));
        Assert.Same(gasket, rows.FirstWhere((_, key) => key == "1"));
        Assert.Null(rows.FirstWhere(_ => false));
    }

    [Fact]
    public void FirstWhereComparesEnumBackingValuesAndSupportsExplicitOperators()
    {
        var first = new { id = 1, status = Status.A };
        var second = new { id = 2, status = Status.B };
        var rows = new Collection(new[] { first, second });
        Assert.Same(first, rows.FirstWhere("status", "a"));
        Assert.Same(second, rows.FirstWhere("status", Status.B));
        Assert.Same(second, rows.FirstWhere("id", ">", 1));
        Assert.Same(first, rows.FirstWhere("id"));
    }

    [Theory]
    [InlineData("=", "23")]
    [InlineData("==", "23")]
    [InlineData("unknown", "23")]
    [InlineData("===", "2")]
    [InlineData("!==", "0134")]
    [InlineData("!=", "014")]
    [InlineData("<>", "014")]
    [InlineData("<", "01")]
    [InlineData(">", "4")]
    [InlineData("<=", "0123")]
    [InlineData(">=", "234")]
    [InlineData("<=>", "014")]
    public void FieldComparisonsFollowLaravelOperators(string comparison, string keys)
    {
        var rows = new Collection(new object[] { new { v = 1 }, new { v = 2 }, new { v = 3 }, new { v = "3" }, new { v = 4 } });
        Assert.Equal(keys, string.Concat(rows.WhereField("v", comparison, 3).All().Keys));
    }

    [Fact]
    public void FieldFiltersHandleTruthyFieldsObjectsAndChainedComparisons()
    {
        var marker = new object();
        var rows = new Collection(new object[] { new { v = 1 }, new { v = marker }, new { v = (int?)null } });
        Assert.Equal("0", Assert.Single(rows.WhereField("v")).Key);
        Assert.Equal("1", Assert.Single(rows.WhereField("v", marker)).Key);
        Assert.Empty(rows.WhereField("v", ">", marker).WhereField("v", 1));
        Assert.Equal("0", Assert.Single(rows.WhereField("v", "!=", marker).WhereField("v", ">", 0)).Key);
    }

    [Theory]
    [InlineData(2, 4, "1234", "0")]
    [InlineData(-1, 1, "0", "1234")]
    [InlineData(3, 3, "23", "014")]
    [InlineData(2, 3, "123", "04")]
    public void BetweenFiltersIncludeEndpointsAndCompareNumericStrings(int lower, int upper, string inside, string outside)
    {
        var rows = new Collection(new object[] { new { v = 1 }, new { v = 2 }, new { v = 3 }, new { v = "3" }, new { v = 4 } });
        Assert.Equal(inside, string.Concat(rows.WhereBetween("v", new[] { lower, upper }).All().Keys));
        Assert.Equal(outside, string.Concat(rows.WhereNotBetween("v", new Collection(new[] { lower, upper })).All().Keys));
    }

    [Fact]
    public void BetweenUsesTheFirstAndLastBoundsInTheirSuppliedOrder()
    {
        var rows = Collection.Range(1, 4);
        Assert.Equal(new object?[] { 2, 3 }, rows.WhereBetween(null, new[] { 2, 100, 3 }).All().Values);
        Assert.Empty(rows.WhereBetween(null, new[] { 4, 2 }));
        Assert.Equal(rows.ToArray(), rows.WhereNotBetween(null, new[] { 4, 2 }).ToArray());
    }

    [Fact]
    public void ModeReturnsAllMostFrequentValuesInFirstSeenOrder()
    {
        Assert.Equal(new object?[] { 4L }, new Collection(new[] { 1, 2, 3, 4, 4, 5 }).Mode());
        Assert.Equal(new object?[] { 2L, 1L }, new Collection(new[] { 2, 1, 1, 2 }).Mode());
        Assert.Equal(new object?[] { 3L }, new Collection(new object?[] { null, 3 }).Mode());
        Assert.Null(new Collection(new object?[] { null, null }).Mode());
        Assert.Null(new Collection().Mode());
    }

    [Fact]
    public void ModeRetainsFractionsAndReadsObjectAndDictionaryFields()
    {
        Assert.Equal(new object?[] { 1.5 }, new Collection(new[] { 1.5, 1.5, 2.5 }).Mode());
        var rows = new Collection(new object[] { new { foo = 0.5 }, new { foo = 0.7 },
            new Dictionary<string, object?> { ["foo"] = 0.7 }, new { foo = (int?)null } });
        Assert.Equal(new object?[] { 0.7 }, rows.Mode("foo"));
        Assert.Null(rows.Mode("missing"));
        Assert.Equal(new object?[] { 1L }, new Collection(new object[] { "1", 1, 2 }).Mode());
    }

    [Fact]
    public void MedianAveragesTheMiddlePairAndExcludesNulls()
    {
        Assert.Equal(2L, new Collection(new[] { 1, 2, 2, 4 }).Median());
        var rows = new Collection(new object[] { new { foo = 1 }, new { foo = 2 }, new { foo = 4 }, new { foo = (int?)null } });
        Assert.Equal(2, rows.Median("foo"));
        var even = new Collection(new[] { new { foo = 0 }, new { foo = 3 } });
        Assert.Equal(1.5, even.Median("foo"));
        Assert.Null(rows.Median("missing"));
        Assert.Null(new Collection().Median());
    }

    [Fact]
    public void MedianSortsProjectedValuesAndPreservesTheOddMiddleValue()
    {
        var rows = new Collection(new[] { new { nested = new { foo = "0" } },
            new { nested = new { foo = "10" } }, new { nested = new { foo = "3" } } });
        Assert.Equal("3", rows.Median("nested.foo"));
        Assert.Equal(new[] { "0", "10", "3" }, rows.Pluck("nested.foo").All().Values);
    }

    [Fact]
    public void MinAndMaxReadFieldsFromObjectsAndDictionaries()
    {
        var rows = new Collection(new object[] { new { foo = 10 },
            new Dictionary<string, object?> { ["foo"] = 20 }, new { foo = (int?)null } });
        Assert.Equal(10, rows.Min("foo"));
        Assert.Equal(20, rows.Max("foo"));
        var values = Collection.Range(1, 5);
        Assert.Equal(1, values.Min());
        Assert.Equal(5, values.Max());
        Assert.Equal(-5, values.Min(value => -(int)value!));
        Assert.Equal(-1, values.Max(value => -(int)value!));
    }

    [Fact]
    public void ExtremaKeepZeroCompareNumericStringsAndHandleEmptyInput()
    {
        var rows = new Collection(new object?[] { null, 0, "20", "3" });
        Assert.Equal(0, rows.Min());
        Assert.Equal("20", rows.Max());
        Assert.Equal(-1, rows.Min(value => value ?? -1));
        Assert.Equal("20", rows.Max(value => value ?? throw new InvalidOperationException()));
        Assert.Null(new Collection().Max());
        Assert.Null(new Collection().Min());
    }

    private sealed class EncodedRow : IJsonable, IJsonSerializable
    {
        public string ToJson(System.Text.Json.JsonSerializerOptions? options = null) => """{"foo":"bar","ids":[2]}""";
        public object JsonSerialize() => "projected";
    }

    private sealed record EncodedOnly(string Json) : IJsonable
    {
        public string ToJson(System.Text.Json.JsonSerializerOptions? options = null) => Json;
    }

    [Fact]
    public void EncodedJsonSourcesBecomeCollectionEntries()
    {
        var source = new EncodedRow();
        var rows = new Collection(source);
        Assert.Equal("bar", rows.Get("foo"));
        Assert.Equal(new object?[] { 2L }, Assert.IsType<object?[]>(rows.Get("ids")));
        Assert.Equal("""["projected",{"foo":"bar"}]""",
            new Collection(new object[] { source, new EncodedOnly("""{"foo":"bar"}""") }).ToJson());
        Assert.Empty(new Collection(new EncodedOnly("invalid")));
    }

    private sealed record JsonItem(object? Value) : IJsonSerializable
    {
        public object? JsonSerialize() => Value;
    }

    private sealed class IterableJsonItem : List<string>, IJsonSerializable
    {
        public object JsonSerialize() => throw new InvalidOperationException();
    }

    [Fact]
    public void ConstructorReadsArrayAndJsonRepresentationsAndWrapsScalarResults()
    {
        var fields = new Dictionary<string, object?> { ["foo"] = "bar" };
        Assert.Equal(fields, Collection.Make(new JsonItem(fields)).All());
        Assert.Equal("foo", Assert.Single(new Collection(new JsonItem("foo"))).Value);
        Assert.Equal("foo.array", Assert.Single(new Collection(new ArrayableItem("foo"))).Value);
        var rows = new Collection(new object[] { new JsonItem("foo.json"), new ArrayableItem("bar") });
        Assert.Equal("""["foo.json","bar.array"]""", rows.ToJson());
        Assert.Same(rows.Get("0"), new Collection(rows).Get("0"));
    }

    [Fact]
    public void ConstructorUsesIterableEntriesBeforeJsonProjection()
    {
        var item = new IterableJsonItem { "first", "second" };
        Assert.Equal(new[] { "first", "second" }, new Collection(item).All().Values);
    }

    private sealed record ArrayableItem(string Value) : IArrayable
    {
        public object ToArrayValue() => Value + ".array";
    }

    [Fact]
    public void DictionaryExportCallsTheArrayRepresentationOfEachItem()
    {
        var foo = new ArrayableItem("foo");
        var rows = new Collection(new Dictionary<string, object?> { ["a"] = foo, ["b"] = new ArrayableItem("bar") });
        Assert.Equal(new Dictionary<string, object?> { ["a"] = "foo.array", ["b"] = "bar.array" }, rows.ToDictionary());
        Assert.Same(foo, rows.Get("a"));
        Assert.Equal("""{"a":"foo.array","b":"bar.array"}""", rows.ToJson());
    }

    [Fact]
    public void DictionaryExportConvertsNestedCollectionsAndFluentRows()
    {
        var nested = new Collection(new object[] { new Fluent(new { name = "Taylor" }) });
        var result = new Collection(new object[] { nested }).ToDictionary();
        var list = Assert.IsType<Dictionary<string, object?>>(result["0"]);
        var row = Assert.IsType<Dictionary<string, object?>>(list["0"]);
        Assert.Equal("Taylor", row["name"]);
    }

    private sealed class JsonProjection : Collection
    {
        public int Calls { get; private set; }
        public override object JsonSerialize()
        {
            Calls++;
            return new Dictionary<string, object?> { ["foo"] = "bar", ["baz"] = "qux" };
        }
    }

    [Fact]
    public void CollectionJsonUsesTheProjectionForCompactPrettyAndStringOutput()
    {
        var rows = new JsonProjection();
        const string compact = """{"foo":"bar","baz":"qux"}""";
        Assert.Equal(compact, rows.ToJson());
        Assert.Equal(compact, rows.ToString());
        Assert.Equal("{\n    \"foo\": \"bar\",\n    \"baz\": \"qux\"\n}", rows.ToPrettyJson().ReplaceLineEndings("\n"));
        Assert.Equal(3, rows.Calls);
    }

    [Fact]
    public void CollectionJsonPreservesNestedListsAndKeyedObjects()
    {
        var rows = new Collection(new object[] { new Collection(new[] { "foo" }),
            new Fluent(new { name = "Taylor" }), new JsonProjection() });
        Assert.Equal("""[["foo"],{"name":"Taylor"},{"foo":"bar","baz":"qux"}]""", rows.ToJson());
        Assert.Equal("[]", new Collection().ToJson());
        Assert.Equal("""{"1":"bar"}""", new Collection(new[] { "foo", "bar" }).Skip(1).ToJson());
    }

    [Fact]
    public void RandomReturnsASingleValueOrASampleOfTheRequestedSize()
    {
        var rows = Collection.Range(1, 6);
        Assert.InRange(Assert.IsType<int>(rows.Random()), 1, 6);
        foreach (var count in new[] { 0, 1, 2 })
        {
            var sample = rows.Random(count);
            Assert.Equal(count, sample.Count);
            Assert.Equal(count, sample.All().Values.Distinct().Count());
            Assert.All(sample, entry => Assert.InRange(Assert.IsType<int>(entry.Value), 1, 6));
            Assert.Equal(count, rows.Random(count.ToString()).Count);
        }
        Assert.Empty(new Collection().Random("0"));
        Assert.Empty(new Collection().Random(0));
        Assert.Throws<ArgumentException>(() => rows.Random(7));
        Assert.Throws<ArgumentException>(() => new Collection().Random());
    }

    [Fact]
    public void RandomSupportsComputedSampleSizesAndOriginalKeys()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["a"] = 1, ["b"] = 2, ["c"] = 3 });
        Assert.Equal(rows.ToArray(), rows.Random(items => Math.Min(10, items.Count), preserveKeys: true).ToArray());
        var sample = rows.Random(items => items.Count - 1, preserveKeys: true);
        Assert.Equal(2, sample.Count);
        Assert.All(sample, pair => Assert.Equal(rows.Get(pair.Key), pair.Value));
        var shuffled = rows.Shuffle();
        Assert.Equal(new[] { "0", "1", "2" }, shuffled.All().Keys);
        Assert.Equal(new[] { 1, 2, 3 }, shuffled.All().Values.Cast<int>().Order());
        Assert.Equal(new[] { "a", "b", "c" }, rows.All().Keys);
    }

    [Fact]
    public void RecursiveMergeCollectsCollidingValuesAndAppendsNestedLists()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["name"] = "Hello", ["id"] = 1,
            ["meta"] = new Dictionary<string, object?> { ["tags"] = new[] { "a", "b" }, ["roles"] = "admin" } });
        var extra = new Collection(new Dictionary<string, object?> { ["id"] = 2,
            ["meta"] = new Dictionary<string, object?> { ["tags"] = new[] { "c" }, ["roles"] = "editor" } });
        var merged = rows.MergeRecursive(extra);
        Assert.Equal("Hello", merged.Get("name"));
        Assert.Equal(new object?[] { 1, 2 }, Assert.IsType<object?[]>(merged.Get("id")));
        var meta = Assert.IsType<Dictionary<string, object?>>(merged.Get("meta"));
        Assert.Equal(new object?[] { "a", "b", "c" }, Assert.IsType<object?[]>(meta["tags"]));
        Assert.Equal(new object?[] { "admin", "editor" }, Assert.IsType<object?[]>(meta["roles"]));
        Assert.Equal(1, rows.MergeRecursive(null).Get("id"));
        Assert.Equal(1, rows.Get("id"));
    }

    [Fact]
    public void RecursiveMergeKeepsNullValuesAndAppendsNumericKeys()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["nullable"] = null, ["8"] = "old" });
        var merged = rows.MergeRecursive(new Dictionary<string, object?> { ["nullable"] = null, ["8"] = "new" });
        Assert.Equal(new object?[] { null, null }, Assert.IsType<object?[]>(merged.Get("nullable")));
        Assert.Equal("old", merged.Get("0"));
        Assert.Equal("new", merged.Get("1"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RecursiveReplacementOverwritesNestedIndicesAndKeepsUnspecifiedEntries(bool useCollection)
    {
        var rows = new Collection(new object[] { "a", "b", new[] { "c", "d" } });
        var replacements = new Dictionary<string, object?> { ["0"] = "z",
            ["2"] = new Dictionary<string, object?> { ["1"] = "e" }, ["3"] = "f" };
        var result = rows.ReplaceRecursive(useCollection ? new Collection(replacements) : replacements);
        Assert.Equal(new[] { "0", "1", "2", "3" }, result.All().Keys);
        Assert.Equal("z", result.Get("0"));
        Assert.Equal("b", result.Get("1"));
        Assert.Equal(new object?[] { "c", "e" }, Assert.IsType<object?[]>(result.Get("2")));
        Assert.Equal("f", result.Get("3"));
        Assert.Equal(new object?[] { "c", "d" }, Assert.IsType<object?[]>(rows.Get("2")));
        var copy = rows.ReplaceRecursive(null);
        Assert.Equal(rows.All().Keys, copy.All().Keys);
        Assert.Equal(new object?[] { "c", "d" }, Assert.IsType<object?[]>(copy.Get("2")));
    }

    [Fact]
    public void RecursiveReplacementRetainsSparseAndNamedKeys()
    {
        var rows = new Collection(new object[] { new[] { "a" } });
        var extra = new Dictionary<string, object?> { ["4"] = "b", ["name"] = null };
        var result = rows.ReplaceRecursive(new object[] { extra });
        var nested = Assert.IsType<Dictionary<string, object?>>(result.Get("0"));
        Assert.Equal(new[] { "0", "4", "name" }, nested.Keys);
        Assert.Null(nested["name"]);
    }

    [Fact]
    public void AssociativeSetOperationsRequireBothAKeyAndAValueMatch()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["a"] = "green", ["b"] = "brown", ["c"] = "blue", ["0"] = "red" });
        var other = new Collection(new Dictionary<string, object?> { ["a"] = "green", ["b"] = "yellow", ["0"] = "blue", ["1"] = "red" });
        Assert.Equal(KeyValuePair.Create<string, object?>("a", "green"), Assert.Single(rows.IntersectAssoc(other)));
        Assert.Equal(new[] { "b", "c", "0" }, rows.DiffAssoc(other).All().Keys);
        Assert.Empty(rows.IntersectAssoc(null));
        Assert.Equal(rows.ToArray(), rows.DiffAssoc(null).ToArray());
    }

    [Fact]
    public void AssociativeSetComparatorsApplyOnlyToKeys()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["a"] = "green", ["b"] = "brown", ["c"] = "blue", ["0"] = "red" });
        var other = new Collection(new Dictionary<string, object?> { ["a"] = "GREEN", ["B"] = "brown", ["0"] = "yellow", ["1"] = "red" });
        Comparison<string> compare = StringComparer.OrdinalIgnoreCase.Compare;
        Assert.Equal(rows.ToArray(), rows.DiffAssoc(other).ToArray());
        Assert.Equal(KeyValuePair.Create<string, object?>("b", "brown"), Assert.Single(rows.IntersectAssocUsing(other, compare)));
        Assert.Equal(new[] { "a", "c", "0" }, rows.DiffAssocUsing(other, compare).All().Keys);
        Assert.Empty(rows.IntersectAssocUsing(null, compare));
    }

    [Fact]
    public void ValueSetOperationsIgnoreKeysAndKeepEveryMatchingOccurrence()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["id"] = 1, ["first_word"] = "Hello", ["again"] = "Hello" });
        var other = new Collection(new Dictionary<string, object?> { ["different_key"] = "Hello", ["last_word"] = "World" });
        Assert.Equal(new[] { "first_word", "again" }, rows.Intersect(other).All().Keys);
        Assert.Equal(KeyValuePair.Create<string, object?>("id", 1), Assert.Single(rows.Diff(other)));
        Assert.Empty(rows.Intersect(null));
        Assert.Equal(rows.ToArray(), rows.Diff(null).ToArray());
        Assert.Equal("id", Assert.Single(rows.Intersect(new[] { "1" })).Key);
        Assert.Empty(rows.Intersect(new[] { "01" }));
    }

    [Fact]
    public void CustomValueComparisonsCanMatchCaseInsensitively()
    {
        var rows = new Collection(new[] { "green", "brown", "blue" });
        var other = new Collection(new[] { "GREEN", "brown", "yellow" });
        static int Compare(object? a, object? b) => StringComparer.OrdinalIgnoreCase.Compare((string?)a, (string?)b);
        Assert.Equal(new[] { "green", "brown" }, rows.IntersectUsing(other, Compare).All().Values);
        Assert.Equal("blue", Assert.Single(rows.DiffUsing(other, Compare)).Value);
        Assert.Equal(new[] { "green", "blue" }, rows.Diff(other).All().Values);
        Assert.Empty(rows.IntersectUsing(null, Compare));
        Assert.Equal(rows.ToArray(), rows.DiffUsing(null, Compare).ToArray());
    }

    [Fact]
    public void KeyIntersectionKeepsMatchingSourceEntriesRegardlessOfTheirValues()
    {
        var people = new Collection(new Dictionary<string, object?> { ["name"] = "taylor", ["family"] = "otwell", ["age"] = 26 });
        var other = new Dictionary<string, object?> { ["height"] = 180, ["family"] = "moharami", ["name"] = "amir" };
        Assert.Equal(new[] { "name", "family" }, people.IntersectByKeys(other).All().Keys);
        Assert.Equal(new[] { "taylor", "otwell" }, people.IntersectByKeys(new Collection(other)).All().Values);
        Assert.Empty(people.IntersectByKeys(null));
    }

    [Fact]
    public void KeyDifferenceSupportsExactAndCustomComparisons()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["id"] = 1, ["first_word"] = "Hello" });
        var other = new Collection(new Dictionary<string, object?> { ["ID"] = 123, ["foo_bar"] = "Hello" });
        Assert.Equal(rows.ToArray(), rows.DiffKeys(other).ToArray());
        Assert.Equal(new[] { "first_word" }, rows.DiffKeysUsing(other, StringComparer.OrdinalIgnoreCase.Compare).All().Keys);
        Assert.Equal(new[] { "first_word" }, rows.DiffKeys(new { id = 123 }).All().Keys);
        Assert.Equal(rows.ToArray(), rows.DiffKeys(null).ToArray());
    }

    private sealed class WrappedCollection(object entries) : Collection(entries);

    [Fact]
    public void WrapPreservesArraysAndCollectionsAndTreatsOtherObjectsAsSingleEntries()
    {
        Assert.Empty(Collection.Wrap(null));
        Assert.Equal("foo", Assert.Single(Collection.Wrap("foo")).Value);
        Assert.Equal("foo", Assert.Single(Collection.Wrap(new[] { "foo" })).Value);
        var row = new { Name = "foo" };
        Assert.Same(row, Assert.Single(Collection.Wrap(row)).Value);
        var source = new Collection(new Dictionary<string, object?> { ["name"] = "foo" });
        Assert.Equal(source.ToArray(), Collection.Wrap(source).ToArray());
        var derived = Collection.Wrap(source, entries => new WrappedCollection(entries));
        Assert.Equal(source.ToArray(), derived.ToArray());
    }

    [Fact]
    public void UnwrapExtractsCollectionItemsAndCollectCreatesAnIndependentBaseCollection()
    {
        var values = new[] { "foo" };
        Assert.Same(values, Collection.Unwrap(values));
        Assert.Equal("foo", Collection.Unwrap("foo"));
        var source = new WrappedCollection(new Dictionary<string, object?> { ["a"] = 1, ["b"] = 2, ["c"] = 3 });
        Assert.Equal(source.All(), Assert.IsType<Dictionary<string, object?>>(Collection.Unwrap(source)));
        var copy = Assert.IsType<Collection>(source.Collect());
        Assert.Equal(source.ToArray(), copy.ToArray());
        copy.Forget("a");
        Assert.True(source.Has("a"));
    }

    [Fact]
    public void SortKeysOrdersNamedEntriesWithoutChangingTheirValuesOrSourceOrder()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["b"] = "dayle", ["a"] = "taylor" });
        var ascending = rows.SortKeys();
        Assert.Equal(new[] { "a", "b" }, ascending.All().Keys);
        Assert.Equal(new[] { "taylor", "dayle" }, ascending.All().Values);
        Assert.Equal(rows.ToArray(), ascending.SortKeysDesc().ToArray());
        Assert.Equal(new[] { "b", "a" }, rows.All().Keys);

        var mixedCase = new Collection(new Dictionary<string, object?> { ["B"] = "dayle", ["a"] = "taylor" });
        Assert.Equal(new[] { "a", "B" }, mixedCase.SortKeysUsing(StringComparer.OrdinalIgnoreCase.Compare).All().Keys);
    }

    [Fact]
    public void SortKeysComparesNumericKeysByValueAndKeepsTiesStable()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["10"] = 0, ["02"] = 1, ["2"] = 2, ["-3"] = 3 });
        Assert.Equal(new[] { "-3", "02", "2", "10" }, rows.SortKeys().All().Keys);
        Assert.Equal(new[] { "10", "02", "2", "-3" }, rows.SortKeysDesc().All().Keys);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void MultiplyRepeatsWholeRowsInOrder(int multiplier)
    {
        var nested = new Dictionary<string, object?> { ["tags"] = new[] { "a", "b" }, ["0"] = "admin" };
        var rows = new Collection(new Dictionary<string, object?> { ["name"] = "Hello", ["9"] = 1, ["row"] = nested });
        var result = rows.Multiply(multiplier);
        Assert.Equal(3 * Math.Max(0, multiplier), result.Count);
        Assert.Equal(Enumerable.Range(0, result.Count).Select(i => i.ToString()), result.All().Keys);
        for (var i = 0; i < multiplier; i++)
        {
            var values = result.Slice(i * 3, 3).All().Values.ToArray();
            Assert.Equal("Hello", values[0]);
            Assert.Equal(1, values[1]);
            var row = Assert.IsType<Dictionary<string, object?>>(values[2]);
            Assert.Equal("admin", row["0"]);
            Assert.Equal(new object?[] { "a", "b" }, Assert.IsType<object?[]>(row["tags"]));
        }
        Assert.Equal(3, rows.Count);
    }

    [Fact]
    public void SpliceRemovesTheRequestedRangeAndReturnsItsEntries()
    {
        var rows = new Collection(new[] { "foo", "baz" });
        Assert.Equal("baz", Assert.Single(rows.Splice(1)).Value);
        Assert.Equal("foo", Assert.Single(rows).Value);
        foreach (var replacement in new object[] { "bar", new[] { "bar" }, new Collection(new[] { "bar" }) })
        {
            rows = new Collection(new[] { "foo", "baz" });
            Assert.Empty(rows.Splice(1, 0, replacement));
            Assert.Equal(new[] { "foo", "bar", "baz" }, rows.All().Values);
            Assert.Equal("baz", Assert.Single(rows.Splice(2, 1, "end")).Value);
            Assert.Equal(new[] { "foo", "bar", "end" }, rows.All().Values);
        }
    }

    [Fact]
    public void SpliceHandlesNegativeBoundsAndReindexesNumericKeysOnBothSides()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["5"] = "a", ["name"] = "b", ["9"] = "c", ["12"] = "d" });
        var removed = rows.Splice(-3, -1, new Dictionary<string, object?> { ["ignored"] = "replacement" });
        Assert.Equal(new[] { "name", "0" }, removed.All().Keys);
        Assert.Equal(new[] { "b", "c" }, removed.All().Values);
        Assert.Equal(new[] { "0", "1", "2" }, rows.All().Keys);
        Assert.Equal(new[] { "a", "replacement", "d" }, rows.All().Values);
    }

    [Fact]
    public void PopRemovesFromTheEndAndReturnsMultipleValuesInRemovalOrder()
    {
        var rows = new Collection(new[] { "foo", "bar", "baz" });
        Assert.Empty(Assert.IsType<Collection>(rows.Pop(-1)));
        Assert.Equal(new[] { "baz", "bar" }, Assert.IsType<Collection>(rows.Pop(2)).All().Values);
        Assert.Equal("foo", rows.Pop());
        Assert.Null(rows.Pop());
        var shortRows = new Collection(new[] { "foo", "bar" });
        Assert.Equal(new[] { "bar", "foo" }, Assert.IsType<Collection>(shortRows.Pop(6)).All().Values);
    }

    [Fact]
    public void ShiftRemovesFromTheFrontAndReindexesRemainingNumericKeys()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["4"] = "foo", ["name"] = "bar", ["8"] = "baz" });
        Assert.Throws<ArgumentOutOfRangeException>(() => rows.Shift(-1));
        Assert.Empty(Assert.IsType<Collection>(rows.Shift(0)));
        Assert.Equal("foo", rows.Shift());
        Assert.Equal(new[] { "name", "0" }, rows.All().Keys);
        Assert.Equal(new[] { "bar", "baz" }, Assert.IsType<Collection>(rows.Shift(6)).All().Values);
        Assert.Null(rows.Shift());
        Assert.Empty(Assert.IsType<Collection>(rows.Shift(2)));
    }

    [Fact]
    public void SumSupportsWholeValuesNestedFieldsAndSelectors()
    {
        var rows = new Collection(new[] { new { meta = new { foo = 50 } }, new { meta = new { foo = 50 } } });
        Assert.Equal(100L, rows.Sum("meta.foo"));
        Assert.Equal(100L, rows.Sum(_ => 50));
        Assert.Equal(1L, rows.Sum((_, key) => key));
        Assert.Equal(15L, Collection.Range(1, 5).Sum());
        Assert.Equal(0L, new Collection().Sum("foo"));
        Assert.IsType<double>(new Collection(new object[] { long.MaxValue, 1 }).Sum());
    }

    [Fact]
    public void AverageExcludesMissingAndNullFieldsAndPreservesTheNumericResultType()
    {
        var rows = new Collection(new object[] { new { foo = "4" },
            new Dictionary<string, object?> { ["foo"] = "2" }, new { foo = (int?)null }, new { other = 1 } });
        Assert.Equal(3L, rows.Average("foo"));
        Assert.Equal(3L, Collection.Range(1, 5).Average(value => value));
        Assert.Equal(1.5, Collection.Range(1, 2).Average());
        Assert.Equal(0L, new Collection(new[] { 0 }).Average());
        Assert.Null(new Collection().Average());
        Assert.Null(rows.Average("missing"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EmptyCallbacksRunOnlyOnEmptyCollections(bool useUnless)
    {
        var names = new Collection(new[] { "michael", "tom" });
        Collection Apply(Collection rows, Func<Collection, Collection?> callback, Func<Collection, Collection?>? other = null) =>
            useUnless ? rows.UnlessNotEmpty(callback, other) : rows.WhenEmpty(callback, other);
        Assert.Same(names, Apply(names, _ => throw new InvalidOperationException()));
        var added = Apply(new(), rows => rows.Concat(new[] { "adam" }));
        Assert.Equal("adam", Assert.Single(added).Value);
        var fallback = Apply(names, _ => throw new InvalidOperationException(), rows => rows.Concat(new[] { "taylor" }));
        Assert.Equal(new[] { "michael", "tom", "taylor" }, fallback.All().Values);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NonemptyCallbacksRunOnlyOnCollectionsWithEntries(bool useUnless)
    {
        var empty = new Collection();
        var names = new Collection(new[] { "michael", "tom" });
        Collection Apply(Collection rows, Func<Collection, Collection?> callback, Func<Collection, Collection?>? other = null) =>
            useUnless ? rows.UnlessEmpty(callback, other) : rows.WhenNotEmpty(callback, other);
        Assert.Same(empty, Apply(empty, _ => throw new InvalidOperationException()));
        var added = Apply(names, rows => rows.Concat(new[] { "adam" }), _ => throw new InvalidOperationException());
        Assert.Equal(new[] { "michael", "tom", "adam" }, added.All().Values);
        Assert.Same(names, Apply(names, _ => null));
    }

    [Fact]
    public void WhenPassesTheConditionToTheSelectedCallback()
    {
        var names = new Collection(new[] { "michael", "tom" });
        var added = names.When("adam", (rows, name) => rows.Concat(new[] { name }));
        Assert.Equal(new[] { "michael", "tom", "adam" }, added.All().Values);
        Assert.Same(names, names.When(false, (_, _) => throw new InvalidOperationException()));
        var fallback = names.When("0", (_, _) => throw new InvalidOperationException(),
            (rows, _) => rows.Concat(new[] { "taylor" }));
        Assert.Equal(new[] { "michael", "tom", "taylor" }, fallback.All().Values);
        Assert.Same(names, names.When(true, (_, _) => null));
    }

    [Fact]
    public void UnlessRunsTheCallbackForFalsyConditionsAndTheDefaultForTruthyOnes()
    {
        var names = new Collection(new[] { "michael", "tom" });
        var added = names.Unless(false, (rows, _) => rows.Concat(new[] { "caleb" }));
        Assert.Equal(new[] { "michael", "tom", "caleb" }, added.All().Values);
        Assert.Same(names, names.Unless(true, (_, _) => throw new InvalidOperationException()));
        var fallback = names.Unless("taylor", (_, _) => throw new InvalidOperationException(),
            (rows, name) => rows.Concat(new[] { name }));
        Assert.Equal(new[] { "michael", "tom", "taylor" }, fallback.All().Values);
    }

    [Theory]
    [InlineData("dictionary")]
    [InlineData("collection")]
    [InlineData("object")]
    public void SelectFieldsProjectsEachRowAndPreservesItsOuterKey(string shape)
    {
        object Row(string first, string last, string email)
        {
            var fields = new Dictionary<string, object?> { ["first"] = first, ["last"] = last, ["email"] = email };
            return shape switch { "dictionary" => fields, "collection" => new Collection(fields), _ => new { first, last, email } };
        }
        var rows = new Collection(new Dictionary<string, object?> {
            ["a"] = Row("Taylor", "Otwell", "taylor@example.com"),
            ["b"] = Row("Jess", "Archer", "jess@example.com")
        });
        Assert.Equal(rows.All(), rows.SelectFields(null).All());
        var names = rows.SelectFields("first", "missing");
        Assert.Equal(new[] { "a", "b" }, names.All().Keys);
        Assert.Equal(KeyValuePair.Create<string, object?>("first", "Taylor"),
            Assert.Single(Assert.IsType<Dictionary<string, object?>>(names.Get("a"))));
        var selected = rows.SelectFieldsFrom(new Collection(new[] { "first", "email" }));
        Assert.Equal(new Dictionary<string, object?> { ["first"] = "Jess", ["email"] = "jess@example.com" },
            Assert.IsType<Dictionary<string, object?>>(selected.Get("b")));
    }

    [Fact]
    public void PrependInsertsAtTheFrontAndDistinguishesAnOmittedKey()
    {
        var rows = new Collection(new[] { "one", "two", "three", "four" });
        Assert.Same(rows, rows.Prepend("zero"));
        Assert.Equal(new[] { "zero", "one", "two", "three", "four" }, rows.All().Values);
        var named = new Collection(new Dictionary<string, object?> { ["one"] = 1, ["two"] = 2 });
        named.Prepend(0, "zero");
        Assert.Equal(new[] { "zero", "one", "two" }, named.All().Keys);
        named.Prepend(1, null).Prepend(2, "");
        Assert.Equal(new[] { "", "zero", "one", "two" }, named.All().Keys);
        Assert.Equal(2, named.First());
    }

    [Fact]
    public void UnshiftKeepsArgumentOrderAndCanInsertANestedArrayAsOneEntry()
    {
        var rows = new Collection(new[] { 4, 5, 6 });
        Assert.Same(rows, rows.Unshift((object)new[] { "a", "b", "c" }));
        rows.Unshift("Jonny", "from", "Laroe").Unshift();
        var values = rows.All().Values.ToArray();
        Assert.Equal(new object?[] { "Jonny", "from", "Laroe" }, values[..3]);
        Assert.Equal(new object?[] { "a", "b", "c" }, Assert.IsType<object?[]>(values[3]));
        Assert.Equal(new object?[] { 4, 5, 6 }, values[4..]);
    }

    [Fact]
    public void ForgetRemovesLiteralKeysAndKeepsTheRemainingEntriesInPlace()
    {
        var indexed = new Collection(new[] { "foo", "bar", "baz" });
        Assert.Same(indexed, indexed.Forget("0", "2"));
        Assert.Equal(KeyValuePair.Create<string, object?>("1", "bar"), Assert.Single(indexed));

        var named = new Collection(new Dictionary<string, object?> {
            ["name"] = "taylor", ["foo"] = "bar", ["baz"] = "qux"
        });
        named.Forget("foo").Forget("missing");
        Assert.Equal(new[] { "name", "baz" }, named.All().Keys);
        named.ForgetFrom(new Collection(new[] { "foo", "baz" }));
        Assert.Equal(KeyValuePair.Create<string, object?>("name", "taylor"), Assert.Single(named));
    }

    [Fact]
    public void ForgetAcceptsACollectionOfNumericKeysAndTreatsDotsLiterally()
    {
        var indexed = new Collection(new[] { "foo", "bar", "baz" });
        indexed.ForgetFrom(new Collection(new[] { 0, 2 }));
        Assert.Equal("1", Assert.Single(indexed).Key);

        var rows = new Collection(new Dictionary<string, object?> {
            ["a.b"] = 1, ["a"] = new Dictionary<string, object?> { ["b"] = 2 }
        });
        rows.Forget("a.b").Forget("a.b");
        Assert.Equal(2, rows.Pull("a.b"));
    }

    [Fact]
    public void PullReturnsAndRemovesTheEntryWithoutReindexing()
    {
        var rows = new Collection(new[] { "foo", "bar" });
        Assert.Null(rows.Pull("-1"));
        Assert.Null(rows.Pull("2"));
        Assert.Equal("foo", rows.Pull("0"));
        Assert.Equal("1", Assert.Single(rows).Key);
        Assert.Equal("bar", rows.Pull("1"));
        Assert.Empty(rows);
        Assert.Equal("fallback", rows.Pull("0", "fallback"));
    }

    [Fact]
    public void PullTraversesAndMutatesNestedCollections()
    {
        var leaf = new Collection(new Dictionary<string, object?> { ["bar"] = "baz", ["test"] = "value" });
        var middle = new Collection(new object[] { "value", leaf });
        var rows = new Collection(new object[] { middle, "bar" });
        Assert.Equal("value", rows.Pull("0.1.test"));
        Assert.Same(middle, rows.Get("0"));
        Assert.Same(leaf, middle.Get("1"));
        Assert.Equal(KeyValuePair.Create<string, object?>("bar", "baz"), Assert.Single(leaf));
        Assert.Equal("bar", rows.Get("1"));
    }

    [Fact]
    public void TransformReplacesValuesOnTheSameCollectionAndPreservesKeys()
    {
        var names = new Collection(new Dictionary<string, object?> { ["first"] = "taylor", ["last"] = "otwell" });
        var result = names.Transform((name, key) => key + "-" + new string(((string)name!).Reverse().ToArray()));
        Assert.Same(names, result);
        Assert.Equal(new Dictionary<string, object?> { ["first"] = "first-rolyat", ["last"] = "last-llewto" }, names.All());
    }

    [Fact]
    public void TransformCommitsTheReplacementAfterEveryCallbackSucceeds()
    {
        var rows = new Collection(new[] { 1, 2 });
        Assert.Throws<InvalidOperationException>(() => rows.Transform(value =>
            Equals(value, 2) ? throw new InvalidOperationException() : 10));
        Assert.Equal(new object?[] { 1, 2 }, rows.All().Values);
    }

    [Theory]
    [InlineData(4, new[] { 1, 2, 3, 0 })]
    [InlineData(-4, new[] { 0, 1, 2, 3 })]
    [InlineData(2, new[] { 1, 2, 3 })]
    [InlineData(-2, new[] { 1, 2, 3 })]
    public void PadExtendsEitherEndWithoutTruncating(int size, int[] expected)
    {
        var rows = new Collection(new[] { 1, 2, 3 });
        Assert.Equal(expected, rows.Pad(size, 0).All().Values.Cast<int>());
        Assert.Equal(3, rows.Count);
    }

    [Fact]
    public void PadRetainsNamedKeysAndRenumbersNumericKeysWhenExtending()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["8"] = "a", ["name"] = "b" });
        Assert.Equal(new[] { "8", "name" }, rows.Pad(2, null).All().Keys);
        var padded = rows.Pad(-4, null).All();
        Assert.Equal(new[] { "0", "1", "2", "name" }, padded.Keys);
        Assert.Equal(new object?[] { null, null, "a", "b" }, padded.Values);
    }

    [Theory]
    [InlineData(1, 33.33)]
    [InlineData(2, 50.0)]
    [InlineData(3, 16.67)]
    [InlineData(5, 0.0)]
    public void PercentageCountsTheShareOfMatchingEntries(int target, double expected)
    {
        var rows = new Collection(new[] { 1, 1, 2, 2, 2, 3 });
        Assert.Equal(expected, rows.Percentage(value => Equals(value, target)));
    }

    [Fact]
    public void PercentageSupportsNestedRowsKeysAndPrecision()
    {
        var rows = new Collection(new[] { "foo", "bar", "bar", "baz" }
            .Select(foo => new Dictionary<string, object?> { ["foo"] = foo }));
        double? Share(string field) => rows.Percentage(row => Equals(((Dictionary<string, object?>)row!)["foo"], field));
        Assert.Equal(25.0, Share("foo"));
        Assert.Equal(50.0, Share("bar"));
        Assert.Equal(25.0, Share("baz"));
        Assert.Equal(0.0, Share("test"));
        Assert.Equal(30.0, rows.Percentage((_, key) => key == "0", precision: -1));
        Assert.Equal(13.0, Collection.Range(1, 8).Percentage(value => Equals(value, 1), precision: 0));
        Assert.Null(new Collection().Percentage(_ => throw new InvalidOperationException()));
    }

    [Fact]
    public void NeighborsUseTheFirstMatchingValueInIterationOrder()
    {
        var rows = new Collection(new Dictionary<string, object?> {
            ["0"] = 1, ["1"] = 2, ["2"] = 3, ["3"] = 4, ["4"] = 2, ["5"] = 5,
            ["name"] = "taylor", ["framework"] = "laravel"
        });
        Assert.Equal(1, rows.Before("2"));
        Assert.Equal(3, rows.After(2));
        Assert.Equal(5, rows.BeforeBy(value => value is string));
        Assert.Equal("laravel", rows.AfterBy((_, key) => key == "name"));
        Assert.Equal("taylor", rows.Before("laravel"));
        Assert.Null(rows.Before(1));
        Assert.Null(rows.After("laravel"));
        Assert.Null(rows.Before("name"));
        Assert.Null(rows.After("name"));
        Assert.Null(rows.BeforeBy(_ => false));
        Assert.Null(rows.AfterBy(_ => false));
    }

    [Fact]
    public void StrictNeighborsDistinguishNumbersBooleansStringsAndArrays()
    {
        var rows = new Collection(new object[] { false, 0, 1, Array.Empty<object>(), "" });
        Assert.Null(rows.Before("1", strict: true));
        Assert.Null(rows.After("1", strict: true));
        Assert.Equal(false, rows.Before(0, strict: true));
        Assert.Equal(0, rows.After(false, strict: true));
        Assert.Equal(1, rows.Before(Array.Empty<object>(), strict: true));
        Assert.Equal("", rows.After(Array.Empty<object>(), strict: true));
    }

    [Fact]
    public void ValueReadsTheFirstRowContainingTheRequestedPath()
    {
        var rows = new Collection(new[] {
            new { id = 1, name = "Hello", pivot = new { value = "foo" } },
            new { id = 2, name = "World", pivot = new { value = "bar" } }
        });
        var second = rows.WhereIn("id", 2);
        Assert.Equal("Hello", rows.Value("name"));
        Assert.Equal("World", second.Value("name"));
        Assert.Equal(new { value = "foo" }, rows.Value("pivot"));
        Assert.Equal("foo", rows.Value("pivot.value"));
        Assert.Equal("bar", second.Value("pivot.value"));
    }

    [Fact]
    public void ValueSkipsMissingFieldsAndStopsAtAnExplicitNull()
    {
        var rows = new Collection(new object[] { new { id = 1 },
            new Dictionary<string, object?> { ["name"] = null }, new { name = "later" } });
        Assert.Null(rows.Value("name", "fallback"));
        Assert.Equal("fallback", rows.Value("missing", "fallback"));
        Assert.Equal("later", rows.WhereNotNull("name").Value("name"));
    }

    [Fact]
    public void InclusionFiltersCompareFieldValuesAndKeepTheOriginalRows()
    {
        var rows = new Collection(new object[] { new { v = 1 }, new { v = 2 }, new { v = 3 }, new { v = "3" }, new { v = 4 } });
        var candidates = new[] { 1, 3 };
        Assert.Equal(new[] { "0", "2", "3" }, rows.WhereIn("v", candidates).All().Keys);
        Assert.Equal(new[] { "0", "2" }, rows.WhereIn("v", candidates, strict: true).All().Keys);
        Assert.Equal(new[] { "1", "4" }, rows.WhereNotIn("v", candidates).All().Keys);
        Assert.Equal(new[] { "1", "3", "4" }, rows.WhereNotIn("v", candidates, strict: true).All().Keys);
        Assert.Empty(rows.WhereIn("v", 2).WhereIn("v", candidates));
        Assert.Equal("0", Assert.Single(rows.WhereIn("v", 1).WhereIn("v", candidates)).Key);
        Assert.Equal("4", Assert.Single(rows.WhereNotIn("v", 2).WhereNotIn("v", candidates)).Key);
    }

    [Fact]
    public void InclusionFiltersAcceptCollectionValuesAndNestedFields()
    {
        var rows = new Collection(new[] { new { user = new { id = 3 } }, new { user = new { id = 4 } } });
        var candidates = new Collection(new { allowed = "3" });
        Assert.Same(rows.First(), Assert.Single(rows.WhereIn("user.id", candidates)).Value);
        Assert.Equal(rows.All(), rows.WhereNotIn("user.id", Array.Empty<int>()).All());
    }

    [Fact]
    public void NullFiltersDistinguishNullFromOtherFalsyValues()
    {
        var rows = new Collection(new object?[] { 1, null, 3, "null", false, true });
        Assert.Equal(new Dictionary<string, object?> { ["1"] = null }, rows.WhereNull().All());
        Assert.Equal(new[] { "0", "2", "3", "4", "5" }, rows.WhereNotNull().All().Keys);
        Assert.Equal(new object?[] { 1, 3, "null", false, true }, rows.WhereNotNull().All().Values);
    }

    [Fact]
    public void NullFiltersReadNestedPathsAndPreserveCompleteRows()
    {
        var rows = new Collection(new object[] { new { user = new { name = "Taylor" } },
            new { user = new { name = (string?)null } }, new { user = new { name = "Bert" } },
            new { user = new { name = false } }, new { user = new { name = "" } }, new { missing = true } });
        Assert.Empty(rows.WhereNull());
        Assert.Equal(rows.All(), rows.WhereNotNull().All());
        Assert.Equal(new[] { "1", "5" }, rows.WhereNull("user.name").All().Keys);
        var present = rows.WhereNotNull("user.name");
        Assert.Equal(new[] { "0", "2", "3", "4" }, present.All().Keys);
        Assert.Same(rows.Get("3"), present.Get("3"));
    }

    [Fact]
    public void WhereInstanceOfMatchesAnySuppliedTypeAndKeepsKeys()
    {
        var rows = new Collection(new object?[] { "one", "two", new Collection(), "three", 4, null });
        Assert.Equal(new[] { "0", "1", "3" }, rows.WhereInstanceOf<string>().All().Keys);
        Assert.Equal(4, rows.WhereInstanceOf(typeof(string), typeof(int)).Count);
    }

    [Fact]
    public void EnsureAcceptsScalarsDerivedClassesAndAlternativeTypes()
    {
        var numbers = new Collection(new[] { 1, 2, 3 });
        Assert.Same(numbers, numbers.Ensure<int>());
        var errors = new Collection(new[] { new ArgumentException(), new InvalidOperationException() as Exception });
        Assert.Same(errors, errors.Ensure<Exception>());
        var mixed = new Collection(new object?[] { new InvalidOperationException(), 123 });
        Assert.Same(mixed, mixed.Ensure(typeof(Exception), typeof(int)));
        var error = Assert.Throws<InvalidOperationException>(() => numbers.Concat(new[] { "foo" }).Ensure<int>());
        Assert.Contains("Int32", error.Message);
        Assert.Contains("String", error.Message);
        Assert.Contains("'3'", error.Message);
        Assert.Throws<InvalidOperationException>(() => new Collection(new object?[] { null }).Ensure<string>());
    }

    [Fact]
    public void EveryChecksAllRowsByFieldOrPredicateAndAcceptsAnEmptyCollection()
    {
        var empty = new Collection();
        Assert.True(empty.Every("key", "value"));
        Assert.True(empty.Every(_ => throw new InvalidOperationException()));
        var rows = new Collection(new[] { new { age = 18 }, new { age = 20 }, new { age = 20 } });
        Assert.False(rows.Every("age", 18));
        Assert.True(rows.Every(row => new Fluent(row!).Integer("age") >= 18));
        Assert.False(rows.Every(row => new Fluent(row!).Integer("age") >= 20));
        Assert.True(new Collection(new object?[] { null, null }).Every(value => value is null));
        var active = new Collection(new[] { new { active = true }, new { active = true } });
        Assert.True(active.Every("active"));
        Assert.False(active.Concat(new[] { new { active = false } }).Every("active"));
    }

    [Fact]
    public void EverySuppliesOriginalKeysAndStopsOnTheFirstFailure()
    {
        var rows = new Collection(new { start = 1, stop = 2, unreachable = 3 });
        Assert.False(rows.Every((_, key) => key switch
        {
            "start" => true, "stop" => false, _ => throw new InvalidOperationException()
        }));
    }

    [Fact]
    public void MembershipChecksValuesUsingLooseOrStrictComparison()
    {
        var numbers = new Collection(new[] { 1, 3, 5 });
        Assert.True(numbers.Contains(1));
        Assert.True(numbers.Contains("1"));
        Assert.False(numbers.Contains("1", strict: true));
        Assert.True(numbers.DoesntContain(2));
        Assert.True(numbers.DoesntContain("2"));
        Assert.False(new Collection(new[] { "1" }).DoesntContain(1));
        var emptyValue = new Collection(new object?[] { null });
        foreach (var value in new object?[] { false, null, Array.Empty<object>(), 0, "" })
            Assert.True(emptyValue.Contains(value));
        var zero = new Collection(new[] { 0 });
        foreach (var value in new object?[] { 0, "0", false, null })
            Assert.False(zero.DoesntContain(value));
    }

    [Fact]
    public void MembershipCanMatchNestedFieldsAndKeyedPredicatesIncludingNull()
    {
        var rows = new Collection(new[] { new { meta = new { v = 1 } }, new { meta = new { v = 3 } } });
        Assert.True(rows.ContainsField("meta.v", "1"));
        Assert.False(rows.ContainsField("meta.v", "1", strict: true));
        Assert.False(rows.ContainsField("meta.v", 2));
        var nullable = new Collection(new Dictionary<string, object?> { [""] = null, ["next"] = 1 });
        Assert.True(nullable.Contains(null, strict: true));
        Assert.True(nullable.ContainsBy((value, key) => value is null && key == ""));
        Assert.False(nullable.ContainsBy((value, _) => value is string));
    }

    [Fact]
    public void SearchReturnsTheOriginalKeyOfTheFirstMatchingValue()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["0"] = 1, ["1"] = 2, ["2"] = 3, ["3"] = 4,
            ["4"] = 5, ["5"] = 2, ["6"] = 5, ["foo"] = "bar" });
        Assert.Equal("1", rows.Search(2));
        Assert.Equal("1", rows.Search("2"));
        Assert.Equal("foo", rows.Search("bar"));
        Assert.Equal("4", rows.SearchBy(value => value is int number && number > 4));
        Assert.Equal("foo", rows.SearchBy((value, key) => key == "foo" && value is string));
        Assert.Null(rows.Search(6));
        Assert.Null(rows.Search("foo"));
        Assert.Null(rows.SearchBy(_ => false));
    }

    [Fact]
    public void StrictSearchDistinguishesPrimitiveTypesAndComparesArraysByValue()
    {
        var rows = new Collection(new object?[] { false, 0, 1, Array.Empty<object>(), "", null });
        Assert.Null(rows.Search("false", strict: true));
        Assert.Null(rows.Search("1", strict: true));
        Assert.Equal("0", rows.Search(false, strict: true));
        Assert.Equal("1", rows.Search(0, strict: true));
        Assert.Equal("2", rows.Search(1, strict: true));
        Assert.Equal("3", rows.Search(Array.Empty<object>(), strict: true));
        Assert.Equal("4", rows.Search("", strict: true));
        Assert.Equal("5", rows.Search(null, strict: true));
    }

    [Fact]
    public void RejectRemovesMatchingValuesOrEntriesPassingThePredicate()
    {
        var rows = new Collection(new[] { "foo", "bar" });
        Assert.Equal("foo", Assert.Single(rows.RejectValue("bar")).Value);
        Assert.Equal("foo", Assert.Single(rows.Reject(value => Equals(value, "bar"))).Value);
        Assert.Equal(rows.All(), rows.RejectValue("baz").All());
        Assert.Equal(rows.All(), rows.Reject(value => Equals(value, "baz")).All());
        Assert.Equal("foo", Assert.Single(new Collection(new object?[] { "foo", null }).RejectValue(null)).Value);
        var named = new Collection(new { id = 1, primary = "foo", secondary = "bar" });
        Assert.Equal(new[] { "primary", "secondary" }, named.Reject((_, key) => key == "id").All().Keys);
        Assert.Equal(new[] { "primary", "secondary" }, named.RejectValue("1").All().Keys);
    }

    [Fact]
    public void RejectWithoutArgumentsRemovesTruthyEntriesAndPreservesKeys()
    {
        var rows = new Collection(new object?[] { false, true, new Collection(), 0 });
        Assert.Equal(new Dictionary<string, object?> { ["0"] = false, ["3"] = 0 }, rows.Reject().All());
        Assert.Empty(new Collection(new { a = true, b = true, c = true }).Reject());
    }

    [Fact]
    public void SoleReturnsTheOnlyMatchingItemIncludingNull()
    {
        var rows = new Collection(new[] { new { name = "foo" }, new { name = "bar" } });
        Assert.Same(rows.First(), rows.Sole("name", "foo"));
        Assert.Same(rows.Last(), rows.Sole((_, key) => key == "1"));
        Assert.Equal("bar", new Collection(new[] { "foo", "bar", "baz" }).Sole(value => Equals(value, "bar")));
        Assert.Null(new Collection(new object?[] { null }).Sole());
    }

    [Fact]
    public void SoleDistinguishesNoMatchesFromMultipleMatches()
    {
        var rows = new Collection(new[] { "foo", "bar", "bar" });
        Assert.Throws<KeyNotFoundException>(() => rows.Sole(value => Equals(value, "invalid")));
        Assert.Throws<KeyNotFoundException>(() => new Collection().Sole());
        var error = Assert.Throws<MultipleItemsFoundException>(() => rows.Sole(value => Equals(value, "bar")));
        Assert.Equal(2, error.Count);
        Assert.Equal(3, Assert.Throws<MultipleItemsFoundException>(() => rows.Sole()).Count);
    }

    [Fact]
    public void DuplicatesReportsLaterValuesWithTheirOriginalKeys()
    {
        var rows = new Collection(new object?[] { 1, 2, 1, "laravel", null, "laravel", "php", null });
        Assert.Equal(new Dictionary<string, object?> { ["2"] = 1, ["5"] = "laravel", ["7"] = null }, rows.Duplicates().All());
        var mixed = new Collection(new object?[] { 2, "2", Array.Empty<object>(), null });
        Assert.Equal(new[] { "1", "3" }, mixed.Duplicates().All().Keys);
        Assert.Empty(mixed.Duplicates(strict: true));
        var same = new Collection(new[] { "laravel" });
        var objects = new Collection(new[] { new Collection(new[] { "laravel" }), same, same });
        Assert.Equal(new[] { "1", "2" }, objects.Duplicates().All().Keys);
        Assert.Equal("2", Assert.Single(objects.Duplicates(strict: true)).Key);
    }

    [Fact]
    public void UniqueReturnsRowsWhileDuplicatesReturnsTheSelectedValues()
    {
        var rows = new Collection(new[] { new { id = "0", name = "first" }, new { id = "00", name = "second" },
            new { id = "0", name = "third" } });
        Assert.Same(rows.First(), Assert.Single(rows.Unique("id")).Value);
        Assert.Equal(new[] { "0", "1" }, rows.Unique("id", strict: true).All().Keys);
        Assert.Equal("0", Assert.Single(rows.Duplicates("id", strict: true)).Value);
        Assert.Equal(new[] { "0", "1" }, rows.Unique((_, key) => int.Parse(key) % 2).All().Keys);
        Assert.Equal(0, Assert.Single(rows.Duplicates((_, key) => int.Parse(key) % 2)).Value);
        var arrays = new Collection(new[] { new[] { 1, 2 }, new[] { 1, 2 }, new[] { 2, 3 } });
        Assert.Equal(new[] { "0", "2" }, arrays.Unique().All().Keys);
    }

    [Fact]
    public void ZipMakesOneCollectionPerPositionAndPadsShorterInputsWithNull()
    {
        var numbers = new Collection(new[] { 1, 2, 3 });
        var pairs = numbers.Zip(new Collection(new[] { 4, 5, 6 }));
        Assert.Equal(3, pairs.Count);
        Assert.Equal(new object?[] { 1, 4 }, Assert.IsType<Collection>(pairs.Get("0")).All().Values);
        Assert.Equal(new object?[] { 2, 5 }, Assert.IsType<Collection>(pairs.Get("1")).All().Values);
        Assert.Equal(new object?[] { 3, 6 }, Assert.IsType<Collection>(pairs.Get("2")).All().Values);
        var full = numbers.Zip(new[] { 4, 5, 6 }, new[] { 7, 8, 9 });
        Assert.Equal(new object?[] { 3, 6, 9 }, Assert.IsType<Collection>(full.Last()).All().Values);
        var padded = numbers.Zip(new[] { 4, 5, 6 }, new[] { 7 });
        Assert.Equal(new object?[] { 1, 4, 7 }, Assert.IsType<Collection>(padded.First()).All().Values);
        Assert.Equal(new object?[] { 2, 5, null }, Assert.IsType<Collection>(padded.Get("1")).All().Values);
        Assert.Equal(new object?[] { 3, 6, null }, Assert.IsType<Collection>(padded.Last()).All().Values);
        var longer = new Collection().Zip(new Dictionary<string, object?> { ["a"] = "foo" });
        Assert.Equal(new object?[] { null, "foo" }, Assert.IsType<Collection>(longer.First()).All().Values);
    }

    [Fact]
    public void CrossJoinBuildsOrderedProductsFromArraysAndKeyedCollections()
    {
        var numbers = new Collection(new[] { 1, 2 });
        var letters = new Collection(new Dictionary<string, object?> { ["first"] = "a", ["second"] = "b" });
        static string[] Products(Collection rows) =>
            rows.Select(pair => string.Join("-", Assert.IsType<object?[]>(pair.Value))).ToArray();
        var pairs = new[] { "1-a", "1-b", "2-a", "2-b" };
        Assert.Equal(pairs, Products(numbers.CrossJoin(new[] { "a", "b" })));
        Assert.Equal(pairs, Products(numbers.CrossJoin(letters)));
        Assert.Equal(new[] { "1-a-I", "1-a-II", "1-b-I", "1-b-II", "2-a-I", "2-a-II", "2-b-I", "2-b-II" },
            Products(numbers.CrossJoin(letters, new Collection(new[] { "I", "II" }))));
        Assert.Empty(numbers.CrossJoin(Array.Empty<int>()));
        Assert.Equal(new[] { "1", "2" }, Products(numbers.CrossJoin()));
    }

    [Fact]
    public void DotAndUndotConvertBetweenNestedAndDottedCollectionKeys()
    {
        var dotted = new Dictionary<string, object?> { ["name"] = "Taylor", ["meta.foo"] = "bar",
            ["meta.baz"] = "boom", ["meta.bam.boom"] = "bip" };
        var nested = new Collection(dotted).Undot();
        var meta = Assert.IsType<Dictionary<string, object?>>(nested.Get("meta"));
        Assert.Equal("Taylor", nested.Get("name"));
        Assert.Equal("bar", meta["foo"]);
        Assert.Equal("boom", meta["baz"]);
        Assert.Equal("bip", Assert.IsType<Dictionary<string, object?>>(meta["bam"])["boom"]);
        Assert.Equal(dotted, nested.Dot().All());
        var shallow = nested.Dot(1);
        Assert.Equal("bip", Assert.IsType<Dictionary<string, object?>>(shallow.Get("meta.bam"))["boom"]);
        Assert.False(shallow.Has("meta.bam.boom"));
    }

    [Fact]
    public void UndotRetainsNumericAndNamedSiblings()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["foo.0"] = "bar", ["foo.1"] = "baz", ["foo.baz"] = "boom" });
        var nested = Assert.IsType<Dictionary<string, object?>>(rows.Undot().Get("foo"));
        Assert.Equal(new[] { "0", "1", "baz" }, nested.Keys);
        Assert.Equal(rows.All(), rows.Undot().Dot().All());
    }

    [Fact]
    public void JoinUsesTheFinalSeparatorOnlyBetweenTheLastTwoItems()
    {
        var rows = new Collection(new[] { "a", "b", "c" });
        Assert.Equal("a, b, c", rows.Join(", "));
        Assert.Equal("a, b and c", rows.Join(", ", " and "));
        Assert.Equal("a and b", rows.Take(2).Join(", ", " and "));
        Assert.Equal("a", rows.Take(1).Join(", ", " and "));
        Assert.Equal("", new Collection().Join(", ", " and "));
        Assert.Equal("abc", rows.Join(""));
    }

    [Fact]
    public void ImplodeJoinsAFieldOrTheResultOfASelector()
    {
        var rows = new Collection(new[] { new { name = "taylor", email = "foo" }, new { name = "dayle", email = "bar" } });
        Assert.Equal("foobar", rows.Implode("email"));
        Assert.Equal("foo,bar", rows.Implode("email", ","));
        Assert.Equal("taylor-foo,dayle-bar", rows.Implode(row =>
        {
            var data = new Fluent(row!);
            return data.String("name") + "-" + data.String("email");
        }, ","));
        Assert.Equal("foo_bar", new Collection(new[] { new System.Text.StringBuilder("foo"),
            new System.Text.StringBuilder("bar") }).Join("_"));
    }

    [Theory]
    [InlineData(1, 5, "1,2,3,4,5")]
    [InlineData(-2, 2, "-2,-1,0,1,2")]
    [InlineData(-4, -2, "-4,-3,-2")]
    [InlineData(5, 1, "5,4,3,2,1")]
    [InlineData(2, -2, "2,1,0,-1,-2")]
    [InlineData(-2, -4, "-2,-3,-4")]
    public void RangeBuildsAscendingOrDescendingIntegerSequences(int from, int to, string expected)
    {
        Assert.Equal(expected, string.Join(",", Collection.Range(from, to).All().Values));
    }

    [Fact]
    public void RangeRespectsStepAndHandlesIntegerBoundaries()
    {
        Assert.Equal(new object?[] { 1, 3, 5 }, Collection.Range(1, 6, 2).All().Values);
        Assert.Equal(new object?[] { 5, 3, 1 }, Collection.Range(5, 1, -2).All().Values);
        Assert.Equal(int.MaxValue, Assert.Single(Collection.Range(int.MaxValue, int.MaxValue)).Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => Collection.Range(1, 3, 0));
    }

    [Fact]
    public void TimesUsesOneBasedValuesAndSkipsCallbacksForNonpositiveCounts()
    {
        Assert.Equal(new[] { "slug-1", "slug-2" }, Collection.Times(2, number => $"slug-{number}").All().Values);
        Assert.Equal(new object?[] { 1, 2, 3, 4, 5 }, Collection.Times(5).All().Values);
        Assert.Empty(Collection.Times(0, _ => throw new InvalidOperationException()));
        Assert.Empty(Collection.Times(-4, _ => throw new InvalidOperationException()));
    }

    private sealed record CollectionHolder(Collection Value);

    [Fact]
    public void PipeReturnsTheCallbackResultAndPipeIntoPassesTheOriginalCollection()
    {
        var rows = new Collection(new[] { 1, 2, 3 });
        Assert.Equal(6, rows.Pipe(data => data.Reduce((sum, value, _) => sum + (int)value!, 0)));
        Assert.Same(rows, rows.PipeInto<CollectionHolder>().Value);
    }

    [Fact]
    public void PipeThroughFeedsEachResultToTheNextStage()
    {
        var rows = new Collection(new[] { 1, 2, 3 });
        Assert.Same(rows, rows.PipeThrough());
        Assert.Equal(15, rows.PipeThrough(
            data => ((Collection)data!).Merge(new[] { 4, 5 }),
            data => ((Collection)data!).Reduce((sum, value, _) => sum + (int)value!, 0)));
        Assert.True((bool)rows.PipeThrough(_ => null, data => data is null)!);
    }

    [Fact]
    public void FlatMapCombinesTheMappedRowsIntoOneCollection()
    {
        var people = new Collection(new[] { new { name = "taylor", hobbies = new[] { "programming", "basketball" } },
            new { name = "adam", hobbies = new[] { "music", "powerlifting" } } });
        var hobbies = people.FlatMap(row => new Fluent(row!).Get("hobbies"));
        Assert.Equal(new[] { "programming", "basketball", "music", "powerlifting" }, hobbies.All().Values);
        Assert.Equal(new[] { "0", "1", "2", "3" }, hobbies.All().Keys);
        Assert.Equal(2, people.Count);
    }

    [Fact]
    public void FlatMapPassesSourceKeysAndCollapsesExactlyOneLevel()
    {
        var rows = new Collection(new { first = 1, second = 2 });
        var result = rows.FlatMap((value, key) => new Collection(new Dictionary<string, object?>
            { [key] = new object?[] { value }, ["shared"] = value }));
        Assert.Equal(new[] { "first", "shared", "second" }, result.All().Keys);
        Assert.Equal(1, Assert.Single(Assert.IsType<object?[]>(result.Get("first"))));
        Assert.Equal(2, result.Get("shared"));
        Assert.Empty(rows.FlatMap(value => value));
    }

    [Fact]
    public void EachVisitsKeyedValuesInOrderUntilTheCallbackStops()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["0"] = 1, ["1"] = 2, ["foo"] = "bar", ["bam"] = "baz" });
        var visited = new Dictionary<string, object?>();
        Assert.Same(rows, rows.Each((value, key) => visited.Add(key, value)));
        Assert.Equal(rows.All(), visited);
        visited.Clear();
        Assert.Same(rows, rows.Each((value, key) => { visited.Add(key, value); return key != "foo"; }));
        Assert.Equal(new[] { "0", "1", "foo" }, visited.Keys);
    }

    [Fact]
    public void TapPassesAndReturnsTheOriginalCollection()
    {
        var rows = new Collection(new[] { 1, 2, 3 });
        var tapped = rows.Tap(collection =>
        {
            Assert.Same(rows, collection);
            Assert.Equal(1, Assert.Single(collection.Slice(0, 1)).Value);
        });
        Assert.Same(rows, tapped);
        Assert.Equal(new object?[] { 1, 2, 3 }, tapped.All().Values);
    }

    [Fact]
    public void SpreadCallbacksReceiveTheRowValuesFollowedByItsOriginalKey()
    {
        var rows = new Collection(new object?[] { new object?[] { 1, "a" }, new Collection(new object?[] { 2, "b" }) });
        Assert.Equal(new[] { "1-a", "2-b" }, rows.MapSpread(args => $"{args[0]}-{args[1]}").All().Values);
        Assert.Equal(new[] { "1-a-0", "2-b-1" }, rows.MapSpread(args => string.Join("-", args)).All().Values);
        var visited = new List<string>();
        Assert.Same(rows, rows.EachSpread(args => visited.Add(string.Join("-", args))));
        Assert.Equal(new[] { "1-a-0", "2-b-1" }, visited);
        visited.Clear();
        rows.EachSpread(args => { visited.Add(string.Join("-", args)); return false; });
        Assert.Equal("1-a-0", Assert.Single(visited));
    }

    [Fact]
    public void FlattenTraversesArraysAndCollectionsUpToTheRequestedDepth()
    {
        var inner = new Collection(new Dictionary<string, object?> { ["tag"] = "#bar", ["more"] = new[] { "#baz" } });
        var rows = new Collection(new object?[] { new object?[] { "#foo", inner }, "#zap" });
        Assert.Equal(new[] { "#foo", "#bar", "#baz", "#zap" }, rows.Flatten().All().Values);
        var one = rows.Flatten(1);
        Assert.Equal(3, one.Count);
        Assert.Same(inner, one.Get("1"));
        var two = rows.Flatten(2);
        Assert.Equal("#bar", two.Get("1"));
        Assert.Equal("#baz", Assert.Single(Assert.IsType<object?[]>(two.Get("2"))));
        Assert.Equal(new[] { "0", "1", "2", "3" }, two.All().Keys);
    }

    [Fact]
    public void CollapseMergesOneLevelAndCanRetainInnerNumericKeys()
    {
        var rows = new Collection(new object?[] { Array.Empty<object>(), new Dictionary<string, object?> { ["7"] = "a", ["name"] = "old" },
            new Collection(new Dictionary<string, object?> { ["3"] = "b", ["name"] = "new" }), "drop" });
        Assert.Equal(new Dictionary<string, object?> { ["0"] = "a", ["name"] = "new", ["1"] = "b" }, rows.Collapse().All());
        Assert.Equal(new Dictionary<string, object?> { ["7"] = "a", ["name"] = "new", ["3"] = "b" }, rows.CollapseWithKeys().All());
        Assert.Empty(new Collection(new[] { "a", "b", "c" }).CollapseWithKeys());
        Assert.Empty(new Collection().Collapse());
    }

    [Fact]
    public void MergeReindexesNumericKeysAndUnionKeepsExistingKeys()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["name"] = "Hello", ["7"] = "old" });
        var incoming = new Collection(new Dictionary<string, object?> { ["name"] = "World", ["id"] = 1, ["7"] = "new" });
        var merged = rows.Merge(incoming);
        Assert.Equal(new[] { "name", "0", "id", "1" }, merged.All().Keys);
        Assert.Equal(new object?[] { "World", "old", 1, "new" }, merged.All().Values);
        Assert.Equal(new[] { "name", "0" }, rows.Merge(null).All().Keys);
        Assert.Equal(new Dictionary<string, object?> { ["name"] = "Hello", ["7"] = "old", ["id"] = 1 }, rows.Union(incoming).All());
        Assert.Equal(rows.All(), rows.Union(null).All());
        Assert.Equal("Hello", rows.Get("name"));
    }

    [Fact]
    public void ReplaceOverwritesMatchingNumericOrNamedKeysAndAppendsNewKeys()
    {
        var rows = new Collection(new[] { "a", "b", "c" });
        var updates = new Dictionary<string, object?> { ["1"] = "d", ["2"] = "e", ["3"] = "f", ["4"] = "g" };
        Assert.Equal(new[] { "a", "d", "e", "f", "g" }, rows.Replace(updates).All().Values);
        Assert.Equal(rows.Replace(updates).All(), rows.Replace(new Collection(updates)).All());
        Assert.Equal(rows.All(), rows.Replace(null).All());
        var named = new Collection(new { name = "amir", family = "otwell" });
        Assert.Equal(new object?[] { "taylor", "otwell", 26 }, named.Replace(new { name = "taylor", age = 26 }).All().Values);
    }

    [Fact]
    public void ConcatAppendsSequenceAndCollectionValuesAndIgnoresTheirKeys()
    {
        var original = new Collection(new[] { 4, 5, 6 });
        var named = new Dictionary<string, object?> { ["who"] = "Jonny", ["preposition"] = "from", ["where"] = "Laroe" };
        var rows = original.Concat(new[] { "a", "b", "c" }).Concat(named).Concat(new Collection(named));
        Assert.Equal(new object?[] { 4, 5, 6, "a", "b", "c", "Jonny", "from", "Laroe", "Jonny", "from", "Laroe" }, rows.All().Values);
        Assert.Equal("Laroe", rows.Get("11"));
        Assert.Equal(3, original.Count);
    }

    [Fact]
    public void ConcatAppendsAfterTheLargestIntegerKeyAndPreservesExistingKeys()
    {
        var original = new Collection(new Dictionary<string, object?> { ["08"] = "text", ["5"] = 5, ["2"] = 2 });
        Assert.Equal(new[] { "08", "5", "2", "6" }, original.Concat(new[] { 6 }).All().Keys);
        var negative = new Collection(new Dictionary<string, object?> { ["-5"] = 1 });
        Assert.Equal(2, negative.Concat(new[] { 2 }).Get("-4"));
    }

    [Fact]
    public void FlipExchangesKeysWithStringAndIntegerValuesOnly()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["name"] = "taylor", ["framework"] = "laravel",
            ["integer"] = 1, ["null"] = null, ["false"] = false, ["true"] = true, ["float"] = 1.5,
            ["array"] = Array.Empty<object>(), ["object"] = new object(), ["last"] = "taylor" });
        Assert.Equal(new Dictionary<string, object?> { ["taylor"] = "last", ["laravel"] = "framework", ["1"] = "integer" }, rows.Flip().All());
        Assert.Empty(new Collection().Flip());
    }

    [Fact]
    public void CombinePairsValuesByPositionAndRequiresEqualLengths()
    {
        var numeric = new Collection(new[] { 1, 2, 3 });
        var expected = new Dictionary<string, object?> { ["1"] = 4, ["2"] = 5, ["3"] = 6 };
        Assert.Equal(expected, numeric.Combine(new[] { 4, 5, 6 }).All());
        Assert.Equal(expected, numeric.Combine(new Collection(new[] { 4, 5, 6 })).All());
        var names = new Collection(new Dictionary<string, object?> { ["1"] = "name", ["2"] = "family" });
        var values = new Dictionary<string, object?> { ["2"] = "taylor", ["3"] = "otwell" };
        Assert.Equal(new Dictionary<string, object?> { ["name"] = "taylor", ["family"] = "otwell" }, names.Combine(values).All());
        Assert.Throws<ArgumentException>(() => numeric.Combine(new[] { 4, 5 }));
        Assert.Throws<ArgumentException>(() => numeric.Combine(new[] { 4, 5, 6, 7 }));
    }

    [Fact]
    public void OnlyAndExceptSelectKeysInSourceOrder()
    {
        var rows = new Collection(new { first = "Taylor", last = "Otwell", email = "taylorotwell@gmail.com" });
        Assert.Equal(rows.All(), rows.Only(null).All());
        Assert.Equal(rows.All(), rows.Except(null).All());
        Assert.Empty(rows.Only());
        Assert.Equal(new[] { "first", "email" }, rows.Only("email", "missing", "first").All().Keys);
        Assert.Equal(new[] { "first", "email" }, rows.Except("last").All().Keys);
        Assert.Equal("first", Assert.Single(rows.Except("last", "email", "missing")).Key);
        Assert.Equal("first", Assert.Single(rows.OnlyFrom(new Collection(new[] { "first", "missing" }))).Key);
        Assert.Equal("first", Assert.Single(rows.ExceptFrom(new Collection(new[] { "last", "email" }))).Key);
        Assert.Equal(rows.All(), rows.ExceptFrom(rows).All());
    }

    [Fact]
    public void ExceptRemovesNestedKeysFromACopyAndOnlyUsesLiteralKeys()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["user"] = new Dictionary<string, object?> { ["name"] = "Taylor" } });
        Assert.Empty(rows.Only("user.name"));
        Assert.Empty(Assert.IsType<Dictionary<string, object?>>(rows.Except("user.name").Get("user")));
        Assert.Equal("Taylor", Assert.IsType<Dictionary<string, object?>>(rows.Get("user"))["name"]);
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
    public void NthSamplesByPositionAndReindexesTheResult(int step, int offset, string expected)
    {
        var data = new Collection(new Dictionary<string, object?> { ["6"] = "a", ["4"] = "b", ["7"] = "c",
            ["1"] = "d", ["5"] = "e", ["3"] = "f" });
        var selected = data.Nth(step, offset);
        Assert.Equal(expected, string.Concat(selected.All().Values));
        Assert.Equal("0", selected.All().Keys.First());
    }

    [Fact]
    public void ReversePreservesKeysAndNthRequiresAPositiveStep()
    {
        var data = new Collection(new[] { "zaeed", "alan" });
        Assert.Equal(new[] { "1", "0" }, data.Reverse().All().Keys);
        Assert.Equal(new[] { "alan", "zaeed" }, data.Reverse().All().Values);
        Assert.Equal(new[] { "framework", "name" }, new Collection(new { name = "taylor", framework = "laravel" }).Reverse().All().Keys);
        Assert.Throws<ArgumentOutOfRangeException>(() => data.Nth(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => data.Nth(-1));
    }

    [Fact]
    public void PartitionEvaluatesEachEntryOnceAndPreservesKeysInBothGroups()
    {
        var data = new Collection(Enumerable.Range(1, 10));
        var calls = 0;
        var (first, second) = data.Partition(value => { calls++; return (int)value! <= 5; });
        Assert.Equal(10, calls);
        Assert.Equal(Enumerable.Range(1, 5).Cast<object?>(), first.All().Values);
        Assert.Equal(Enumerable.Range(6, 5).Cast<object?>(), second.All().Values);
        var words = new Collection(new[] { "zero", "one", "two", "three" });
        var (even, odd) = words.Partition((_, key) => key is "0" or "2");
        Assert.Equal(new[] { "0", "2" }, even.All().Keys);
        Assert.Equal(new[] { "one", "three" }, odd.All().Values);
        var empty = new Collection().Partition(_ => true);
        Assert.Empty(empty.Matching);
        Assert.Empty(empty.Remaining);
    }

    [Fact]
    public void PartitionReadsFieldTruthinessOrMatchesAFieldValue()
    {
        var courses = new Collection(new { a = new { free = true }, b = new { free = false }, c = new { free = true } });
        var (free, paid) = courses.Partition("free");
        Assert.Equal(new[] { "a", "c" }, free.All().Keys);
        Assert.Equal("b", Assert.Single(paid).Key);
        var people = new Collection(new[] { new { name = "Tim", age = 17 }, new { name = "Agatha", age = 62 },
            new { name = "Kristina", age = 33 }, new { name = "Tim", age = 41 } });
        var names = people.Partition("name", "Tim");
        Assert.Equal(new[] { "0", "3" }, names.Matching.All().Keys);
        Assert.Equal(new[] { "1", "2" }, names.Remaining.All().Keys);
        var adults = people.Partition(row => new Fluent(row!).Integer("age") >= 18);
        Assert.Equal(new[] { "1", "2", "3" }, adults.Matching.All().Keys);
        Assert.Equal("0", Assert.Single(adults.Remaining).Key);
    }

    [Fact]
    public void CountByCountsValuesInOrderOfFirstOccurrence()
    {
        var words = new Collection(new[] { "foo", "foo", "foo", "bar", "bar", "foobar" });
        var frequencies = words.CountBy();
        Assert.Equal(new[] { "foo", "bar", "foobar" }, frequencies.All().Keys);
        Assert.Equal(new object?[] { 3, 2, 1 }, frequencies.All().Values);
        var flags = new Collection(new[] { true, true, false, false, false });
        Assert.Equal(new Dictionary<string, object?> { ["1"] = 2, ["0"] = 3 }, flags.CountBy().All());
        var numbers = new Collection(new[] { 1, 5, 1, 5, 5, 1 });
        Assert.Equal(new Dictionary<string, object?> { ["1"] = 3, ["5"] = 3 }, numbers.CountBy().All());
        Assert.Empty(new Collection().CountBy());
    }

    [Fact]
    public void CountBySelectsNestedFieldsEnumBackingValuesAndComputedKeys()
    {
        var rows = new Collection(new[] { new { item = new { status = Status.A } }, new { item = new { status = Status.B } },
            new { item = new { status = Status.B } } });
        Assert.Equal(new Dictionary<string, object?> { ["a"] = 1, ["B"] = 2 }, rows.CountBy("item.status").All());
        Assert.Equal(new Dictionary<string, object?> { ["0"] = 1, ["1"] = 2 },
            rows.CountBy((_, key) => key == "0" ? DayOfWeek.Sunday : DayOfWeek.Monday).All());
        Assert.Equal(3, rows.CountBy("missing").Get(""));
    }

    [Fact]
    public void ReduceFoldsValuesInOrderWithOptionalInitialState()
    {
        var rows = new Collection(new[] { 1, 2, 3 });
        Assert.Equal(6, rows.Reduce((carry, value, _) => (int)(carry ?? 0) + (int)value!));
        Assert.Equal(16, rows.Reduce((carry, value, _) => carry + (int)value!, 10));
        var named = new Collection(new { foo = "bar", baz = "qux" });
        Assert.Equal("foobarbazqux", named.Reduce((carry, value, key) => carry + key + value, ""));
        Assert.Equal(123, new Collection().Reduce((_, _, _) => throw new InvalidOperationException(), 123));
    }

    [Fact]
    public void ReduceIntoUpdatesValueAndReferenceAccumulators()
    {
        var rows = new Collection(Enumerable.Range(1, 5));
        Assert.Equal(15, rows.ReduceInto(0, (ref int sum, object? value, string _) => sum += (int)value!));
        var evens = rows.ReduceInto(new List<int>(), (ref List<int> result, object? value, string _) =>
        {
            if ((int)value! % 2 == 0) result.Add((int)value);
        });
        Assert.Equal(new[] { 2, 4 }, evens);
    }

    [Fact]
    public void ReduceSpreadCarriesMultipleResultsAcrossEntries()
    {
        var rows = new Collection(Enumerable.Range(-1, 7));
        var result = rows.ReduceSpread((carry, value, _) =>
            [(int)carry[0]! + (int)value!, Math.Max((int)carry[1]!, (int)value), Math.Min((int)carry[2]!, (int)value)],
            0, int.MinValue, int.MaxValue);
        Assert.Equal(new object?[] { 14, 5, -1 }, result);
        Assert.Throws<InvalidOperationException>(() => rows.ReduceSpread((_, _, _) => null!));
    }

    [Fact]
    public void PrefixOperationsUseStrictValuesAndStopAtTheFirstBoundary()
    {
        var rows = new Collection(new[] { 1, 1, 2, 2, 3, 3, 4, 4 });
        Assert.Equal(rows.All(), rows.SkipUntilValue(1).All());
        Assert.Equal(new object?[] { 3, 3, 4, 4 }, rows.SkipUntilValue(3).All().Values);
        Assert.Empty(rows.SkipUntilValue(5));
        Assert.Equal(new object?[] { 2, 2, 3, 3, 4, 4 }, rows.SkipWhileValue(1).All().Values);
        Assert.Equal(rows.All(), rows.SkipWhileValue(2).All());
        Assert.Equal(rows.All(), rows.SkipWhileValue(5).All());
        Assert.Equal(new object?[] { 1, 1 }, rows.TakeWhileValue(1).All().Values);
        Assert.Empty(rows.TakeWhileValue(2));
        Assert.Equal(new object?[] { 1, 1, 2, 2 }, rows.TakeUntilValue(3).All().Values);
        Assert.Equal(rows.All(), rows.TakeUntilValue("3").All());
        Assert.Equal(new[] { "1" }, new Collection(new object?[] { 1, null }).SkipUntilValue(null).All().Keys);
    }

    [Fact]
    public void PrefixPredicatesReceiveOriginalKeysAndShortCircuit()
    {
        var rows = new Collection(new { a = 1, b = 2, c = 3, d = 4 });
        bool BeforeThree(object? value, string key) => key != "d" ? (int)value! < 3 : throw new InvalidOperationException();
        Assert.Equal(new[] { "a", "b" }, rows.TakeWhile(BeforeThree).All().Keys);
        Assert.Equal(new[] { "c", "d" }, rows.SkipWhile(BeforeThree).All().Keys);
        Assert.Equal(new[] { "a", "b" }, rows.TakeUntil((_, key) => key == "c").All().Keys);
        Assert.Equal(new[] { "c", "d" }, rows.SkipUntil((_, key) => key == "c").All().Keys);
        Assert.Empty(rows.SkipUntil((_, _) => false));
        Assert.Equal(rows.All(), rows.TakeUntil((_, _) => false).All());
    }

    [Theory]
    [InlineData(3, null, "4,5,6,7,8")]
    [InlineData(-3, null, "6,7,8")]
    [InlineData(3, 3, "4,5,6")]
    [InlineData(3, -1, "4,5,6,7")]
    [InlineData(-5, 3, "4,5,6")]
    [InlineData(-6, -2, "3,4,5,6")]
    [InlineData(int.MinValue, 1, "1")]
    [InlineData(1, int.MinValue, "")]
    public void SliceSupportsSignedOffsetsAndLengths(int offset, int? length, string expected)
    {
        var rows = new Collection(Enumerable.Range(1, 8));
        Assert.Equal(expected, string.Join(",", rows.Slice(offset, length).All().Values));
    }

    [Fact]
    public void TakeSkipAndForPageRetainTheOriginalKeys()
    {
        var names = new Collection(new[] { "taylor", "dayle", "shawn" });
        Assert.Equal(new[] { "taylor", "dayle" }, names.Take(2).All().Values);
        Assert.Equal(new[] { "1", "2" }, names.Take(-2).All().Keys);
        Assert.Equal(names.All(), names.Take(-5).All());
        var numbers = new Collection(Enumerable.Range(1, 6));
        Assert.Equal(new object?[] { 5, 6 }, numbers.Skip(4).All().Values);
        Assert.Empty(numbers.Skip(10));
        var pages = new Collection(new[] { "one", "two", "three", "four" });
        Assert.Equal(new[] { "one", "two" }, pages.ForPage(0, 2).All().Values);
        Assert.Equal(pages.ForPage(0, 2).All(), pages.ForPage(1, 2).All());
        Assert.Equal(new[] { "2", "3" }, pages.ForPage(2, 2).All().Keys);
        Assert.Empty(pages.ForPage(3, 2));
        Assert.Empty(pages.ForPage(int.MaxValue, int.MaxValue));
    }

    [Theory]
    [InlineData(0, 2, 1, "")]
    [InlineData(1, 2, 1, "")]
    [InlineData(2, 2, 1, "1,2")]
    [InlineData(3, 2, 1, "1,2/2,3")]
    [InlineData(1, 2, 3, "")]
    [InlineData(2, 2, 3, "1,2")]
    [InlineData(3, 2, 3, "1,2")]
    [InlineData(4, 2, 3, "1,2")]
    [InlineData(5, 2, 3, "1,2/4,5")]
    [InlineData(2, 3, 1, "")]
    [InlineData(3, 3, 1, "1,2,3")]
    [InlineData(4, 3, 1, "1,2,3/2,3,4")]
    [InlineData(2, 3, 2, "")]
    [InlineData(3, 3, 2, "1,2,3")]
    [InlineData(4, 3, 2, "1,2,3")]
    [InlineData(5, 3, 2, "1,2,3/3,4,5")]
    [InlineData(6, 3, 2, "1,2,3/3,4,5")]
    public void SlidingReturnsOnlyCompleteWindows(int count, int size, int step, string expected)
    {
        var windows = new Collection(Enumerable.Range(1, count)).Sliding(size, step);
        Assert.Equal(expected, string.Join("/", windows.Select(entry =>
            string.Join(",", Assert.IsType<Collection>(entry.Value).All().Values))));
    }

    [Fact]
    public void SlidingPreservesTheKeysOfEachWindowAndRequiresPositiveArguments()
    {
        var rows = new Collection(new { a = 1, b = 2, c = 3 });
        var windows = rows.Sliding();
        Assert.Equal(new[] { "a", "b" }, Assert.IsType<Collection>(windows.First()).All().Keys);
        Assert.Equal(new[] { "b", "c" }, Assert.IsType<Collection>(windows.Last()).All().Keys);
        Assert.Single(rows.Sliding(2, int.MaxValue));
        foreach (var invalid in new[] { 0, -1 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => rows.Sliding(invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => rows.Sliding(2, invalid));
        }
    }

    [Theory]
    [InlineData(4, 2, "2,2")]
    [InlineData(10, 2, "5,5")]
    [InlineData(3, 2, "2,1")]
    [InlineData(4, 3, "2,1,1")]
    [InlineData(5, 3, "2,2,1")]
    [InlineData(10, 6, "2,2,2,2,1,1")]
    [InlineData(2, 5, "1,1")]
    [InlineData(0, 2, "")]
    public void SplitDistributesRemaindersAmongTheFirstGroups(int count, int groups, string sizes)
    {
        var rows = new Collection(Enumerable.Range(1, count));
        var split = rows.Split(groups).Select(entry => Assert.IsType<Collection>(entry.Value)).ToArray();
        Assert.Equal(sizes, string.Join(",", split.Select(group => group.Count)));
        Assert.Equal(rows.All().Values, split.SelectMany(group => group.All().Values));
        Assert.All(split, group => Assert.True(group.Has("0")));
    }

    [Fact]
    public void SplitReindexesOnlyNumericKeysAndSplitInKeepsOriginalKeys()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["name"] = "first", ["7"] = 2, ["-1"] = 3 });
        Assert.Equal(new[] { "name", "0", "1" }, Assert.IsType<Collection>(rows.Split(1).First()).All().Keys);
        var groups = new Collection(Enumerable.Range(1, 10)).SplitIn(3);
        Assert.Equal(new object?[] { 4, 4, 2 }, groups.Map(value => ((Collection)value!).Count).All().Values);
        Assert.Equal(new[] { "8", "9" }, Assert.IsType<Collection>(groups.Last()).All().Keys);
        foreach (var invalid in new[] { -1, 0 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => rows.Split(invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => rows.SplitIn(invalid));
        }
    }

    [Fact]
    public void ChunkPreservesOrReindexesKeysAndKeepsTheFinalShortChunk()
    {
        var rows = new Collection(Enumerable.Range(1, 10));
        var chunks = rows.Chunk(3);
        Assert.Equal(4, chunks.Count);
        Assert.Equal(new object?[] { 1, 2, 3 }, Assert.IsType<Collection>(chunks.First()).All().Values);
        Assert.Equal(10, Assert.IsType<Collection>(chunks.Last()).Get("9"));
        Assert.Equal(10, Assert.IsType<Collection>(rows.Chunk(3, false).Last()).Get("0"));
        Assert.Empty(rows.Chunk(0));
        Assert.Empty(rows.Chunk(-1));
        var named = new Collection(new { a = 1, b = 2, c = 3, d = 4, e = 5 });
        Assert.Equal(new[] { "c", "d" }, Assert.IsType<Collection>(named.Chunk(2).Get("1")).All().Keys);
    }

    [Fact]
    public void ChunkWhileStartsNewGroupsOnBoundariesAndPreservesSourceKeys()
    {
        var rows = new Collection(new { a = 1, b = 1, c = 2, d = 2, e = 3, f = 3, g = 3 });
        var groups = rows.ChunkWhile((value, _, group) => Equals(value, group.Last()));
        Assert.Equal(3, groups.Count);
        Assert.Equal(new[] { "a", "b" }, Assert.IsType<Collection>(groups.First()).All().Keys);
        Assert.Equal(new[] { "c", "d" }, Assert.IsType<Collection>(groups.Get("1")).All().Keys);
        Assert.Equal(new[] { "e", "f", "g" }, Assert.IsType<Collection>(groups.Last()).All().Keys);
        var numbers = new Collection(new[] { 1, 4, 9, 10, 11, 12, 15, 16, 19, 20, 21 });
        var runs = numbers.ChunkWhile((value, _, group) => (int)value! == (int)group.Last()! + 1);
        Assert.Equal(new object?[] { 1, 1, 4, 2, 3 }, runs.Map(group => ((Collection)group!).Count).All().Values);
        Assert.Empty(new Collection().ChunkWhile((_, _, _) => throw new InvalidOperationException()));
    }

    [Fact]
    public void GroupMappingsAppendSelectedValuesInSourceOrder()
    {
        var rows = new Collection(new[] { new { id = 1, name = "A" }, new { id = 2, name = "B" },
            new { id = 3, name = "C" }, new { id = 4, name = "B" } });
        static (string, object?) SelectId(object? row, string key)
        {
            var data = new Fluent(row!);
            return (data.String("name"), data.Get("id"));
        }
        var dictionary = rows.MapToDictionary(SelectId);
        Assert.Equal(new[] { "A", "B", "C" }, dictionary.All().Keys);
        Assert.Equal(new object?[] { 1 }, Assert.IsType<object?[]>(dictionary.Get("A")));
        Assert.Equal(new object?[] { 2, 4 }, Assert.IsType<object?[]>(dictionary.Get("B")));
        Assert.Equal(new object?[] { 3 }, Assert.IsType<object?[]>(dictionary.Get("C")));
        var groups = rows.MapToGroups(SelectId);
        Assert.Equal(new object?[] { 2, 4 }, Assert.IsType<Collection>(groups.Get("B")).All().Values);
    }

    [Fact]
    public void GroupMappingsReceiveTheOriginalKeys()
    {
        var rows = new Collection(new[] { 1, 2, 3, 2, 1 });
        var groups = rows.MapToGroups((value, key) => (value!.ToString()!, key));
        Assert.Equal(new[] { "0", "4" }, Assert.IsType<Collection>(groups.Get("1")).All().Values);
        Assert.Equal(new[] { "1", "3" }, Assert.IsType<Collection>(groups.Get("2")).All().Values);
        Assert.Equal("2", Assert.Single(Assert.IsType<Collection>(groups.Get("3"))).Value);
        Assert.Equal(new object?[] { 1, 2, 3, 2, 1 }, rows.All().Values);
    }

    [Fact]
    public void MapWithKeysCanEmitSeveralEntriesAndReplaceAnEarlierKey()
    {
        var rows = new Collection(new[] { new { id = "1", name = "A" }, new { id = "2", name = "B" },
            new { id = "1", name = "C" } });
        var mapped = rows.MapWithKeys(row =>
        {
            var data = new Fluent(row!);
            var id = data.String("id");
            var name = data.String("name");
            return new Dictionary<string, string> { [id] = name, [name] = id };
        });
        Assert.Equal(new[] { "1", "A", "2", "B", "C" }, mapped.All().Keys);
        Assert.Equal(new[] { "C", "1", "B", "2", "1" }, mapped.All().Values);
        Assert.Equal(3, rows.Count);
    }

    [Fact]
    public void MapWithKeysSuppliesOriginalKeysAndKeepsNumericKeyOrder()
    {
        var rows = new Collection(new Dictionary<string, object?> { ["3"] = 1, ["5"] = 3, ["4"] = 2 });
        var mapped = rows.MapWithKeys((row, key) => new Dictionary<string, int> { [key] = (int)row! });
        Assert.Equal(new[] { "3", "5", "4" }, mapped.All().Keys);
        Assert.Equal(new object?[] { 1, 3, 2 }, mapped.All().Values);
    }

    private enum Status { [System.Text.Json.Serialization.JsonStringEnumMemberName("a")] A, B }

    [Fact]
    public void KeyByIndexesWholeRowsByAttributesOrComputedKeys()
    {
        var rows = new Collection(new[] { new { rating = 1, name = "first" }, new { rating = 2, name = "second" } });
        Assert.Equal(rows.Get("0"), rows.KeyBy("rating").Get("1"));
        Assert.Equal(new[] { "2", "4" }, rows.KeyBy(row => (int)new Fluent(row!).Get("rating")! * 2).All().Keys);
        Assert.Equal(new[] { "0-first", "1-second" }, rows.KeyBy((row, key) => key + "-" + new Fluent(row!).Get("name")).All().Keys);
        Assert.Equal(new[] { "[0,\"first\"]", "[1,\"second\"]" }, rows.KeyBy((row, key) =>
            new Collection(new object?[] { int.Parse(key), new Fluent(row!).Get("name") })).All().Keys);
        Assert.Equal(rows.Get("1"), rows.KeyBy(_ => "duplicate").Get("duplicate"));
        Assert.Equal(rows.Get("1"), rows.KeyBy("missing").Get(""));
    }

    [Fact]
    public void KeyByUsesEnumBackingValues()
    {
        var rows = new Collection(new[] { new { status = Status.A }, new { status = Status.B } });
        Assert.Equal(new[] { "a", "B" }, rows.KeyBy("status").All().Keys);
        Assert.Equal("1", Assert.Single(rows.KeyBy(_ => DayOfWeek.Monday)).Key);
    }

    [Fact]
    public void PluckReadsFieldsFromObjectsAndMapsAndOverwritesDuplicateKeys()
    {
        var rows = new Collection(new object[] { new { name = "taylor", email = "foo" },
            new Dictionary<string, object?> { ["name"] = "dayle", ["email"] = "bar" } });
        Assert.Equal(new[] { "foo", "bar" }, rows.Pluck("email").All().Values);
        Assert.Equal(new Dictionary<string, object?> { ["taylor"] = "foo", ["dayle"] = "bar" }, rows.Pluck("email", "name").All());
        var cars = new Collection(new[] { new { brand = "Tesla", color = "red" }, new { brand = "Pagani", color = "white" },
            new { brand = "Tesla", color = "black" }, new { brand = "Pagani", color = "orange" } });
        Assert.Equal(new Dictionary<string, object?> { ["Tesla"] = "black", ["Pagani"] = "orange" }, cars.Pluck("color", "brand").All());
    }

    [Fact]
    public void PluckSupportsNestedPathsAndComputedKeysAndValues()
    {
        var rows = new Collection(new[] { new { name = "amir", skill = new { backend = new[] { "php", "python" } } },
            new { name = "taylor", skill = new { backend = new[] { "php", "asp", "java" } } } });
        var backends = rows.Pluck("skill.backend");
        Assert.Equal(new[] { "php", "python" }, Assert.IsType<object?[]>(backends.Get("0")));
        Assert.Equal(new[] { "php", "asp", "java" }, Assert.IsType<object?[]>(backends.Get("1")));
        Assert.Equal(new[] { "amir (verified)", "taylor (verified)" },
            rows.PluckBy(row => new Fluent(row!).Get("name") + " (verified)").All().Values);
        Assert.Equal(new Dictionary<string, object?> { ["php/python"] = "amir", ["php/asp/java"] = "taylor" },
            rows.PluckBy("name", row => string.Join("/", new Fluent(row!).Array("skill.backend").Values)).All());
    }

    [Fact]
    public void GetReadsLiteralKeysAndCallsTheDefaultOnlyForAbsentEntries()
    {
        var data = new Collection(new Dictionary<string, object?> { ["name"] = "taylor", [""] = 1,
            ["nullable"] = null, ["user.name"] = "literal", ["user"] = new { email = "foo" } });
        Assert.Equal("taylor", data.Get("name"));
        Assert.Equal(1, data.Get(null));
        Assert.Equal("literal", data.Get("user.name"));
        Assert.Equal("default", data.Get("user.email", "default"));
        Assert.Null(data.GetOrElse("nullable", () => throw new InvalidOperationException()));
        Assert.Equal("fallback", data.GetOrElse("missing", () => "fallback"));
    }

    [Fact]
    public void HasAndHasAnyCheckThePresenceOfLiteralKeys()
    {
        var data = new Collection(new { id = 1, first = "Hello", second = (string?)null });
        Assert.True(data.Has("first"));
        Assert.False(data.Has("third"));
        Assert.True(data.Has("first", "second"));
        Assert.False(data.Has("third", "first"));
        Assert.True(data.HasAny("first", "second"));
        Assert.True(data.HasAny("first", "fourth"));
        Assert.False(data.HasAny("third", "fourth"));
        Assert.False(data.HasAny());
        Assert.False(new Collection().HasAny("first"));
    }

    [Fact]
    public void FirstAndLastReadValuesAndSupportPredicatesAndFallbacks()
    {
        var data = new Collection(new[] { "foo", "bar", "baz" });
        Assert.Equal("foo", data.First());
        Assert.Equal("baz", data.Last());
        Assert.Equal("bar", data.First(value => Equals(value, "bar")));
        var numbers = new Collection(new[] { 100, 200, 300 });
        Assert.Equal(200, numbers.Last(value => (int)value! < 250));
        Assert.Equal(200, numbers.Last((_, key) => key != "2"));
        Assert.Null(numbers.Last(value => (int)value! > 300));
        Assert.Equal("default", numbers.First((_, _) => false, "default"));
        Assert.Equal("default", numbers.Last((_, _) => false, "default"));
        Assert.Equal("default", new Collection().First(fallback: "default"));
        Assert.Equal("default", new Collection().LastOrElse(() => "default"));
    }

    [Fact]
    public void FirstOrFailStopsOnAMatchIncludingNullAndThrowsForNoMatch()
    {
        var data = new Collection(new object?[] { null, "second", "third" });
        Assert.Null(data.FirstOrFail());
        Assert.Null(data.FirstOrElse(() => throw new InvalidOperationException()));
        Assert.Equal("second", data.FirstOrFail((_, key) => key switch
        {
            "0" => false, "1" => true, _ => throw new InvalidOperationException()
        }));
        Assert.Throws<KeyNotFoundException>(() => new Collection().FirstOrFail());
        Assert.Throws<KeyNotFoundException>(() => data.FirstOrFail((_, _) => false));
    }

    [Fact]
    public void MapPreservesKeysAndLeavesTheOriginalValuesIntact()
    {
        var data = new Collection(new[] { 1, 2, 3 });
        Assert.Equal(new object?[] { 2, 4, 6 }, data.Map(value => (int)value! * 2).All().Values);
        Assert.Equal(new object?[] { 1, 2, 3 }, data.All().Values);
        var names = new Collection(new { first = "taylor", last = "otwell" });
        var mapped = names.Map((value, key) => key + "-" + Str.Reverse((string)value!));
        Assert.Equal(new[] { "first", "last" }, mapped.Keys().All().Values);
        Assert.Equal(new[] { "first-rolyat", "last-llewto" }, mapped.All().Values);
    }

    [Fact]
    public void FilterPreservesKeysUntilValuesReindexesTheResult()
    {
        var data = new Collection(new object?[] { "", "Hello", "", "World" });
        var kept = data.Filter();
        Assert.Equal(new[] { "1", "3" }, kept.Keys().All().Values);
        Assert.Equal(new[] { "0", "1" }, kept.Values().All().Keys);
        Assert.Equal(new[] { "Hello", "World" }, kept.Values().All().Values);
        var mixed = new Collection(new object?[] { 1, 2, 3, null, false, "", 0, Array.Empty<object>(), "0" });
        Assert.Equal(new object?[] { 1, 2, 3 }, mixed.Filter().All().Values);
        var names = new Collection(new { id = 1, first = "Hello", second = "World" });
        Assert.Equal(new[] { "first", "second" }, names.Filter((_, key) => key != "id").All().Keys);
        Assert.Equal("second", Assert.Single(names.Filter(value => Equals(value, "World"))).Key);
    }

    [Fact]
    public void MakeAcceptsNullScalarsListsAndKeyedCollections()
    {
        Assert.True(new Collection().IsEmpty);
        Assert.Empty(Collection.Make(null).All());
        Assert.Empty(Collection.Make());
        Assert.Equal("foo", Collection.Make("foo").All()["0"]);
        var list = new Collection(new[] { "foo", "bar" });
        Assert.True(list.IsNotEmpty);
        Assert.Equal(2, list.Count);
        Assert.Equal(new[] { "0", "1" }, list.Select(pair => pair.Key));
        var first = Collection.Make(new Dictionary<string, object?> { ["foo"] = "bar" });
        Assert.Equal(first.All(), Collection.Make(first).All());
        Assert.Equal("bar", Collection.Make(first).All()["foo"]);
        Assert.Equal(new object?[] { 1, 2, 3 }, Collection.Make(Enumerable.Range(1, 3)).All().Values);
    }

    [Fact]
    public void ArraysInTheSourceAndReturnedItemsAreIndependent()
    {
        var nested = new object?[] { 1 };
        var collection = Collection.Make(new Dictionary<string, object?> { ["nested"] = nested });
        nested[0] = 2;
        Assert.IsType<object?[]>(collection.All()["nested"])[0] = 3;
        Assert.Equal(1, Assert.Single(Assert.IsType<object?[]>(Assert.Single(collection).Value)));
    }
}
