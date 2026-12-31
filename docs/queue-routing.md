# Queue routing and options

`QueueRoutes` assigns default queues and connections to command types. Exact types take precedence over base classes and interfaces. CLR marker interfaces supply the role of PHP queue-routing traits.

```csharp
using LaravelDotnet.Queue;

var routes = new QueueRoutes()
    .Set<GenerateReport>(queue: "reports", connection: "redis")
    .Set(new Dictionary<Type, object?>
    {
        [typeof(SendNotification)] = "notifications",
        [typeof(ImportAccounts)] = new QueueRoute("redis", "imports"),
        [typeof(RefreshIndex)] = new object?[] { "search", "indexing" },
    });
```

Bulk registration accepts a queue name, a `QueueRoute`, or a two-element connection/queue array. Registrations overwrite an existing type without changing its position. `All()` returns an independent dictionary snapshot. Its values are always typed `QueueRoute` records, including entries registered with a bare queue name; a bare name produces a null connection.

```csharp
routes.Forward(new Dictionary<string, object?>
{
    ["reports"] = "audit",
    ["emails"] = "mail",
}, connection: "cloud");

routes.ForwardedQueue("reports", "cloud"); // audit
routes.ForwardedQueue("reports", "redis"); // reports
```

A forward can select a connection, rename a queue, or do both. A null destination preserves the original name. A forward with a connection rewrites the queue only for that exact connection. The bus selects the forwarded connection and passes the original queue name to the driver; the driver applies `ForwardedQueue`. A registered type route takes precedence over forwarding, including a route with a null connection.

Queue and connection arguments accept enums in `Set`, `Forward`, `Queueable.OnQueue`, `Queueable.OnConnection`, `[Queue]` and `[Connection]`. As elsewhere in this port, `JsonStringEnumMemberName` defines string-backed names; enums without string metadata use their underlying numeric value. Represent a PHP unit enum by annotating its member with the case name.

```csharp
using System.Text.Json.Serialization;

public enum WorkQueue
{
    [JsonStringEnumMemberName("reports")] Reports,
}

[Queue(WorkQueue.Reports), Connection("redis")]
public sealed class GenerateReport : Queueable, IShouldQueue { }
```

Fluent null options clear the explicit value. Attributes reject null. Strings, enums, `Stringable`, booleans and numeric scalars convert to names; arrays and arbitrary objects are rejected. Public queue/connection members on jobs also accept enum values while preserving the existing attribute and explicit-option precedence.

## Reference coverage

The `queue-routing-options` suite executes all 12 original `QueueRoutesTest` methods and all 6 original `QueueAttributesTest` methods from the pinned Laravel source. Recorded operations replay against the .NET API, normalizing PHP's scalar or pair route representation into `QueueRoute`. Additional native attribute cases cover scalar coercion, integer-backed enums, stringable values and invalid inputs. CLR tests verify enum constants in actual attributes, fluent enum/null options, independent snapshots and route precedence.

Regenerate or verify with `./tools/fixtures.ps1 -Suite queue-routing-options -Php <pinned-php> [-Check]`.
