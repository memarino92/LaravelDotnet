# Model lifecycle hooks

Use `Model.Create<T>()` to create models with lifecycle initialization after their constructor and field initializers finish. Hydration uses this factory automatically. Calling `new T()` remains ordinary CLR construction; call `InitializeModelLifecycle()` explicitly afterward if needed. This timing is the .NET adaptation of Laravel constructor initialization.

Parameterless static `Boot()` and methods marked `[Boot]` run once per concrete model type. Parameterless instance methods marked `[Initialize]` run on each factory creation and hydration. Public inherited hooks can supply reusable base-class behavior in place of PHP traits. CLR private methods in base classes follow CLR reflection visibility. Initialization hooks also run after restoring a model itself from a managed command snapshot, preserving native wake-up behavior. Hook exceptions are unwrapped and retain identity.

`Model.AddGlobalScope<T>(name, query => ...)` registers named constraints for a model type. Scope callbacks receive the actual ModelQuery<T>. `HasGlobalScope<T>(name)` inspects registration. `ClearBootedModels()` clears boot state and registered scopes; the next factory creation boots that type again. Registry operations and boot-once execution are protected by a reentrant lock.

Queries initialize a prototype before applying registered global scopes once per query instance. `WithoutGlobalScopes()` bypasses them. Default queued model restoration bypasses global scopes and soft-delete filtering, matching Laravel restoration queries. Application overrides of NewQueryForRestoration control their own query configuration.

The final original ModelSerializationTest method verifies initial toggles, three named scopes, clearing, and snapshot wake-up toggles. Its assertions execute unchanged in the pinned PHP harness and are replayed in CLR using a model factory and inherited hook methods as the trait adaptation. Additional SQLite tests verify actual filtering, unscoped restoration, boot-once behavior and hook exception identity. General Eloquent scope/provider and trait compatibility continue as part of the broader framework port.
