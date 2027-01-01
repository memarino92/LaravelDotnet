# Queued pivot identifiers

`Pivot` is subclassable for application pivot types with a stable table. Configure the pivot keys in the public parameterless constructor and override Table:

```csharp
public sealed class Collaborator : Pivot
{
    public Collaborator() => SetPivotKeys("project_id", "user_id");
    public override string Table => "project_users";
}
```

Without a primary key, queue identity is `foreignColumn:foreignValue:relatedColumn:relatedValue`. A non-null primary key takes precedence, including zero. Composite restoration uses parameterized column/value predicates and bypasses global scopes. Malformed composite identities throw InvalidOperationException. As in Laravel's delimiter format, colon-containing key values are unsuitable for composite identities.

`MorphPivot` adds the morph column/discriminator pair. `SetMorphType` and `SetMorphClass` configure these values; subclasses can set protected metadata in their constructor. Restoration includes the discriminator predicate so matching numeric keys belonging to another morph class are excluded.

Use the [queued model registration](queued-model-identifiers.md) and put a custom pivot or ModelCollection of pivots in a direct command property. Custom classes must have public parameterless constructors, a stable Table override and key metadata needed for subsequent writes. Dynamically configured base Pivot objects from relationship loaders do not provide a stable table through their CLR class alone; use a configured subclass for standalone queue identity.

Pivot collection restoration returns database query order, removes missing rows and returns each matched row once even when identifiers repeat. It follows Laravel's special pivot branch rather than ordinary model ID reordering and relation loading. Restored pivot models retain the identifier connection name. Hydration instances retain custom pivot types and key/morph metadata.

The pinned `queued-pivot-identifiers` suite executes all four original EloquentPivotSerializationTest methods with real SQLite and preserved assertions, including save-after-restore. Nine additional native observations cover primary-key precedence and collection order. CLR tests replay those observations and verify morph isolation. Native PHP class names in discriminator values are retained as reference data in the fixture; applications choose their own discriminator strings. These managed command snapshots remain process-local; durable worker transports are further work.
