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
    [Theory]
    [InlineData("int")]
    [InlineData("long")]
    [InlineData("nullable")]
    public void ValueTypedModelIdArraysReplayNativeCollectionRestoration(string kind)
    {
        using var fixture = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-model-identifiers.json")));
        var expected = fixture.RootElement.GetProperty("cases").EnumerateArray().Single(row => row.GetProperty("kind").GetString() == "restore-collection").GetProperty("output");
        Array ids = kind switch { "int" => new int[] { 2, 99, 1, 2 }, "long" => new long[] { 2, 99, 1, 2 }, _ => new int?[] { 2, 99, 1, 2 } };
        using var db = Open(); var identifier = new ModelIdentifier(typeof(Record), ids, [], "write"); var models = Assert.IsType<ModelCollection>(new ModelIdentifierRestorer(_ => db).Restore(identifier));
        var actual = models.Select((model, index) => (key: models.RestoredKeys![index].ToString(), value: new { id = model.GetKey(), name = model.GetAttribute("name"), connection = model.ConnectionName })).ToDictionary(entry => entry.key, entry => entry.value);
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(expected.GetRawText()), System.Text.Json.JsonSerializer.SerializeToNode(actual))); Assert.Same(ids, identifier.Id); Assert.Same(models[0], models[2]);
    }
    [Fact]
    public void EmptyTypedArraysRetainCollectionClassWithoutOpeningAConnectionAndRectangularArraysFailClearly()
    {
        var restorer = new ModelIdentifierRestorer(_ => throw new Exception("Unexpected connection"));
        Assert.Empty(Assert.IsType<CustomModels>(restorer.Restore(new ModelIdentifier(null, Array.Empty<int>(), [], null).UseCollectionClass(typeof(CustomModels)))));
        var error = Assert.Throws<ArgumentException>(() => restorer.Restore(new ModelIdentifier(typeof(Record), new int[1, 2], [], null))); Assert.Equal("Id", error.ParamName);
    }
    [Fact]
    public void ByteArraysKeepSingleModelBinaryPrimaryKeySemantics()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); byte[] key = [0, 1, 2, 255];
        using (var schema = db.CreateCommand()) { schema.CommandText = "CREATE TABLE records (id BLOB PRIMARY KEY, name TEXT, deleted_at TEXT)"; schema.ExecuteNonQuery(); }
        using (var insert = db.CreateCommand()) { insert.CommandText = "INSERT INTO records (id,name) VALUES (@id,'binary')"; insert.Parameters.AddWithValue("@id", key); insert.ExecuteNonQuery(); }
        var model = Assert.IsType<BinaryRecord>(new ModelIdentifierRestorer(_ => db).Restore(new ModelIdentifier(typeof(BinaryRecord), key, [], null)));
        Assert.Equal(key, Assert.IsType<byte[]>(model.GetKey())); Assert.Equal("binary", model.GetAttribute("name"));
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
            object id;
            if (kind == "restore-offset-collection") { var array = Array.CreateInstance(typeof(int), new[] { 4 }, new[] { 5 }); foreach (var (value, index) in new[] { 2, 99, 1, 2 }.Select((value, index) => (value, index))) array.SetValue(value, index + 5); id = array; }
            else id = kind == "restore-collection" ? new int[] { 2, 99, 1, 2 } : kind == "restore-missing" ? 99 : 2;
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
            var source = row.GetProperty("source").GetString();
            if (source == "testItCanRunModelBootsAndTraitInitializations") continue; // Replayed by ModelLifecycleTests.
            if (source == "test_model_serialization_structure") continue; // Replayed by QueuedModelVisibilityTests.
            if (source == "testItCanUnserializeNestedRelationshipsWithoutPivot") continue; // Replayed by QueuedPivotRelationRegressionTests.
            if (source!.StartsWith("test_it_respects_without_relations", StringComparison.Ordinal)) continue; // Replayed by QueuedModelSuppressionReferenceTests.
            if (source is "testItSerializeUserOnDefaultConnection" or "testItSerializeUserOnDifferentConnection" or "testItFailsIfModelsOnMultiConnections") continue; // Replayed by QueuedModelConnectionReferenceTests.
            if (source!.StartsWith("testItReloads", StringComparison.Ordinal)) continue; // Replayed by QueuedModelRelationReferenceTests.
            if (source!.StartsWith("test_it_users_morphmap", StringComparison.Ordinal)) continue; // Replayed by QueuedModelMorphAliasTests.
            if (source is "testItSerializesTypedProperties" or "test_serialization_types_empty_custom_eloquent_collection" or "testItSerializesACollectionUsingQueueableIdentifiers") continue; // Replayed by TypedPropertyAssertionsReplay.
            var assertions = new List<object[]>();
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
    [Fact]
    public void TypedPropertyAssertionsReplay()
    {
        using var db = Open(); var serializer = new QueueCommandSerializer(new ModelIdentifierRestorer(_ => db));
        using (var update = db.CreateCommand()) { update.CommandText = "UPDATE records SET name='mohamed@laravel.com' WHERE id=1; UPDATE records SET name='taylor@laravel.com' WHERE id=2"; update.ExecuteNonQuery(); }
        var models = new ModelQuery<Record>(db).WithTrashed().Get(); foreach (var model in models) model.ConnectionName = "write";
        var restored = Assert.IsType<TypedCommand>(serializer.Capture(new TypedCommand(models[0], 5, new[] { "James", "Taylor", "Mohamed" })).Restore());
        var collection = Assert.IsType<TypedCollectionCommand>(serializer.Capture(new TypedCollectionCommand { Models = new ModelCollection(models) }).Restore());
        var assertions = new List<object?[]> { new object?[] { "same", restored.Model.ConnectionName }, new object?[] { "same", restored.Model.GetAttribute("name") }, new object?[] { "same", restored.GetId() }, new object?[] { "same", restored.GetNames() } };
        foreach (var model in collection.Models) { assertions.Add(["same", model.ConnectionName]); assertions.Add(["same", model.GetAttribute("name")]); }
        Assert.Null(restored.UninitializedModel);
        using var fixture = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-model-identifiers.json")));
        var row = fixture.RootElement.GetProperty("cases").EnumerateArray().Single(row => row.TryGetProperty("source", out var source) && source.GetString() == "testItSerializesTypedProperties");
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(row.GetProperty("assertions").GetRawText()), System.Text.Json.JsonSerializer.SerializeToNode(assertions)));
        var empty = Assert.IsType<TypedCustomCommand>(serializer.Capture(new TypedCustomCommand()).Restore()); Assert.IsType<CustomModels>(empty.Models); Assert.Empty(empty.Models);
        var emptyRow = fixture.RootElement.GetProperty("cases").EnumerateArray().Single(row => row.TryGetProperty("source", out var source) && source.GetString() == "test_serialization_types_empty_custom_eloquent_collection");
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(emptyRow.GetProperty("assertions").GetRawText()), System.Text.Json.JsonSerializer.SerializeToNode(new object[] { new object[] { "true", true } })));
    }
    [Fact]
    public void OriginalQueueableIdentifierOrderingAssertionReplays()
    {
        using var db = Open();
        using (var update = db.CreateCommand()) { update.CommandText = "UPDATE records SET name='01KAV6RF9H3W4X7C2QPMJ8N5TY' WHERE id=1; UPDATE records SET name='01KAV6S3E6F8R9V2Z7YCN4MPTW' WHERE id=2"; update.ExecuteNonQuery(); }
        var users = new ModelQuery<NamedRecord>(db).Get();
        var identifier = new ModelIdentifierSerializer().Serialize(new ModelCollection([users[1], users[0]]));
        var restored = Assert.IsType<ModelCollection>(new ModelIdentifierRestorer(_ => db).Restore(identifier));
        var assertions = new object[] { new object[] { "same", restored.Select(model => model.GetKey()).ToArray() } };
        using var fixture = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-model-identifiers.json")));
        var row = fixture.RootElement.GetProperty("cases").EnumerateArray().Single(row => row.TryGetProperty("source", out var source) && source.GetString() == "testItSerializesACollectionUsingQueueableIdentifiers");
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(row.GetProperty("assertions").GetRawText()), System.Text.Json.JsonSerializer.SerializeToNode(assertions)));
    }
    private class TypedCommand(Record model, int id, string[] names) : Queueable
    {
        public Record Model { get; set; } = model;
        public Record? UninitializedModel { get; set; }
        protected int Id = id;
        private string[] names = names;
        public int GetId() => Id;
        public string[] GetNames() => names;
    }
    private sealed class TypedCollectionCommand : Queueable { public ModelCollection Models { get; set; } = new(); }
    private sealed class TypedCustomCommand : Queueable { public CustomModels Models { get; set; } = new(); }
    private static SqliteConnection Open()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using var command = db.CreateCommand(); command.CommandText = "CREATE TABLE records (id INTEGER PRIMARY KEY, name TEXT, deleted_at TEXT); INSERT INTO records VALUES (1,'first',NULL),(2,'deleted','2026-01-01')"; command.ExecuteNonQuery(); return db;
    }
    public sealed class BinaryRecord : Model { public override string Table => "records"; public override bool Incrementing => false; }
    public sealed class Record : Model { public override string Table => "records"; public override bool UsesSoftDeletes => true; }
    public sealed class CustomModels : ModelCollection { }
}
