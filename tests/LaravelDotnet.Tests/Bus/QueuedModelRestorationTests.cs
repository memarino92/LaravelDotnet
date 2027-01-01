using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Xunit;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Tests.Bus;

public class QueuedModelRestorationTests
{
    [Fact]
    public void RestoresCurrentRowsIncludingSoftDeletedAndThrowsForMissingSingleModels()
    {
        using var db = Open(); var connections = new List<string?>();
        var restorer = new ModelIdentifierRestorer(name => { connections.Add(name); return db; });
        var identifier = new ModelIdentifier(typeof(Record), 2, [], "write");
        var model = Assert.IsType<Record>(restorer.Restore(identifier));
        Assert.Equal("deleted", model.GetAttribute("name")); Assert.Equal("write", model.ConnectionName);
        using (var update = db.CreateCommand()) { update.CommandText = "UPDATE records SET name='updated' WHERE id=2"; update.ExecuteNonQuery(); }
        Assert.Equal("updated", Assert.IsType<Record>(restorer.Restore(identifier)).GetAttribute("name"));
        var failure = Assert.Throws<ModelNotFoundException>(() => restorer.Restore(new ModelIdentifier(typeof(Record), 99, [], "write")));
        Assert.Equal(typeof(Record), failure.ModelType); Assert.Empty(failure.Ids);
        Assert.All(connections, name => Assert.Equal("write", name));
    }
    [Fact]
    public void CollectionDropsMissingRowsPreservesOrderDuplicatesAndCustomType()
    {
        using var db = Open(); var restorer = new ModelIdentifierRestorer(_ => db);
        var identifier = new ModelIdentifier(typeof(Record), new object?[] { 2, 99, 1, 2 }, [], null).UseCollectionClass(typeof(CustomModels));
        var models = Assert.IsType<CustomModels>(restorer.Restore(identifier));
        Assert.Equal(new[] { "deleted", "first", "deleted" }, models.Select(model => model.GetAttribute("name")));
        Assert.Same(models[0], models[2]);
        var empty = new ModelIdentifier(null, Array.Empty<object?>(), [], "unused").UseCollectionClass(typeof(CustomModels));
        Assert.Empty(Assert.IsType<CustomModels>(new ModelIdentifierRestorer(_ => throw new Exception("Unexpected connection")).Restore(empty)));
        var ordinary = new object(); Assert.Same(ordinary, restorer.Restore(ordinary));
    }
    [Fact]
    public void CommandSnapshotsReloadDirectModelPropertiesAndNeverCaptureAttributeSecrets()
    {
        using var db = Open(); var model = new Record(); model.SetAttribute("id", 1); model.SetAttribute("secret", "capture-secret");
        var serializer = new QueueCommandSerializer(new ModelIdentifierRestorer(_ => db));
        var snapshot = serializer.Capture(new Command { Model = model, Label = "before" });
        Assert.DoesNotContain("capture-secret", snapshot.Body);
        using (var update = db.CreateCommand()) { update.CommandText = "UPDATE records SET name='latest' WHERE id=1"; update.ExecuteNonQuery(); }
        var restored = Assert.IsType<Command>(snapshot.Restore()); Assert.NotSame(model, restored.Model);
        Assert.Equal("latest", restored.Model.GetAttribute("name")); Assert.Equal("before", restored.Label);
        using (var delete = db.CreateCommand()) { delete.CommandText = "DELETE FROM records WHERE id=1"; delete.ExecuteNonQuery(); }
        Assert.Throws<ModelNotFoundException>(() => snapshot.Restore());
    }
    [Fact]
    public void UnboundCapturedSnapshotsRestoreUsingTheActiveServiceScopeAndSurviveRecapture()
    {
        using var db = Open(); var model = new Record(); model.SetAttribute("id", 1);
        var serializer = new QueueCommandSerializer(); var captured = serializer.Capture(new Command { Model = model });
        Assert.Throws<InvalidOperationException>(() => captured.Restore());
        using var services = new ServiceCollection().AddSingleton(new ModelIdentifierRestorer(_ => db)).BuildServiceProvider();
        Assert.Equal("first", Assert.IsType<Command>(Assert.IsAssignableFrom<IServiceAwareQueueCommandSnapshot>(captured).Restore(services)).Model.GetAttribute("name"));
        var head = new Command { Model = model }; head.Chain([new Command { Model = model }]);
        var recaptured = serializer.Capture(head);
        var restored = Assert.IsType<Command>(Assert.IsAssignableFrom<IServiceAwareQueueCommandSnapshot>(recaptured).Restore(services));
        var tail = Assert.IsType<Command>(Assert.IsAssignableFrom<IServiceAwareQueueCommandSnapshot>(Assert.Single(restored.Chained)).Restore(services));
        Assert.Equal("first", tail.Model.GetAttribute("name"));
    }
    private sealed class Command : Queueable { public Record Model { get; set; } = null!; public string Label { get; set; } = ""; }
    [Fact]
    public void NativeSqliteRestorationResultsMatch()
    {
        using var fixture = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-model-identifiers.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            var kind = row.GetProperty("kind").GetString()!; if (!kind.StartsWith("restore-", StringComparison.Ordinal)) continue;
            using var db = Open(); var restorer = new ModelIdentifierRestorer(_ => db);
            object id = kind == "restore-collection" ? new object?[] { 2, 99, 1, 2 } : kind == "restore-missing" ? 99 : 2;
            var identifier = new ModelIdentifier(typeof(Record), id, [], "write");
            if (kind == "restore-missing")
            {
                var failure = Assert.Throws<ModelNotFoundException>(() => restorer.Restore(identifier));
                Assert.Equal(row.GetProperty("error").GetProperty("ids").EnumerateArray().Select(value => value.GetInt32()), failure.Ids.Select(Convert.ToInt32)); continue;
            }
            object Shape(Model model) => new { id = model.GetKey(), name = model.GetAttribute("name"), connection = model.ConnectionName };
            var result = restorer.Restore(identifier); var shape = result is ModelCollection models ? models.Select((model, index) => (key: models.RestoredKeys![index].ToString(), value: Shape(model))).ToDictionary(entry => entry.key, entry => entry.value) : Shape(Assert.IsType<Record>(result));
            Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(row.GetProperty("output").GetRawText()), System.Text.Json.JsonSerializer.SerializeToNode(shape)));
        }
    }
    [Fact]
    public void OriginalCollectionAssertionsReplay()
    {
        using var fixture = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-model-identifiers.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            if (row.GetProperty("kind").GetString() != "original") continue;
            using var db = Open(); using (var clear = db.CreateCommand()) { clear.CommandText = "DELETE FROM records"; clear.ExecuteNonQuery(); }
            var source = row.GetProperty("source").GetString(); var assertions = new List<object[]>();
            var emails = source == "testItCanUnserializeACollectionInCorrectOrderAndHandleDeletedModels" ? new[] { "2@laravel.com", "3@laravel.com", "1@laravel.com" } : source == "testItSerializesAnEmptyCollection" ? [] : new[] { "mohamed@laravel.com", "taylor@laravel.com" };
            foreach (var email in emails) { using var add = db.CreateCommand(); add.CommandText = "INSERT INTO records(name) VALUES ($email)"; add.Parameters.AddWithValue("$email", email); add.ExecuteNonQuery(); }
            var models = new ModelQuery<Record>(db).Get().OrderByDescending(model => model.GetAttribute("name")?.ToString()).ToArray();
            var identifier = new ModelIdentifier(typeof(Record), models.Select(model => model.GetKey()).ToArray(), [], null);
            if (source == "testItCanUnserializeCustomCollection") identifier.UseCollectionClass(typeof(CustomModels));
            if (source == "testItCanUnserializeACollectionInCorrectOrderAndHandleDeletedModels") { using var delete = db.CreateCommand(); delete.CommandText = "DELETE FROM records WHERE name='2@laravel.com'"; delete.ExecuteNonQuery(); }
            var restored = Assert.IsAssignableFrom<ModelCollection>(new ModelIdentifierRestorer(_ => db).Restore(identifier));
            if (source == "testItCanUnserializeCustomCollection") { Assert.IsType<CustomModels>(restored); assertions.Add(["instance", "ModelSerializationTestCustomUserCollection"]); }
            else if (source != "testItSerializesAnEmptyCollection")
            {
                if (emails.Length == 3) assertions.Add(["count", restored.Count]);
                assertions.Add(["same", restored.First().GetAttribute("name")!]); assertions.Add(["same", restored.Last().GetAttribute("name")!]);
            }
            else Assert.Empty(restored);
            Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(row.GetProperty("assertions").GetRawText()), System.Text.Json.JsonSerializer.SerializeToNode(assertions)));
        }
    }
    [Fact]
    public void CustomQueueableIdentityUsesTheModelsRestorationQuery()
    {
        using var db = Open(); var restorer = new ModelIdentifierRestorer(_ => db);
        var identifier = new ModelIdentifier(typeof(NamedRecord), new object?[] { "deleted", "absent", "first" }, [], "write");
        var models = Assert.IsType<ModelCollection>(restorer.Restore(identifier));
        Assert.Equal(new[] { "deleted", "first" }, models.Select(model => model.GetQueueableId()));
        Assert.Equal(new[] { 0, 2 }, models.RestoredKeys);
    }
    public sealed class NamedRecord : Model
    {
        public override string Table => "records";
        public override object? GetQueueableId() => GetAttribute("name");
        public override IModelRestorationQuery NewQueryForRestoration(System.Data.Common.DbConnection connection, IReadOnlyList<object?> ids)
        {
            var query = new ModelQuery<NamedRecord>(connection); query.QueryBuilder.WhereIn("name", ids);
            return new ModelRestorationQuery<NamedRecord>(query);
        }
    }
    [Theory]
    [InlineData("normal", true)]
    [InlineData("property", false)]
    [InlineData("inherited", false)]
    public void SnapshotRelationLoadingHonorsPropertyAndInheritedSuppression(string kind, bool loaded)
    {
        using var db = Open();
        using (var alter = db.CreateCommand()) { alter.CommandText = "ALTER TABLE records ADD COLUMN child_id INTEGER; UPDATE records SET child_id=1 WHERE id=2"; alter.ExecuteNonQuery(); }
        var model = new RelatedRecord(); model.SetAttribute("id", 2); model.SetRelation("Child", new Record());
        object command = kind switch { "property" => new SuppressedProperty { Model = model }, "inherited" => new InheritedSuppression { Model = model }, _ => new RelationCommand { Model = model } };
        var snapshot = new QueueCommandSerializer(new ModelIdentifierRestorer(_ => db)).Capture(command);
        var restored = snapshot.Restore();
        var restoredModel = (RelatedRecord)restored.GetType().GetProperty("Model")!.GetValue(restored)!;
        Assert.Equal(loaded, restoredModel.RelationLoaded("Child"));
        if (loaded) Assert.Equal("first", Assert.IsType<Record>(restoredModel.GetRelation("Child")).GetAttribute("name"));
    }
    [Fact]
    public void RepeatedRelationPathsReuseLoadedModels()
    {
        using var db = Open();
        using (var alter = db.CreateCommand()) { alter.CommandText = "ALTER TABLE records ADD COLUMN child_id INTEGER; UPDATE records SET child_id=1 WHERE id=2"; alter.ExecuteNonQuery(); }
        RelatedRecord.RelationsBuilt = 0;
        var result = Assert.IsType<RelatedRecord>(new ModelIdentifierRestorer(_ => db).Restore(new ModelIdentifier(typeof(RelatedRecord), 2, new[] { "Child", "Child", "Child" }, null)));
        Assert.Equal(1, RelatedRecord.RelationsBuilt); Assert.True(result.RelationLoaded("Child"));
    }
    public sealed class RelatedRecord : Model
    {
        public static int RelationsBuilt;
        public override string Table => "records";
        public void Child() { }
        protected override IModelRelation BuildRelationship(string name, System.Data.Common.DbConnection connection, System.Data.Common.DbTransaction? transaction)
        {
            if (name != "Child") return base.BuildRelationship(name, connection, transaction);
            RelationsBuilt++; return BelongsTo<Record>(connection, "child_id", transaction: transaction);
        }
    }
    private sealed class RelationCommand : Queueable { public RelatedRecord Model { get; set; } = null!; }
    private sealed class SuppressedProperty : Queueable { [WithoutRelations] public RelatedRecord Model { get; set; } = null!; }
    [WithoutRelations] private class SuppressedBase : Queueable { public RelatedRecord Model { get; set; } = null!; }
    private sealed class InheritedSuppression : SuppressedBase { }
    [Fact]
    public void RegisteredQueueRestoresCurrentModelsAndDeletesMissingModels()
    {
        using var db = Open();
        using var root = new ServiceCollection().AddLaravelSyncQueue().AddLaravelQueuedModels((_, name) => { Assert.Equal("write", name); return db; }).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        var model = new Record { ConnectionName = "write" }; model.SetAttribute("id", 1);
        ExecutableModelCommand.Seen = null;
        services.GetRequiredService<LaravelDotnet.Bus.BusDispatcher>().Dispatch(new ExecutableModelCommand { Model = model });
        Assert.Equal("first", ExecutableModelCommand.Seen);
        using (var delete = db.CreateCommand()) { delete.CommandText = "DELETE FROM records WHERE id=1"; delete.ExecuteNonQuery(); }
        ExecutableModelCommand.Seen = null;
        services.GetRequiredService<LaravelDotnet.Bus.BusDispatcher>().Dispatch(new ExecutableModelCommand { Model = model });
        Assert.Null(ExecutableModelCommand.Seen);
    }
    [DeleteWhenMissingModels] private sealed class ExecutableModelCommand : Queueable, IShouldQueue
    {
        public static object? Seen;
        public Record Model { get; set; } = null!;
        public void Handle() => Seen = Model.GetAttribute("name");
    }
    private static SqliteConnection Open()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using var command = db.CreateCommand(); command.CommandText = "CREATE TABLE records (id INTEGER PRIMARY KEY, name TEXT, deleted_at TEXT); INSERT INTO records VALUES (1,'first',NULL),(2,'deleted','2026-01-01')"; command.ExecuteNonQuery(); return db;
    }
    public sealed class Record : Model { public override string Table => "records"; public override bool UsesSoftDeletes => true; }
    public sealed class CustomModels : ModelCollection { }
}
