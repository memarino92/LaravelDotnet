# Pagination

`Paginator<T>` supplies Laravel's simple pagination contract without calculating a total. Pass one look-ahead item beyond the page size: the paginator retains only the page items and records whether another page exists.

```csharp
var page = new Paginator<string>(new[] { "item3", "item4", "item5" }, perPage: 2, currentPage: 2);
// Items: item3, item4; HasMorePages: true; NextPageUrl: /?page=3
return Results.Json(page.ToDictionary());
```

`Items`, indexing and enumeration expose a read-only snapshot. `CurrentPage`, `PerPage`, `HasMorePages`, `HasPages`, `OnFirstPage`, `OnLastPage`, `FirstItem` and `LastItem` follow the native page context. Empty pages have null item positions. A zero page size retains no items while still detecting look-ahead input; negative sizes are rejected. Input enumerables are consumed once.

Constructor options accept `path`, `pageName`, `query` and `fragment`. `Options` returns a defensive snapshot of the original supplied options. Construction strips trailing path slashes except the root `/`; subsequent `SetPath` / `WithPath` calls retain their exact strings, as upstream. Page names and paths can be empty. A null/zero current page invokes the optional `currentPageResolver` with the configured page name; without a resolver it uses page one. Invalid negative resolved/supplied pages fall back to one. Host-provided resolution avoids global request state.

`Url`, `PreviousPageUrl`, `NextPageUrl` and `GetUrlRange` use the existing pinned RFC 3986 query encoder, including nested query values. `Appends` and `WithQueryString(currentQuery)` ignore the current page-name key; generated page values override constructor query values. `SetPageName` changes subsequent URL generation. Fragment `""` and `"0"` add no suffix; `Fragment(null)` leaves the fragment unchanged. `FragmentValue` reads it. Paths are retained as supplied rather than reparsed or normalized as URIs.

`HasMorePagesWhen` overrides the inferred look-ahead state. `Through` transforms retained items in place, returns the same paginator and optionally receives each zero-based index. It preserves page context and replaces items only after the transformation completes successfully.

`ToDictionary` returns the native simple metadata shape: current page/URL, data, first/previous/next page URLs, item positions, path and page size. It has no total or last-page count. `ToJson` and `ToPrettyJson` use the framework's .NET JSON conventions and accept `JsonSerializerOptions`; pretty JSON uses four-space indentation. JSON values match Laravel's metadata; slash and Unicode escape spelling follows the .NET serializer. The support array/JSON interfaces allow nesting a paginator in framework collection/fluent JSON. For ASP.NET Core responses, serialize `ToDictionary()` explicitly.

`LengthAwarePaginator<T>` remains available when the total count is known. `CursorPaginator<T>` handles cursor-based page boundaries. `SqliteQueryBuilder.SimplePaginate(connection, perPage, page, pageName, transaction)` and `ModelQuery<T>.SimplePaginate(perPage, page, pageName)` fetch one look-ahead row without issuing a count query. They replace previous offset/limit settings, preserve filters/projections/scopes and use caller transactions. The model method uses `Model.PerPage` (default 15) when its size is omitted, null or zero; override that property to configure a model default. The raw query method retains a supplied zero size. Global model scopes run during retrieval and can further constrain the page. Model queries hydrate and eager-load the fetched records before the extra item is trimmed, matching Laravel. Configure the returned path/query/fragment with the paginator methods.

The original nine Laravel `PaginatorTest` methods run unchanged. Reference fixtures compare look-ahead trimming, page resolution, options, metadata, URL ranges, query/fragment changes, transformations and JSON values. CLR checks cover single-use enumerables, defensive option snapshots and transformation failure behavior.

Count-aware model `Paginate()` also honors `Model.PerPage` when its size is omitted or zero. Its original two-integer signature remains available; the overload `Paginate(perPage, page, pageName, total)` supports custom page names and a caller-supplied total. A supplied total skips counting, and a zero total skips retrieval without changing existing offset/limit state. Automatic counting uses a separate scoped query; page scopes then apply during retrieval, so scope limits are retained. Caller transactions flow through both operations.

Count-aware `LinkCollection()` entries include the pinned numeric `page` metadata (null for unavailable previous/next links). Ellipsis entries keep their native shape without a page key. `LabelResolver` can provide live translations for `pagination.previous` and `pagination.next`; English defaults retain their existing HTML entities.

Length-aware constructor options are available through the overload `new LengthAwarePaginator<T>(items, total, perPage, currentPage, options, currentPageResolver)`, while the existing four-argument constructor remains available. Options include `path`, `pageName`, nested `query`, `fragment` and `onEachSide`; `Options` returns a defensive original snapshot. Null/zero pages use the optional named resolver. Length-aware pages preserve all supplied items, even when there are more than the configured page size, and support `Through`, framework array/JSON interfaces and four-space `ToPrettyJson`.

Both numbered paginator types share URL state. Constructor paths trim trailing slashes except `/`; `SetPath`/`WithPath` preserve later strings exactly. This corrects the older length-aware setter behavior that trimmed a later trailing slash. Fragments already embedded in a path are retained as literal path text. Array query appends and URL merges follow the pinned numeric-key reindexing rules; direct key appends retain their separate string-key comparison semantics. Empty paths/page names are supported. `Fragment(null)` leaves stored state unchanged; read it through `FragmentValue`.

`Cursor` tokens use Laravel-compatible default JSON spelling before URL-safe base64 encoding: lowercase Unicode escapes, escaped slashes, native floating-point notation and numeric parameter-key merging. Constructor parameters and returned nested values are snapshots. `FromEncoded` follows the native permissive base64 decoder, rejects invalid/incomplete JSON payloads, and accepts non-string input through an overload that returns null. Decoded direction values retain their original payload representation in `ToDictionary`/re-encoding while the typed direction properties apply PHP truthiness. The original boolean constructor remains available. Cursor array conversion integrates with framework collection/fluent values.

`CursorPaginator<T>` now exposes the native cursor metadata through `ToDictionary`, `ToJson` and `ToPrettyJson`: data, path, page size, next/previous tokens and their URLs. Its existing typed selector constructor remains available; the overload with `cursor` and `options` adds `path`, `cursorName`, nested `query` and `fragment` snapshots. The selector remains authoritative for cursor parameter names/primitive values, including qualified aliases or model/pivot values supplied by the host. `GetParametersForItem` returns a snapshot, and `GetCursorForItem(item, isNext)` builds a cursor explicitly.

Cursor pages share numbered-paginator URL rules through `SetPath`/`WithPath`, `SetCursorName`, `Appends`, `WithQueryString(currentQuery)` and `Fragment`. `Url(null)` omits a new cursor parameter while retaining supplied query values and the native trailing query delimiter. `NextPageUrl`/`PreviousPageUrl` return null when no boundary cursor exists. `CurrentCursor` retains the incoming cursor object. `Through` transforms retained items while preserving directional context; cursors are derived from the transformed values. Backward pages report `HasPages` using the direction-aware `HasMorePages` result, including the first page reached in reverse. Framework array/JSON interfaces support nesting cursor metadata in collection/fluent output.

For ASP.NET Core query input, `Cursor.FromEncoded(request.Query["cursor"])` accepts a single `StringValues` entry explicitly. Missing or multiple query values return null. This preserves normal query-string decoding alongside the object-input overload.

```csharp
var cursor = Cursor.FromEncoded(context.Request.Query["after"]);
var page = new SqliteQueryBuilder("users").OrderBy("id")
    .CursorPaginate(connection, perPage: 15, cursor: cursor)
    .SetPath("/users").SetCursorName("after");
return Results.Json(page.ToDictionary());
```

Model queries support `CursorPaginate(perPage: 15, cursor: cursor, cursorName: "after")`. Omitted or zero page sizes use the model's `PerPage` setting. Without explicit ordering, the model's qualified primary key supplies the order. Cursor pages hydrate models, apply scopes, eager load relations and use the caller's transaction; no count query is issued. Select every ordered attribute, and use a unique final ordering column to resolve ties. Date casts remain typed on models, serialize as UTC microsecond strings in page data, and use database date strings in cursor tokens. Models can override `SerializeDate` for their array/JSON date representation.

Qualified ordering preserves full parameter names in new tokens (`users.id`, for example); query pagination also accepts earlier suffix-only tokens. Existing offsets are retained. Raw queries require explicit ordering and allow zero-sized pages. To choose a raw cursor name at construction, use `CursorPaginate(connection, perPage, cursor, "after", transaction: null)`; the original transaction overload remains available.

```csharp
var page = Model.Query<User>(connection)
    .OrderBy("created_at").OrderBy("id")
    .CursorPaginate(15, Cursor.FromEncoded(context.Request.Query["after"]), "after")
    .SetPath("/users");
```

For chronological model cursor pages, `Model.Query<Post>(connection).Latest().CursorPaginate(15, cursor)` uses the model's configured creation timestamp. `Oldest()` reverses the order. Default timestamp columns are qualified when joins are present; explicitly supplied columns retain their names. For data with duplicate timestamps, append a unique tiebreaker with `OrderBy("posts.id")` and select both ordered fields.

`SqliteQueryBuilder.Union`/`UnionAll` compose with cursor pagination. Apply result ordering after the union and select all ordered fields in every arm, using matching output aliases when source column names differ. Cursor predicates resolve each arm's source expressions; forward and backward pages retain the shared output parameter names. Nested union cursors recursively constrain all arms in .NET, extending the pinned Laravel behavior. Ensure ordering tuples are unique across arms when retaining duplicates with `UnionAll`.

Model `Union`/`UnionAll` support the same cursor flow: align output columns, add result ordering after the union, then call `CursorPaginate`. Each model arm keeps its own scopes, while the paginator contains instances of the root model. Use `ToBase()` when composing scoped model SQL into a raw query.

Cursor pagination also composes with `FromSub(source, alias)`, including bound and union sources. Select the ordered output fields from the alias and use the outer query's connection/transaction. Model timestamp ordering follows Laravel's subquery-source rule: joined subquery sources retain an unqualified default timestamp; explicit qualified overrides remain available.
