using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Support;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

[Collection("Model pagination")]
public sealed class QueryCallbackCompositionTests
{
    private sealed class User : Model { public override string Table => "users"; public override bool Timestamps => false; }
    private static SqliteConnection Database()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var command = db.CreateCommand();
        command.CommandText = "create table users (id integer primary key, email text); insert into users values (1,'foo'),(2,'bar')"; command.ExecuteNonQuery(); return db;
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "query-callback-composition.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void QueryCallbacksAndConditionalResultsMatchLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        using var inner = Database(); using var db = new CountingDbConnection(inner);
        if (row.GetProperty("kind").GetString() == "raw") Verify(db, row, () => new SqliteQueryBuilder("users"),
            (query, column, value) => query.Where(column, value), query => query.Get(db), (query, callback) => query.Tap(callback), (query, callback) => query.Pipe(callback));
        else Verify(db, row, () => Model.Query<User>(db), (query, column, value) => query.Where(column, value),
            query => query.Get().Select(model => model.ToDictionary()).ToArray(), (query, callback) => query.Tap(callback), (query, callback) => query.Pipe(callback));
    }
    private static object? Condition(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.False => false, JsonValueKind.True => true,
        JsonValueKind.Number => value.GetInt64(), JsonValueKind.String => value.GetString(),
        JsonValueKind.Array => value.EnumerateArray().Select(Condition).ToArray(), _ => throw new InvalidOperationException()
    };
    private static void Verify<TQuery>(CountingDbConnection db, JsonElement row, Func<TQuery> fresh,
        Func<TQuery, string, object?, TQuery> where, Func<TQuery, IReadOnlyList<IReadOnlyDictionary<string, object?>>> get,
        Func<TQuery, Func<TQuery, object?>, TQuery> tap, Func<TQuery, Func<TQuery, object?>, object> pipe) where TQuery : class
    {
        var query = fresh(); object? result = null; string? error = null; var seen = new List<object>();
        var method = row.GetProperty("method").GetString(); var mode = row.GetProperty("mode").GetString(); var expectedError = new InvalidOperationException("callback");
        object? Callback(TQuery target) => mode switch
        {
            "number" => 5, "false" => false, "zero" => 0, "empty" => "", "array" => Array.Empty<object?>(),
            "query" => where(target, "id", 1), "replacement" => where(fresh(), "id", 2), "rows" => get(target), "throw" => throw expectedError, _ => null
        };
        object? Branch(TQuery target, object? resolved, string branch)
        {
            seen.Add(new { branch, condition = resolved }); where(target, "id", branch == "callback" ? 1 : 2);
            return mode switch { "query" => target, "number" => 5, "replacement" => where(fresh(), "id", 2), _ => null };
        }
        if (method is "tap" or "pipe")
        {
            where(query, "email", "foo");
            try { result = method == "tap" ? tap(query, Callback) : pipe(query, Callback); }
            catch (InvalidOperationException exception) when (mode == "throw") { Assert.Same(expectedError, exception); error = exception.Message; }
        }
        else
        {
            var value = Condition(row.GetProperty("condition"));
            object? input = row.GetProperty("deferred").GetBoolean() ? (object)new Func<TQuery, object?>(_ => value) : value;
            Func<TQuery, object?, object?>? otherwise = row.GetProperty("otherwise").GetBoolean() ? (target, resolved) => Branch(target, resolved, "default") : null;
            result = method == "when" ? query.WhenResult(input, (target, resolved) => Branch(target, resolved, "callback"), otherwise)
                : query.UnlessResult(input, (target, resolved) => Branch(target, resolved, "callback"), otherwise);
        }
        var before = db.ReaderCount; var builder = result is TQuery;
        var output = result is TQuery returned ? (object)get(returned).Select(item => item["id"]).ToArray() : result;
        var original = get(query).Select(item => item["id"]).ToArray();
        var actual = new { same = ReferenceEquals(result, query), type = error is not null ? "error" : builder ? "query" : "value", value = output, original, before, queries = db.ReaderCount, seen, error };
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("expected").GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + row.GetProperty("expected") + " Actual: " + JsonSerializer.Serialize(actual));
        Assert.Equal(0, db.ScalarCount);
    }
    [Fact]
    public void NativeLambdaOverloadsKeepBuilderAndVoidPipelinesTyped()
    {
        using var db = Database(); var raw = new SqliteQueryBuilder("users");
        Assert.Same(raw, raw.Tap(query => query.Where("id", ">", 0)));
        Assert.Equal(2L, raw.Pipe(query => query.Count(db)));
        Assert.Same(raw, raw.Pipe(query => { query.Where("id", 1); }));
        Assert.Same(raw, raw.Pipe(_ => (SqliteQueryBuilder?)null).OrderBy("id"));
        Assert.Same(raw, raw.Pipe(_ => (string?)null));
        var model = Model.Query<User>(db); Assert.Same(model, model.Tap(query => query.Where("id", ">", 0)));
        Assert.Equal(2L, model.Pipe(query => query.Count()));
        Assert.Same(model, model.Pipe(query => { query.Where("id", 1); }));
        Assert.Same(model, model.Pipe(_ => (ModelQuery<User>?)null).OrderBy("id"));
    }
    [Fact]
    public void QueryCallbackNullArgumentsFailWithoutReadingTheDatabase()
    {
        using var inner = Database(); using var db = new CountingDbConnection(inner); var query = new SqliteQueryBuilder("users"); var model = Model.Query<User>(db);
        Assert.Throws<ArgumentNullException>(() => query.Tap((Action<SqliteQueryBuilder>)null!));
        Assert.Throws<ArgumentNullException>(() => query.Pipe((Func<SqliteQueryBuilder, object?>)null!));
        Assert.Throws<ArgumentNullException>(() => model.Tap((Action<ModelQuery<User>>)null!));
        Assert.Throws<ArgumentNullException>(() => model.Pipe((Func<ModelQuery<User>, object?>)null!));
        Assert.Equal(0, db.ReaderCount); Assert.Equal(0, db.ScalarCount);
    }
}
