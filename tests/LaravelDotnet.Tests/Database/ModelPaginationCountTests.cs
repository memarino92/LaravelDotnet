using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Pagination;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class ModelPaginationCountTests
{
    private class User : Model
    {
        public override string Table => "users";
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }
    private sealed class SmallUser : User { public override int PerPage => 1; }
    private sealed class LimitedUser : User { public static void Boot() => AddGlobalScope<LimitedUser>("limit", query => query.Limit(1)); }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "model-pagination-counts.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static void Check<T>(JsonElement row, CountingDbConnection db) where T : Model, new()
    {
        var query = Model.Query<T>(db); var kind = row.GetProperty("kind").GetString(); if (kind == "all") query.WithTrashed(); if (kind == "deleted") query.OnlyTrashed();
        query.QueryBuilder.Where("id", "<=", row.GetProperty("maximum").GetInt32()).OrderBy("id").Select("id", "email").Offset(999).Limit(7);
        var totalValue = row.GetProperty("total"); long? total = totalValue.ValueKind == JsonValueKind.Null ? null : totalValue.GetInt64();
        var sizeValue = row.GetProperty("perPage"); var size = sizeValue.ValueKind == JsonValueKind.Null ? 0 : sizeValue.GetInt32();
        var result = query.Paginate(size, row.GetProperty("page").GetInt32(), row.GetProperty("name").GetString()!, total);
        if (row.GetProperty("labels").GetBoolean()) result.LabelResolver = key => key == "pagination.previous" ? "戻る" : "次へ";
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("array").GetRawText()), JsonNode.Parse(result.ToJson())), "Expected: " + row.GetProperty("array").GetRawText() + " Actual: " + result.ToJson());
        Assert.Equal(row.GetProperty("queries").GetInt32(), db.ReaderCount + db.ScalarCount); Assert.Equal(total is null ? 1 : 0, db.ScalarCount);
        if (result.Total == 0)
        {
            var sql = System.Text.RegularExpressions.Regex.Replace(query.QueryBuilder.ToSql(), "@p[0-9]+", "?");
            Assert.Equal(row.GetProperty("sql").GetString()!.Replace("\"users\".\"deleted_at\"", "\"deleted_at\"", StringComparison.Ordinal), sql);
        }
    }
    [Theory, MemberData(nameof(Cases))]
    public void CountAndFetchScopesDefaultsAndProvidedTotalsMatchPinnedLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; using var inner = SimplePaginationTests.Database(); using var db = new CountingDbConnection(inner);
        switch (row.GetProperty("kind").GetString()) { case "small": Check<SmallUser>(row, db); break; case "limited": Check<LimitedUser>(row, db); break; default: Check<User>(row, db); break; }
    }
    [Fact]
    public void ExistingPaginateSignatureUsesModelDefaultAndCallerTransaction()
    {
        using var db = SimplePaginationTests.Database(); using var transaction = db.BeginTransaction(); using var insert = db.CreateCommand(); insert.Transaction = transaction;
        insert.CommandText = "insert into users values (7, 'transaction@example.com', null)"; insert.ExecuteNonQuery();
        var result = Model.Query<SmallUser>(db, transaction).OrderBy("id").Paginate(); Assert.Equal(1, result.PerPage); Assert.Equal(5, result.Total); Assert.Single(result);
        transaction.Rollback(); Assert.Equal(4, Model.Query<SmallUser>(db).Paginate().Total);
    }
    [Fact]
    public void ZeroProvidedTotalDoesNotUseAClosedConnectionOrMutateThePageQuery()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"); var query = Model.Query<User>(db).Limit(7).Offset(999);
        var before = query.QueryBuilder.ToSql(); Assert.Empty(query.Paginate(2, 3, "comments", total: 0)); Assert.Equal(before, query.QueryBuilder.ToSql());
    }
    [Fact]
    public void LinkPageValuesAndLiveLabelsPreserveEllipsisShape()
    {
        var page = new LengthAwarePaginator<int>(new[] { 50 }, 100, 1, 50).OnEachSide(1); var calls = 0;
        page.LabelResolver = key => { calls++; return key; }; var links = page.LinkCollection(); Assert.Equal(2, calls);
        Assert.Equal(49L, links[0]["page"]); Assert.Equal(51L, links[^1]["page"]); Assert.Equal("pagination.previous", links[0]["label"]);
        foreach (var ellipsis in links.Where(link => (string)link["label"]! == "...")) Assert.False(ellipsis.ContainsKey("page"));
        page.LabelResolver = _ => "changed"; Assert.Equal("changed", page.LinkCollection()[0]["label"]);
    }
}
