# Queued model identifiers

Direct queueable command fields and auto-properties containing `IQueueableEntity` or `IQueueableCollection` are captured as model identifiers. Snapshots retain class, ID, loaded relation names, connection name and custom collection class. Model attributes are reloaded at execution time.

```csharp
services.AddLaravelSyncQueue();
services.AddLaravelQueuedModels((provider, name) =>
    provider.GetRequiredService<MyWriteConnections>().Get(name));
```

The resolver returns an open application-owned write connection. The framework does not dispose it. Keep the service scope alive for execution. `ModelIdentifierRestorer` can also be constructed directly and passed to `QueueCommandSerializer`; otherwise service-aware snapshots resolve it from the handler scope. Unconfigured model restoration throws a clear exception. Managed snapshot bodies remain diagnostic, process-local representations, not a durable transport format.

`Model` implements `IQueueableEntity`. Its default identity is the primary key and `ConnectionName` supplies the named connection. `GetQueueableRelations` includes loaded relationships with corresponding model methods and nested queueable relations, deduplicates paths and prevents recursion. Models using the explicit `BuildRelationship` API may override `IsQueueableRelation` to declare valid relationship names.

`ModelCollection` implements `IQueueableCollection`. It preserves ID order and duplicates, intersects loaded relation names, and rejects mixed model types or connections. Custom collections derive from ModelCollection. Restored collections expose original numeric positions through `RestoredKeys`, including gaps left by deleted rows; normal CLR list indexing remains contiguous.

Direct ModelIdentifier.Id values accept one-dimensional CLR arrays, including int[], long[], nullable value arrays and reference arrays. They restore collections with the same ordering, duplicate identity and missing-row filtering as object[]. Nonzero array lower bounds are preserved in RestoredKeys. Empty typed arrays retain custom collection types without opening a connection. Rectangular arrays fail explicitly because collection IDs require a flat sequence; scalar strings remain single model identifiers. A byte[] retains single-model binary-key semantics for BLOB primary keys.

Default restoration uses the primary key and includes soft-deleted models. A missing single model throws `ModelNotFoundException` with an empty ID list, matching native first-or-fail restoration. Collection restoration drops missing rows and reorders remaining models to requested queueable IDs. Override `Model.NewQueryForRestoration(connection, ids)` and `GetQueueableId` together for alternate keys. Return an `IModelRestorationQuery`, for example a `ModelRestorationQuery<T>` wrapping a configured model query.

Relations reload through the model's existing `BuildRelationship` definitions. Repeated paths reuse loaded relationships. `[WithoutRelations]` applies to a command class, inherited class, field or auto-property. Ordinary arrays of models are not treated as a queueable collection; use ModelCollection. Nested ordinary objects retain managed graph-copy behavior.

Chain snapshots support service-aware restoration. Re-capturing a command retains already captured immutable snapshots rather than copying live database resources. The queued handler applies existing missing-model deletion/failure, batch accounting and hidden unique-lock cleanup policies when database restoration fails.

## Reference scope

The pinned fixture runs all 23 original ModelSerializationTest methods for empty collections, ordering, deleted rows, custom collections, typed properties, custom queueable IDs, morph maps and relationship restoration. It also observes ten native identifier cases and four native SQLite restoration cases. CLR tests replay their results and cover scoped restoration, custom lookup keys, relation suppression, loaded relationship reuse and current-row reads.

The fixture has no remaining methods from this upstream test class. Full native PHP serialization byte layout and additional relation query-count parity remain further work. [Pivot identifiers](queued-pivot-identifiers.md) now cover standalone custom pivot collections. No claim of complete SerializesModels parity is made by this slice. The broader port continues with these cases.

## Morph-map aliases

Pass an application `MorphMap` as the optional second argument to `AddLaravelQueuedModels(connectionResolver, morphMap)` to enable alias capture. The registered ModelIdentifierSerializer stores MorphAlias beside the CLR class metadata. Restoration resolves aliases through the executing application's map, permitting an alias to map to a replacement model type. Unmapped model types keep their CLR identity. An existing captured alias without a current registration throws a clear InvalidOperationException; it never silently restores the previous CLR type.

Direct users pass the same map to ModelIdentifierSerializer and ModelIdentifierRestorer. ModelIdentifier.GetClass(map) resolves the current mapping. Configuration is application-local rather than Laravel's static ModelIdentifier switch. The native fixture executes both original morph-map tests, including exact PHP serialization assertions, before normalizing their identifier metadata for CLR comparison. Managed command serialization remains its own documented representation.

Relationship replay includes all five original single/collection reload cases and preserves the exact four-query assertion for the single-model default-eager-load scenario. Nested CLR model lists contribute common nested relation paths, matching native Eloquent collections.

Original connection tests replay against separate SQLite databases with conflicting row values, and verify resolver selections. Mixed-connection collections fail before any restoration query. The three original relation-suppression cases retain their native serialization assertions and compare restored CLR state, including ordinary value objects.

The original nested-pivot regression also executes to completion. CLR replay builds real many-to-many rows, attaches cyclic user/role state to loaded pivots, captures a command, and verifies restoration reloads roles without treating pivot-only relationships as model relation paths. Standalone custom pivot collections are covered by [pivot identifiers](queued-pivot-identifiers.md).

`ModelIdentifierSerializer.SerializeProperties(command)` exposes serialized property values with public names, protected `\0*\0` keys and leaf-private `\0<CLR full name>\0` keys. It recognizes auto-property backing fields and excludes inherited private members. The native parent-property layout test retains its exact byte assertion before metadata normalization. Command snapshots exclude inherited private model references; ordinary managed base state continues to use the existing graph-copy rules. This view does not reproduce PHP object bytes.

[Model lifecycle hooks](model-lifecycle.md) provide the factory/hydration and snapshot wake-up adaptation used by the final original method. Complete coverage of this test class does not establish complete framework or durable-worker parity.
