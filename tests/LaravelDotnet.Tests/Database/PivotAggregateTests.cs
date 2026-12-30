using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentBelongsToManyAggregateTest::testWithSumDifferentTables,
// testWithSumSameTable and testWithSumExpression, with shared aggregate/scope contracts.
public sealed class PivotAggregateTests
{
    private sealed class Order : Model { public override bool Timestamps => false; }
    private sealed class Product : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }
    private sealed class Transaction : Model { public override bool Timestamps => false; }
    private sealed class Post : Model
    {
        public override bool Timestamps => false;
        public override string MorphClass => "post";
    }
    private sealed class Video : Model
    {
        public override bool Timestamps => false;
        public override string MorphClass => "video";
    }

    [Fact]
    public void ProjectsPivotSumsCountsAndBooleanExistenceInOneQuery()
    {
        using var inner = OpenDatabase();
        using var db = new CountingDbConnection(inner);
        var orders = Model.Query<Order>(db).WithPivotAggregate<Product>("products", "order_product.quantity", "sum", alias: "total_products")
            .WithPivotCount<Product>("products").WithPivotExists<Product>("products").OrderBy("id").Get();
        Assert.Equal(1, db.ReaderCount);
        Assert.Equal(12L, orders[0]["total_products"]);
        Assert.Equal(3L, orders[0]["products_count"]);
        Assert.Equal(true, orders[0]["products_exists"]);
        Assert.Null(orders[1]["total_products"]);
        Assert.Equal(0L, orders[1]["products_count"]);
        Assert.Equal(false, orders[1]["products_exists"]);
        Assert.False(orders[0].RelationLoaded("products"));
        Assert.True(orders[0].IsClean());
    }

    [Fact]
    public void SumsSelfPivotAllocationsAndSqlExpressions()
    {
        using var db = OpenDatabase();
        var transactions = Model.Query<Transaction>(db)
            .WithPivotAggregate<Transaction>("allocatedTo", "allocations.amount", "sum", table: "allocations",
                foreignPivotKey: "from_id", relatedPivotKey: "to_id", alias: "total_allocated")
            .WithPivotAggregate<Transaction>("allocatedTo", new SqlExpression("allocations.amount * 2"), "sum", table: "allocations",
                foreignPivotKey: "from_id", relatedPivotKey: "to_id", alias: "doubled").OrderBy("id").Get();
        Assert.Equal(1200L, transactions[0]["total_allocated"]);
        Assert.Equal(2400L, transactions[0]["doubled"]);
        Assert.Null(transactions[1]["total_allocated"]);
    }

    [Fact]
    public void AggregatesRelatedColumnsAndGroupsPivotCallbackAlternatives()
    {
        using var db = OpenDatabase();
        var orders = Model.Query<Order>(db).WithPivotAggregate<Product>("products", "price", "avg")
            .WithPivotAggregate<Product>("active", "order_product.quantity", "sum", product => product.WherePivot("flag", "yes"), alias: "active_total")
            .WithPivotCount<Product>("alternatives", product =>
            {
                product.WherePivot("flag", "no");
                product.QueryBuilder.OrWhere("products.price", ">", 25);
            }).OrderBy("id").Get();
        Assert.Equal(20d, orders[0]["products_avg_price"]);
        Assert.Equal(8L, orders[0]["active_total"]);
        Assert.Equal(2L, orders[0]["alternatives_count"]);
        Assert.Equal(0L, orders[1]["alternatives_count"]);
    }

    [Fact]
    public void AppliesRelatedSoftDeleteOptions()
    {
        using var db = OpenDatabase();
        Model.Find<Product>(db, 3)!.Delete(db);
        var order = Model.Query<Order>(db).WithPivotCount<Product>("products")
            .WithPivotCount<Product>("allProducts", product => product.WithTrashed()).First()!;
        Assert.Equal(2L, order["products_count"]);
        Assert.Equal(3L, order["all_products_count"]);
    }

    [Fact]
    public void SupportsStringKeysAndProjectionBindingsDuringPagination()
    {
        using var db = OpenDatabase();
        var query = Model.Query<Order>(db);
        query.QueryBuilder.Select("orders.id");
        query.WithPivotAggregate<Product>("custom", "order_links.quantity", "sum", product => product.Where("products.price", ">", 0),
            "order_links", "order_code", "product_code", "code", "code", "custom_total")
            .WithPivotCount<Product>("active", product => product.WherePivot("flag", "yes"));
        var page = query.OrderBy("id").Paginate(1, 2);
        Assert.Equal(2, page.Total);
        var order = Assert.Single(page.Items);
        Assert.Equal(2L, order.GetKey());
        Assert.Equal(6L, order["custom_total"]);
        Assert.Equal(0L, order["active_count"]);
    }

    [Fact]
    public void ScopesPolymorphicAggregatesInBothDirections()
    {
        using var db = OpenDatabase();
        var posts = Model.Query<Post>(db).WithMorphPivotAggregate<Product>("products", "taggable", "taggables.quantity", "sum")
            .WithMorphPivotCount<Product>("products", "taggable").WithMorphPivotExists<Product>("products", "taggable").OrderBy("id").Get();
        Assert.Equal(new object?[] { 5L, 4L }, posts.Select(post => post["products_sum_taggablesquantity"]));
        Assert.Equal(new object?[] { 2L, 1L }, posts.Select(post => post["products_count"]));
        Assert.All(posts, post => Assert.Equal(true, post["products_exists"]));
        var video = Model.Query<Video>(db).WithMorphPivotAggregate<Product>("products", "taggable", "taggables.quantity", "sum").First()!;
        Assert.Equal(7L, video["products_sum_taggablesquantity"]);
        var products = Model.Query<Product>(db).WithMorphPivotAggregate<Post>("posts", "taggable", "taggables.quantity", "sum", inverse: true)
            .WithMorphPivotCount<Video>("videos", "taggable", inverse: true).OrderBy("id").Get();
        Assert.Equal(new object?[] { 2L, 7L, null }, products.Select(product => product["posts_sum_taggablesquantity"]));
        Assert.Equal(new object?[] { 1L, 0L, 0L }, products.Select(product => product["videos_count"]));
    }

    [Fact]
    public void KeepsMorphTypeConstraintsOutsideAggregateCallbackOrGroups()
    {
        using var db = OpenDatabase();
        var posts = Model.Query<Post>(db).WithMorphPivotCount<Product>("selected", "taggable", product =>
            product.QueryBuilder.Where("products.id", 99).OrWhere("products.id", 1)).OrderBy("id").Get();
        Assert.Equal(new object?[] { 1L, 0L }, posts.Select(post => post["selected_count"]));
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE orders (id INTEGER PRIMARY KEY, code TEXT); " +
            "CREATE TABLE products (id INTEGER PRIMARY KEY, code TEXT, price INTEGER, deleted_at TEXT); " +
            "CREATE TABLE order_product (order_id INTEGER, product_id INTEGER, quantity INTEGER, flag TEXT); " +
            "CREATE TABLE order_links (order_code TEXT, product_code TEXT, quantity INTEGER); " +
            "CREATE TABLE transactions (id INTEGER PRIMARY KEY, value INTEGER); " +
            "CREATE TABLE allocations (from_id INTEGER, to_id INTEGER, amount INTEGER); " +
            "CREATE TABLE posts (id INTEGER PRIMARY KEY); CREATE TABLE videos (id INTEGER PRIMARY KEY); " +
            "CREATE TABLE taggables (taggable_id INTEGER, taggable_type TEXT, product_id INTEGER, quantity INTEGER); " +
            "INSERT INTO orders VALUES (1,'o1'),(2,'o2'); INSERT INTO products VALUES (1,'p1',10,NULL),(2,'p2',20,NULL),(3,'p3',30,NULL); " +
            "INSERT INTO order_product VALUES (1,1,3,'yes'),(1,2,4,'no'),(1,3,5,'yes'); INSERT INTO order_links VALUES ('o1','p1',9),('o2','p2',6); " +
            "INSERT INTO transactions VALUES (1,1200),(2,-300),(3,-400),(4,-500); INSERT INTO allocations VALUES (1,2,300),(1,3,400),(1,4,500); " +
            "INSERT INTO posts VALUES (1),(2); INSERT INTO videos VALUES (1); INSERT INTO taggables VALUES (1,'post',1,2),(1,'post',2,3),(2,'post',2,4),(1,'video',1,7)";
        command.ExecuteNonQuery();
        return db;
    }
}
