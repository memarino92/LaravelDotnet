using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Queue;
using LaravelDotnet.Tests.Database;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public class QueuedModelRelationReferenceTests
{
    [Fact]
    public void OriginalRelationshipAssertionsAndQueryCountReplay()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-model-identifiers.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            if (!row.TryGetProperty("source", out var method) || !method.GetString()!.StartsWith("testItReloads", StringComparison.Ordinal)) continue;
            if (method.GetString()!.EndsWith("ForCollections", StringComparison.Ordinal)) continue; // Replayed below.
            using var sqlite = new SqliteConnection("Data Source=:memory:"); sqlite.Open();
            using (var setup = sqlite.CreateCommand()) { setup.CommandText = "CREATE TABLE orders(id INTEGER PRIMARY KEY); CREATE TABLE products(id INTEGER PRIMARY KEY); CREATE TABLE lines(id INTEGER PRIMARY KEY,order_id INTEGER,product_id INTEGER); INSERT INTO orders VALUES(1); INSERT INTO products VALUES(1),(2); INSERT INTO lines VALUES(1,1,1),(2,1,2)"; setup.ExecuteNonQuery(); }
            using var db = new CountingDbConnection(sqlite);
            var order = method.GetString() == "testItReloadsRelationshipsOnlyOnce" ? (Order)new ModelQuery<EagerOrder>(db).FindOrFail(1) : new ModelQuery<Order>(db).FindOrFail(1); var nested = method.GetString() == "testItReloadsNestedRelationships";
            order.GetRelated("line", db); var lines = Assert.IsAssignableFrom<IEnumerable<Model>>(order.GetRelated("lines", db)); order.GetRelated("products", db);
            if (nested) { ((Model)order.GetRelation("line")!).GetRelated("product", db); foreach (var line in lines) line.GetRelated("product", db); }
            var snapshot = new QueueCommandSerializer(new ModelIdentifierRestorer(_ => db)).Capture(new Command { Order = order });
            var before = db.ReaderCount; var restored = Assert.IsType<Command>(snapshot.Restore()).Order;
            var assertions = new List<object[]> { new object[] { "equals", restored.GetRelations().ToDictionary(pair => pair.Key, pair => Shape(pair.Value)) } };
            if (method.GetString() == "testItReloadsRelationshipsOnlyOnce") assertions.Add(["queries", db.ReaderCount - before]);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(assertions)), JsonSerializer.Serialize(assertions));
        }
    }
    [Fact]
    public void OriginalCollectionRelationshipAssertionsReplay()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-model-identifiers.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            if (!row.TryGetProperty("source", out var method) || !method.GetString()!.EndsWith("RelationshipsForCollections", StringComparison.Ordinal)) continue;
            using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
            using (var setup = db.CreateCommand()) { setup.CommandText = "CREATE TABLE orders(id INTEGER PRIMARY KEY); CREATE TABLE products(id INTEGER PRIMARY KEY); CREATE TABLE lines(id INTEGER PRIMARY KEY,order_id INTEGER,product_id INTEGER); INSERT INTO orders VALUES(1),(2); INSERT INTO products VALUES(1),(2); INSERT INTO lines VALUES(1,1,1),(2,2,2)"; setup.ExecuteNonQuery(); }
            var nested = method.GetString() == "testItReloadsNestedRelationshipsForCollections";
            var models = new ModelQuery<Order>(db).Get();
            foreach (var order in models)
            {
                var line = Assert.IsType<Line>(order.GetRelated("line", db)); var lines = Assert.IsAssignableFrom<IEnumerable<Model>>(order.GetRelated("lines", db));
                if (nested) { line.GetRelated("product", db); foreach (var item in lines) item.GetRelated("product", db); }
                else order.GetRelated("products", db);
            }
            var identifier = new ModelIdentifierSerializer().Serialize(new ModelCollection(models));
            var restored = Assert.IsType<ModelCollection>(new ModelIdentifierRestorer(_ => db).Restore(identifier));
            var assertions = new List<object[]> { new object[] { "count", restored.Count } };
            foreach (var order in restored)
            {
                assertions.Add(["true", order.RelationLoaded("line")]);
                if (nested) assertions.Add(["true", Assert.IsType<Line>(order.GetRelation("line")).RelationLoaded("product")]);
                assertions.Add(["true", order.RelationLoaded("lines")]);
                if (nested) assertions.Add(["true", Assert.IsAssignableFrom<IEnumerable<Model>>(order.GetRelation("lines")).First().RelationLoaded("product")]);
                else assertions.Add(["true", order.RelationLoaded("products")]);
            }
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(assertions)), JsonSerializer.Serialize(assertions));
        }
    }
    private static object? Shape(object? value) => value switch { Model model => model.ToDictionary(), IEnumerable<Model> models => models.Select(model => model.ToDictionary()).ToArray(), _ => value };
    private sealed class Command : Queueable { public Order Order { get; set; } = null!; }
    public class Order : Model
    {
        public override string Table => "orders";
        protected override bool IsQueueableRelation(string name) => name is "line" or "lines" or "products";
        protected override IModelRelation BuildRelationship(string name, DbConnection connection, DbTransaction? transaction) => name switch
        {
            "line" => HasOne<Line>(connection, "order_id"), "lines" => HasMany<Line>(connection, "order_id"),
            "products" => BelongsToMany<Product>(connection, "lines", "order_id", "product_id"), _ => base.BuildRelationship(name, connection, transaction),
        };
    }
    public sealed class EagerOrder : Order
    {
        public override IModelRestorationQuery NewQueryForRestoration(DbConnection connection, IReadOnlyList<object?> ids)
        {
            var query = new ModelQuery<EagerOrder>(connection)
                .WithHasOne<Line>("line", "order_id")
                .WithHasMany<Line>("lines", "order_id")
                .WithBelongsToMany<Product>("products", "lines", "order_id", "product_id");
            query.QueryBuilder.WhereIn("id", ids);
            return new ModelRestorationQuery<EagerOrder>(query);
        }
    }
    public sealed class Line : Model
    {
        public override string Table => "lines";
        protected override bool IsQueueableRelation(string name) => name == "product";
        protected override IModelRelation BuildRelationship(string name, DbConnection connection, DbTransaction? transaction) => name == "product" ? BelongsTo<Product>(connection, "product_id") : base.BuildRelationship(name, connection, transaction);
    }
    public sealed class Product : Model { public override string Table => "products"; }
}
