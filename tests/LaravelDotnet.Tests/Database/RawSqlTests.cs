using System.Globalization;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class RawSqlTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private sealed class SoftUser : Model { public override string Table => "users"; public override bool UsesSoftDeletes => true; }
    public static IEnumerable<object[]> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "raw-sql.json")));
        foreach (var row in doc.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void MatchesPinnedRawSql(string fixture)
    {
        using var doc = JsonDocument.Parse(fixture); var row = doc.RootElement;
        object? value = row.GetProperty("type").GetString() switch
        {
            "text" => "O'Reilly", "unicode" => "caf\u00e9 \U0001f418", "tokens" => "@p0 ? -- /* */", "empty" => "",
            "integer" => -123, "large" => long.MaxValue, "float" => 1.25, "true" => true, "false" => false,
            "null" => null, "date" => new DateTime(2001, 2, 3, 4, 5, 6), _ => throw new InvalidOperationException()
        };
        using var db = new SqliteConnection("Data Source=:memory:"); // Inspection must not open the connection.
        var model = new ModelQuery<User>(db); var query = row.GetProperty("kind").GetString() == "model" ? model.QueryBuilder : new SqliteQueryBuilder("users");
        switch (row.GetProperty("shape").GetString())
        {
            case "where": query.Where("value", value); break;
            case "select": query.SelectRaw("? as supplied, '? @p0' as literal", value).Where("id", 2); break;
            case "from": query.FromSub(new SqliteQueryBuilder("users").Where("value", value), "users").Where("id", 2); break;
            case "having": query.Select("name").SelectRaw("count(*) as total").GroupBy("name").Having("name", "=", value).OrderByRaw("coalesce(?, 0)", 7); break;
            case "union": query.Where("id", 1).UnionAll(new SqliteQueryBuilder("users").Where("value", value)).OrderBy("id"); break;
            case "callback": query.BeforeQuery(q => q.Where("value", value)); break;
        }
        var actual = row.GetProperty("kind").GetString() == "model" ? model.ToRawSql() : query.ToRawSql();
        Assert.Equal(row.GetProperty("sql").GetString(), actual);
        Assert.Equal(System.Data.ConnectionState.Closed, db.State);
    }
    [Fact]
    public void RespectsTokensCommentsRepeatedNamesAndBinaryEncoding()
    {
        var query = new SqliteQueryBuilder("users").Where("name", "O'Reilly").SelectRaw("'@p0' as literal, \"@p0\" as identifier, [@p0], `@p0`, @p0 as repeated /* @p0 */ -- @p0\n");
        Assert.Equal("select '@p0' as literal, \"@p0\" as identifier, [@p0], `@p0`, 'O''Reilly' as repeated /* @p0 */ -- @p0\n from \"users\" where \"name\" = 'O''Reilly'", query.ToRawSql());
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "raw-sql.json")));
        Assert.Equal("select " + doc.RootElement.GetProperty("binary").GetString() + " as blob", new SqliteQueryBuilder().SelectRaw("? as blob", new byte[] { 0, 39, 255 }).ToRawSql());
    }
    [Fact]
    public void AppliesModelScopesAndRejectsInvalidLiteralsWithoutExecuting()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        Assert.Equal("select * from \"users\" where \"deleted_at\" is null", new ModelQuery<SoftUser>(db).ToRawSql());
        Assert.Throws<ArgumentException>(() => new SqliteQueryBuilder("users").Where("name", "a\0b").ToRawSql());
        Assert.Throws<EncoderFallbackException>(() => new SqliteQueryBuilder("users").Where("name", "\ud800").ToRawSql());
        Assert.Throws<ArgumentException>(() => new SqliteQueryBuilder("users").Where("name", new object()).ToRawSql());
        Assert.Throws<ArgumentException>(() => new SqliteQueryBuilder("users").Where("name", double.NaN).ToRawSql());
    }
    [Fact]
    public void DotnetLiteralTypesUseInvariantFormatting()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var query = new SqliteQueryBuilder().SelectRaw("?, ?, ?, ?, ?, ?", 1.25m, 2.5, new DateOnly(2001, 2, 3), new TimeOnly(4, 5, 6), DayOfWeek.Friday, new DateTimeOffset(2001, 2, 3, 4, 5, 6, TimeSpan.FromHours(2)));
            Assert.Equal("select '1.25', 2.5, '2001-02-03', '04:05:06', 5, '2001-02-03 04:05:06'", query.ToRawSql());
        }
        finally { CultureInfo.CurrentCulture = original; }
    }
}
