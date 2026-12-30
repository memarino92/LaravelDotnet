# Authorization

`Gate` evaluates named abilities against a user resolver returning a .NET `ClaimsPrincipal`. Define callbacks returning booleans or `AuthorizationResponse` values, then call `Allows`, `Denies`, `Inspect`, or `Authorize`.

Guest users are represented by null and require `allowGuests: true` on an ability. `Before` callbacks may return true/false to override an ability or null to continue. Unknown abilities are denied.

Responses preserve messages, application codes, and optional HTTP statuses. `DenyAsNotFound` uses status 404. `Authorize` throws `AuthorizationDeniedException` on denial. HTTP exception mapping, policies, after callbacks, authentication guards, and user stores remain pending.
