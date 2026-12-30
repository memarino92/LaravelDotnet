using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Database;

// DatabaseEloquentModelTest::testPushNoRelations/testPushEmptyOneRelation/testPushOneRelation/
// testPushEmptyManyRelation/testPushManyRelation/testPushCircularRelations.
public sealed class ModelPushTests
{
    private sealed class Node : Model
    {
        public override string Table => "nodes";
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
    }
    private sealed class CustomNode : Model
    {
        public int PushCalls { get; private set; }
        public override string Table => "nodes";
        public override bool Push(System.Data.Common.DbConnection connection, System.Data.Common.DbTransaction? transaction = null)
        {
            PushCalls++;
            return base.Push(connection, transaction);
        }
    }

    [Theory]
    [InlineData("none")]
    [InlineData("null")]
    [InlineData("empty")]
    public void PushSavesRootWithNoRelatedModels(string shape)
    {
        using var db = OpenDatabase();
        var root = NewNode("Root");
        if (shape == "null") root.SetRelation("child", null);
        if (shape == "empty") root.SetRelation("children", Array.Empty<Node>());
        Assert.True(root.Push(db));
        Assert.True(root.Exists);
        Assert.Equal(1L, root.GetKey());
        Assert.Equal("Root", Model.Find<Node>(db, 1)!["name"]);
        Assert.Equal("2026-03-26 00:00:00", Model.Find<Node>(db, 1)!["updated_at"]);
        Assert.Equal(1, Model.Query<Node>(db).Count());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PushSavesSingularAndPluralGraphsDepthFirst(bool plural)
    {
        using var db = OpenDatabase();
        var root = NewNode("Root");
        var child = NewNode("Child");
        var grandchild = NewNode("Grandchild");
        var sibling = NewNode("Sibling");
        child.SetRelation("child", grandchild);
        root.SetRelation("children", plural ? new[] { child, sibling } : child);
        Assert.True(root.Push(db));
        Assert.Equal(1L, root.GetKey());
        Assert.Equal(2L, child.GetKey());
        Assert.Equal(3L, grandchild.GetKey());
        Assert.Equal("Grandchild", Model.Find<Node>(db, 3)!["name"]);
        Assert.False(root.IsDirty());
        Assert.False(child.IsDirty());
        if (plural)
        {
            Assert.Equal(4L, sibling.GetKey());
            Assert.Equal("Sibling", Model.Find<Node>(db, 4)!["name"]);
        }
        else Assert.False(sibling.Exists);
    }

    [Fact]
    public void PushCircularRelationsSavesEachActiveObjectOnce()
    {
        using var db = OpenDatabase();
        var root = NewNode("Root");
        var first = NewNode("First");
        var second = NewNode("Second");
        root.SetRelation("self", root);
        root.SetRelation("children", new[] { first, second });
        foreach (var child in new[] { first, second })
        {
            child.SetRelation("parent", root);
            child.SetRelation("self", child);
        }
        var events = new EventDispatcher();
        var saved = new List<string>();
        events.Listen("eloquent.saved: " + typeof(Node).FullName, context => { saved.Add((string)((Node)context.Payload[0]!)["name"]!); });
        foreach (var node in new[] { root, first, second }) node.EventDispatcher = events;
        Assert.True(root.Push(db));
        Assert.Equal(new[] { "Root", "First", "Second" }, saved);
        Assert.Equal(3, Model.Query<Node>(db).Count());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CancellationStopsTraversalWithoutImplicitRollback(bool cancelRoot)
    {
        using var db = OpenDatabase();
        var root = NewNode("Root");
        var first = NewNode("First");
        var second = NewNode("Second");
        root.SetRelation("children", new[] { first, second });
        var events = new EventDispatcher();
        events.Listen("eloquent.saving: " + typeof(Node).FullName, _ => false);
        (cancelRoot ? root : first).EventDispatcher = events;
        Assert.False(root.Push(db));
        Assert.Equal(!cancelRoot, root.Exists);
        Assert.False(first.Exists);
        Assert.False(second.Exists);
        Assert.Equal(cancelRoot ? 0 : 1, Model.Query<Node>(db).Count());
    }

    [Fact]
    public void ExistingChildrenKeepTheirOwnDirtyFieldsAndEvents()
    {
        using var db = OpenDatabase();
        var root = NewNode("Root");
        var child = NewNode("Child");
        root.SetRelation("child", child);
        Assert.True(root.Push(db));
        var events = new EventDispatcher();
        var observed = new List<string>();
        foreach (var name in new[] { "saving", "updating", "updated", "saved" })
            events.Listen("eloquent." + name + ": " + typeof(Node).FullName, _ => { observed.Add(name); });
        child.EventDispatcher = events;
        child["name"] = "Changed";
        Assert.True(root.Push(db));
        Assert.Equal(new[] { "saving", "updating", "updated", "saved" }, observed);
        Assert.Equal("Changed", Model.Find<Node>(db, child.GetKey()!)!["name"]);
        Assert.False(child.IsDirty());
    }

    [Fact]
    public void QuietPushSuppressesEventsAcrossTheGraphThenRestoresDispatchers()
    {
        using var db = OpenDatabase();
        var root = NewNode("Root");
        var child = NewNode("Child");
        root.SetRelation("child", child);
        child.SetRelation("parent", root);
        var events = new EventDispatcher();
        var count = 0;
        events.Listen("eloquent.saving: " + typeof(Node).FullName, _ => { count++; return false; });
        root.EventDispatcher = child.EventDispatcher = events;
        Assert.True(root.PushQuietly(db));
        Assert.Equal(2, Model.Query<Node>(db).Count());
        Assert.Equal(0, count);
        Assert.Same(events, root.EventDispatcher);
        Assert.Same(events, child.EventDispatcher);
        Assert.False(root.Save(db));
        Assert.False(child.Save(db));
        Assert.Equal(2, count);
    }

    [Fact]
    public void GraphWritesShareTheSuppliedTransaction()
    {
        using var db = OpenDatabase();
        var root = NewNode("Root");
        var child = NewNode("Child");
        root.SetRelation("child", child);
        using (var transaction = db.BeginTransaction())
        {
            Assert.True(root.Push(db, transaction));
            Assert.Equal(2, Model.Query<Node>(db, transaction).Count());
            transaction.Rollback();
        }
        Assert.Equal(0, Model.Query<Node>(db).Count());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailureUnwindsRecursionAndQuietScopesForRetry(bool quiet)
    {
        using var db = OpenDatabase();
        var root = NewNode("Root");
        var child = NewNode("Root"); // Unique name fails after the root has saved.
        root.SetRelation("child", child);
        Assert.Throws<SqliteException>(() => quiet ? root.PushQuietly(db) : root.Push(db));
        Assert.True(root.Exists);
        Assert.False(child.Exists);
        child["name"] = "Retry";
        var events = new EventDispatcher();
        var saved = 0;
        events.Listen("eloquent.saved: " + typeof(Node).FullName, _ => { saved++; });
        root.EventDispatcher = child.EventDispatcher = events;
        Assert.True(root.Push(db));
        Assert.Equal(2, saved);
        Assert.Equal("Retry", Model.Find<Node>(db, child.GetKey()!)!["name"]);
    }

    [Fact]
    public void LoadedNullItemsAreSkippedAndNoForeignKeysAreInferred()
    {
        using var db = OpenDatabase();
        var root = NewNode("Root");
        var child = NewNode("Child");
        root.SetRelation("children", new Node?[] { null, child, null });
        Assert.True(root.Push(db));
        Assert.Equal(2, Model.Query<Node>(db).Count());
        Assert.Null(Model.Find<Node>(db, child.GetKey()!)!["parent_id"]);
    }

    [Fact]
    public void SharedModelsOutsideTheActivePathRetainTheirSaveEvents()
    {
        using var db = OpenDatabase();
        var root = NewNode("Root");
        var shared = NewNode("Shared");
        root.SetRelation("first", shared);
        root.SetRelation("second", shared);
        var events = new EventDispatcher();
        var saved = 0;
        events.Listen("eloquent.saved: " + typeof(Node).FullName, _ => { saved++; });
        shared.EventDispatcher = events;
        Assert.True(root.Push(db));
        Assert.Equal(2, saved);
        Assert.Equal(2, Model.Query<Node>(db).Count());
    }

    [Fact]
    public void RelationshipsLoadedBySavedEventsParticipateInThePush()
    {
        using var db = OpenDatabase();
        var root = NewNode("Root");
        var child = NewNode("Child");
        var events = new EventDispatcher();
        events.Listen("eloquent.saved: " + typeof(Node).FullName, _ => { root.SetRelation("child", child); });
        root.EventDispatcher = events;
        Assert.True(root.Push(db));
        Assert.True(child.Exists);
        Assert.Equal("Child", Model.Find<Node>(db, child.GetKey()!)!["name"]);
    }

    [Fact]
    public void QuietPushPreservesDerivedPushBehavior()
    {
        using var db = OpenDatabase();
        var root = new CustomNode();
        root["name"] = "Root";
        var child = new CustomNode();
        child["name"] = "Child";
        root.SetRelation("child", child);
        Assert.True(root.PushQuietly(db));
        Assert.Equal(1, root.PushCalls);
        Assert.Equal(1, child.PushCalls);
        Assert.Equal(2, Model.Query<Node>(db).Count());
    }

    private static Node NewNode(string name)
    {
        var node = new Node();
        node["name"] = name;
        return node;
    }

    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE nodes (id INTEGER PRIMARY KEY, parent_id INTEGER, name TEXT UNIQUE, created_at TEXT, updated_at TEXT)";
        command.ExecuteNonQuery();
        return db;
    }
}
