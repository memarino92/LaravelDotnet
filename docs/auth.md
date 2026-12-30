# Authorization

## Authentication guards

`WithAuthentication("web", "api")` accepts the first authenticated scheme, updates the request principal, and selects that guard for later `Guard()` calls. If all schemes fail, the first scheme’s configured ASP.NET Core challenge runs. With no names, the default scheme is used. `AuthenticationManager.ShouldUse(name)` selects a default guard explicitly.

Supply an `EventDispatcher` to guards/managers to receive typed attempting, validated, failed, login, and logout events. Attempt events include a credential snapshot and remember flag. Successful handler sign-in precedes the login event, and handler sign-out precedes logout notification.

For cookie sessions, configure `services.AddAuthentication("web").AddCookie("web")`, register Laravel authentication/authorization services, and use ASP.NET Core authentication middleware. `Guard("web").LoginAsync(principal, remember: true)` issues a persistent cookie through the handler. Later requests resolve that identity through the same scheme, and `LogoutAsync` removes the session cookie.

`EloquentCredentialProvider<User>` accepts an open connection, an ASP.NET Core Identity `IPasswordHasher<User>`, and a model-to-principal factory. It looks up non-password credentials through Eloquent and verifies the supplied password against the raw stored hash. Password-only credentials are rejected. Supply a custom password-column name when needed. Automatic password rehashing remains pending.

`ICredentialProvider` validates credential dictionaries and returns a principal or null. `guard.AttemptAsync(provider, credentials, remember)` signs in on success. `ValidateAsync` checks credentials without establishing a session. Failed attempts preserve the current authenticated user. Providers receive cancellation tokens. Eloquent-backed providers are available.

Register `AddLaravelAuthentication()` alongside ASP.NET Core `AddAuthentication` and the desired handlers. Resolve the scoped `AuthenticationManager` and call `Guard("scheme")` for named guards or `Guard()` for defaults. Guards expose `UserAsync`, `CheckAsync`, `GuestAsync`, `IdAsync`, `LoginAsync`, and `LogoutAsync`. Login accepts a principal and an optional persistent-login flag. Cookie/token handling uses the configured ASP.NET Core handlers. Credential providers can be supplied to guard attempts.

Register request-scoped gates with `services.AddLaravelAuthorization((provider, gate) => ...)`. Authenticated `HttpContext.User` identities supply the user. Apply `WithAbility("edit", invocation => [invocation.GetArgument<Post>(0)])` to an endpoint to authorize bound arguments before its handler. Denials produce problem responses using the authorization status and message.

Register `IAuthorizationPolicy<TResource>` implementations with `gate.Policy(policy)`. The first ability argument selects a resource policy, with remaining arguments passed to it. Policy Before may decide early. Returning null from Authorize permits a named-ability fallback. Exact resource registrations take priority over assignable registrations.

`Gate` evaluates named abilities against a user resolver returning a .NET `ClaimsPrincipal`. Define callbacks returning booleans or `AuthorizationResponse` values, then call `Allows`, `Denies`, `Inspect`, or `Authorize`.

Guest users are represented by null and require `allowGuests: true` on an ability. `Before` callbacks may return true/false to override an ability or null to continue. Unknown abilities are denied.

`After` callbacks observe nullable results and may supply an undecided result. Their return values preserve existing allow/deny decisions and response metadata. `ForUser(principal)` copies definitions/hooks into a gate with a fixed identity. `Check`, `Any`, and `None` evaluate ability sequences.

Responses preserve messages, application codes, and optional HTTP statuses. `DenyAsNotFound` uses status 404. `Authorize` throws `AuthorizationDeniedException` on denial. General exception middleware, password reset, and additional user-store adapters remain pending.
