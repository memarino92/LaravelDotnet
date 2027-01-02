# Database

## SQLite select queries

`new SqliteQueryBuilder("users").Select("users.name as display_name").Distinct()` builds a distinct projection. The default projection is `*`. Call `ToSql()` to inspect the SQL or `CreateCommand(connection, transaction)` to execute it through ADO.NET. The transaction is optional. Dispose the returned command after use.

`Select("name")` replaces the selected columns. `AddSelect("email", "created_at")` appends columns in order and skips names already selected. To include every table column along with an aliased column, start with `Select("*")` before calling `AddSelect`.

Chain `OrderBy("email").OrderByDesc("age")` to sort by email ascending, then age descending. `Reorder("name", "desc")` replaces all previous ordering. `Reorder()` clears it.

`OrderBy("id").ForPage(2, 15)` returns rows 16 through 30 in ID order. Page numbers start at one and the default page size is 15. Call `Limit(count)` and `Offset(count)` to set the two values independently. `Limit(null)` clears the row limit.

`Select("team", "role").GroupBy("team", "role")` returns one row per team and role combination. Repeated `GroupBy` calls append grouping columns. SQLite groups rows before applying ordering and pagination.

`WhereColumn("updated_at", ">", "created_at")` compares two columns in each row. Omit the operator for equality. Chain `WhereColumn` for AND or `OrWhereColumn` for OR. Both sides accept qualified column names.

Use `WhereNull("deleted_at")` or `WhereNotNull("verified_at")` to test for SQL nulls. Passing multiple columns requires every column to satisfy the check. The `OrWhereNull` and `OrWhereNotNull` variants append one OR condition per column.

`Where("id", 1)` tests equality against a bound value. Use `Where("age", ">=", 18)` for an explicit comparison or `OrWhere("name", name)` to add an alternative. `CreateCommand` binds each value to its named parameter. Equality and inequality with null compile to SQL null checks.

`WhereBetween("age", 18, 65)` matches ages from 18 through 65, including both endpoints. `WhereNotBetween` selects values outside that range. Use `OrWhereBetween` or `OrWhereNotBetween` to add an alternative range. Both endpoints are bound as command parameters.

`WhereBetweenColumns("weight", "min_weight", "max_weight")` uses each row’s own minimum and maximum as inclusive bounds. Use `WhereNotBetweenColumns` for values outside the bounds, or `OrWhereBetweenColumns` and `OrWhereNotBetweenColumns` to append an alternative. All three column names may be table-qualified.

`WhereValueBetween(timestamp, "starts_at", "ends_at")` finds rows whose interval includes the supplied timestamp. `WhereValueNotBetween` finds rows whose interval excludes it. The corresponding `OrWhereValueBetween` and `OrWhereValueNotBetween` methods append an alternative condition.

`WhereIn("id", ids)` matches any value in a sequence, and `WhereNotIn` excludes those values. Each item gets its own parameter. An empty inclusion list matches no rows, and an empty exclusion list matches all rows. Use `OrWhereIn` or `OrWhereNotIn` to append an alternative condition.

`WhereLike("name", "Jane%")` uses SQLite LIKE, which ignores ASCII letter case by default. Pass `caseSensitive: true` to use SQLite GLOB with Laravel’s pattern conversion. In both modes, `%` matches any sequence and `_` matches one character. Use `WhereNotLike`, `OrWhereLike`, and `OrWhereNotLike` for exclusions and alternatives.

`WhereNullSafeEquals("nickname", nickname)` compares a bound value with a column and treats two nulls as equal. Use `OrWhereNullSafeEquals` for an alternative condition. `Where("nickname", "<=>", nickname)` also supports Laravel’s null-safe equality operator.

`WhereNot("status", "draft")` negates an equality comparison. Use `WhereNot("score", "<", 50)` to negate an explicit comparison or `OrWhereNot` to append a negated alternative. Each call negates only its own condition.

`WhereDate("created_at", new DateOnly(2025, 1, 2))` matches timestamps on that calendar day. Supply a comparison such as `">="` before the date to select a range, or call `OrWhereDate` to append an alternative. Values can be ISO date strings, `DateOnly`, `DateTime`, or `DateTimeOffset`. Typed values use their own calendar date.

`WhereTime("created_at", new TimeOnly(22, 0))` matches 22:00:00 on any calendar day. Use `OrWhereTime` for an alternative or supply a comparison such as `">="` before the value. Typed times and timestamps bind their clock time to whole seconds. Strings bind verbatim, so use `HH:mm:ss` for exact equality.

`WhereDay("created_at", 1).WhereMonth("created_at", 5)` matches May 1 in any year. Add `WhereYear("created_at", 2014)` to select a specific year. Each method accepts an optional comparison operator before the value and has an `OrWhere` counterpart. Pass an integer, a numeric string, or a date whose corresponding part should be used.

`Latest().Limit(1)` selects the newest row by `created_at`. Use `Oldest()` for ascending order or pass another column, as in `Latest("updated_at")`. Both append to any existing ordering.

`ForPageAfterId(20, lastId)` selects up to 20 rows with IDs greater than the cursor in ascending ID order. `ForPageBeforeId` selects smaller IDs in descending order. Pass null to start with all non-null IDs or supply a third argument to use another integer column. Both methods retain ordering on other columns ahead of the cursor column.

`query.Exists(connection)` executes a SQLite existence check using the query’s current filters, bindings, and pagination. `DoesntExist(connection)` returns true when the query has no rows. Both accept an optional transaction and leave the builder ready for reuse.

`query.ExistsOr(connection, fallback)` returns `true` when the query matches a row. On an empty result it calls the fallback and returns its value. `DoesntExistOr` reverses the condition and calls the fallback only when a row exists. Both methods return `object?` to accommodate either result.

`query.Count(connection)` counts rows matching the query. Pass a column to count its non-null values, or use `query.Distinct().Count(connection, "name")` to count unique non-null names. Counting preserves the builder’s selected columns and ordering for subsequent queries.

`Sum`, `Average`, `Min`, and `Max` take a connection, column name, and optional transaction. They respect filters and `Distinct()`. When there are no non-null values, `Sum` returns zero and the others return null. `Average` returns a nullable double. The other three preserve SQLite’s scalar result type.

`query.Get(connection)` returns a list of rows keyed by result column name, with SQL nulls represented by C# nulls. Use `Get(connection, ["id", "name"])` to select columns for one call. An existing `Select` takes precedence. Use aliases to give identically named columns separate keys. An empty result returns an empty list.

`First(connection)` applies a limit of one and returns a row or null. `Find(connection, id)` adds an equality filter on `id` before fetching the first row. Both retain those query changes on the builder. Use `FirstOrFail(connection)` to throw `RecordNotFoundException` for an empty result. All three accept optional columns and a transaction.

`FindOr(connection, id, fallback)` returns the matching row or calls the fallback and returns its value. Pass selected columns after the fallback to limit the returned fields. The return type is `object?` because the fallback can supply a different type.

`Sole(connection)` requires exactly one matching row and accepts the same optional columns and transaction as `First`. It sets a two-row limit to detect duplicates. An empty result throws `RecordsNotFoundException`. A second row throws `MultipleRecordsFoundException` with a `Count` of two.

`Value(connection, "name")` returns the first matching row’s name, or null if no row matches. `SoleValue(connection, "name")` requires exactly one matching row and uses the same exceptions as `Sole`. Either method returns null for a SQL null. An earlier `Select` takes precedence, in which case the first selected field supplies the value.

`JoinSub(subquery, "latest", "users.id", "latest.user_id")` joins a typed query as a derived table. `LeftJoinSub` and `RightJoinSub` support the same equality/comparison overloads, or an `Action<SqliteJoinClause>` for grouped conditions and bound values. `CrossJoinSub(subquery, "summary")` adds an unconditioned derived table. Subquery projections, filters, grouping, HAVING and ordering are retained. Bindings from each subquery and join clause get independent parameter names, including nested subqueries. The SQL and bindings are captured when the join is added, so later source-query edits do not change it. Explicit outer projections avoid duplicate column names. Cloning and caller transactions apply as with ordinary joins; joined updates use the derived table to select target rows. [Laravel subquery join tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseQueryBuilderTest.php#L3897)

`new SqliteQueryBuilder("users").Insert(connection, new Dictionary<string, object?> { ["email"] = email })` inserts one row. Each value is bound separately. An empty dictionary succeeds without inserting a row. Supply an optional transaction to include the insert in a larger operation.

Pass a sequence of row dictionaries to `Insert` to insert a batch in one SQLite statement. Each row must supply the same columns, in any order. An empty sequence succeeds without writing.

`InsertOrIgnore(connection, rows)` uses SQLite’s `INSERT OR IGNORE` conflict handling and returns the number of rows inserted. It accepts one row or a batch. For example, a batch with two existing unique keys and one new key returns one.

`InsertOrIgnoreReturning(connection, rows, returning: ["id", "email"], uniqueBy: "email")` returns row dictionaries for successful inserts only. It accepts a single dictionary or a batch; omitted returning columns mean `*`. The conflict target can be a string or a sequence for composite unique constraints. Omit it to ignore conflicts with any unique key. This operation uses `ON CONFLICT DO NOTHING`: NOT NULL, CHECK and foreign-key failures still throw, and a named target does not suppress conflicts on other unique constraints. The target must match a database unique constraint. Defaults and generated values are available in returned rows, and SQL null becomes null. Empty inputs return an empty list without executing. Empty projection/target lists are rejected for nonempty input. Every batch row must have the same columns; dictionary order may differ. Optional transactions apply to the whole statement. Read filters, selections and pagination on the builder do not affect the insert. [Laravel SQLite returning-insert tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseQueryBuilderTest.php#L4580)

`target.InsertUsing(connection, ["email"], source.Select("address"))` inserts rows returned by the source query in a single statement and returns the inserted row count. Source filters and bindings apply. Pass an empty target column list to use table column order, or use `InsertOrIgnoreUsing` to skip SQLite constraint conflicts. Both methods accept a transaction.

`InsertGetId(connection, values)` inserts one row and returns its SQLite row ID as a `long`. Pass an integer key column as the third argument to return that column. An empty dictionary inserts the table’s default values. This method uses SQLite’s `RETURNING` clause and accepts an optional transaction.

`query.Where("id", 1).Update(connection, values)` writes the supplied column values and returns SQLite’s affected-row count. With no filter it updates the whole table. A limit selects target row IDs using the query’s ordering and offset. Values are bound independently of filter parameters, and the optional transaction applies to the write.

`query.Where("email", email).Delete(connection)` deletes matching rows and returns the affected count. Pass an ID as the second argument to add an `id` equality filter. Without an ID or filters, the delete applies to every row. Ordered limits, offsets with a limit, and the optional transaction work as for `Update`.

`Increment(connection, "votes")` adds one in the database. `Decrement` subtracts one. Supply a decimal amount to change the step, or use `IncrementEach` and `DecrementEach` with a dictionary of column amounts. Extra column assignments run in the same update and take precedence when a column appears in both dictionaries.

`Upsert(connection, rows, ["email"], ["name"])` inserts new rows and updates only the name when an email already exists. The conflict columns must match a unique constraint. Omit the update list to update all supplied fields. An explicitly empty update list runs a regular insert and returns one on success for a nonempty batch.

`WhereColumn([new("first_name", "last_name"), new("updated_at", ">", "created_at")])` groups column comparisons in parentheses and joins them with AND. `OrWhereColumn` joins the group to the query with OR and uses OR inside the group. A two-argument `ColumnComparison` uses equality.

`Join("contacts", "users.id", "contacts.user_id")` adds an inner join on equality. Supply an explicit comparison between the column names for other operators. `LeftJoin` retains unmatched base rows and `CrossJoin("colors")` pairs every base row with every color. Qualify selected columns when the tables share names.

Pass a callback to `Join` or `LeftJoin` for multiple column conditions. For example, `Join("contacts", j => j.On("users.id", "contacts.id").OrOn("users.name", "contacts.name"))` matches either column pair. Additional `On` calls combine conditions with AND.

Inside a join callback, `Where("contacts.active", 1)` and `OrWhere` compare a column to a bound value. For example, `LeftJoin("contacts", j => j.On("users.id", "contacts.user_id").Where("contacts.active", 1))` retains users without active contacts.

To exclude soft-deleted contacts while keeping every user, use `LeftJoin("contacts", j => j.On("users.id", "contacts.user_id").WhereNull("contacts.deleted_at"))`. Join callbacks also support `WhereNotNull`, `OrWhereNull`, and `OrWhereNotNull`.

Inside a join callback, `WhereIn("contacts.kind", kinds)` restricts matching contacts to the supplied list. Use `WhereNotIn` for exclusions and the corresponding `OrWhereIn` or `OrWhereNotIn` for alternatives. Each item is bound separately.

Group join conditions with a nested callback, for example `j.On("users.id", "contacts.id").Where(g => g.Where("contacts.country", "US").OrWhere("contacts.is_partner", 1))`. Both alternatives must still match the user ID. Groups can contain other groups, and `OrOn` or `OrWhere` can append a group as an alternative.

`RightJoin("contacts", "users.id", "contacts.user_id")` retains unmatched contacts and returns null for their user columns. `CrossJoin` accepts an optional column comparison, as in `CrossJoin("colors", "sizes.code", "=", "colors.code")`. Both methods also accept a join callback.

`JoinWhere("photos", "photos.visible", "=", 1)` creates an inner join whose ON condition compares a column to a bound value. `LeftJoinWhere` and `RightJoinWhere` use the same arguments for outer joins.

`GroupBy("team").Having("team", ">", 1)` filters grouped rows before ordering. Use `OrHaving` for alternatives. Both methods accept a selected alias and default to equality when the operator is omitted. `Count(connection)` counts the groups that pass the filter.

`HavingBetween("team_id", 1, 3)` keeps groups within an inclusive range. When given an array of bounds, it uses the first two values after flattening nested arrays.

`HavingNull("email")` keeps groups whose email is null. Use `HavingNotNull` for groups with a value. Both accept selected aliases. Chain checks with `OrHavingNull` or `OrHavingNotNull` when either condition may match.

Pass a callback to group conditions with parentheses, as in `OrHaving(group => group.Having("team", "sales").Having("active", true))`. The parent query imports the callback’s HAVING conditions and their parameters.

`OrHavingBetween("team_id", 10, 20)` combines an inclusive range with preceding HAVING conditions using OR. It accepts the same bounds as `HavingBetween`.

`HavingNotBetween("team_id", 2, 4)` excludes the inclusive range. Use `OrHavingNotBetween` to combine the exclusion with preceding conditions using OR.

`HavingRaw("count(*) > 1")` filters groups using a SQL expression. `OrHavingRaw` joins the expression with OR. These string overloads accept trusted SQL text. Use the comparison methods for bound application values.

Supply raw expression values as additional arguments, for example `HavingRaw("count(*) > ?", 1)`. Each unnumbered `?` placeholder receives a bound parameter. Placeholders inside quoted SQL tokens and comments are preserved. The number of values must match the placeholders.

`GroupByRaw("substr(team, 1, ?)", 1)` groups rows by a SQL expression with bound values. Calls append to existing grouping columns. Grouping parameters remain independent of HAVING parameters.

`WhereRaw("id = ? or email = ?", 1, "foo")` accepts a SQL condition with bound values. `OrWhereRaw` joins a condition using OR. The same conditions apply to reads, updates, and deletes. SQL text should come from the application, with user values supplied through placeholders.

Pass a callback to `Where` or `OrWhere` to group conditions with parentheses. For example, `Where(group => group.Where("name", "a").OrWhere("name", "b"))` matches either name as one condition. Groups can nest and retain their bound values.

`WhereNot(group => group.Where("name", "a").OrWhere("name", "b"))` negates the entire group. `OrWhereNot` combines a negated group with preceding conditions using OR.

`Where`, `OrWhere`, `WhereNot`, and `OrWhereNot` also accept a dictionary of column values or a sequence of `ValueComparison` records. A record accepts a column and value for equality, or a column, operator, and value. Collections form one parenthesized group. OR variants join their entries using OR.

`OrderByRaw("case when email = ? then 0 else 1 end", "priority@example.com")` appends ordering by a SQL expression with bound values. `Reorder()` and `Reorder("email")` clear raw ordering parameters along with the replaced expressions.

`WhereAny(columns, "like", "%term%")` matches one or more columns. `WhereAll` requires every column to match, and `WhereNone` negates the OR group. Each defaults to equality when the operator is omitted and also accepts a sequence of condition callbacks.

`OrWhereAny`, `OrWhereAll`, and `OrWhereNone` combine the corresponding group with preceding conditions using OR. They accept the same columns, operators, values, and callback sequences as the AND variants.

`WhereRowValues(["last_update", "order_number"], "<", [1, 2])` compares a row tuple to bound values. `OrWhereRowValues` joins with OR. Column and value counts must match and be positive.

`new SqlExpression("last_update + 1")` represents trusted SQL used as a comparison value. It is embedded directly by WHERE and HAVING comparisons and row tuples, while surrounding ordinary values remain bound parameters. Construct expressions from application SQL.

`Select("team").SelectRaw("count(*) + ? as total", 1)` appends a SQL projection with bound values. Calling `Select` again replaces all projections and clears their parameters. Raw aggregate aliases can be used in HAVING conditions.

`GetCountForPagination(connection)` returns the total before the page’s limit, offset, and ordering. Grouped queries count matching groups through a subquery, retaining HAVING filters and projection bindings. The original query remains available to fetch its page. Supply a column to count its non-null values or distinct values when `Distinct()` is set.

`Paginate(connection, perPage: 15, page: 2)` fetches a page and returns a `LengthAwarePaginator` containing items, total, current and last page, item positions, and navigation flags. It applies the page limit to the builder. The generic paginator can also wrap an existing item sequence.

Configure paginator links with `SetPath("/users")`, `SetPageName("page")`, `Appends(query)`, and `Fragment("results")`. `Url(page)` generates a page URL, preserving an existing query string and encoding appended values. `PreviousPageUrl` and `NextPageUrl` return null at the respective boundaries.

`GetUrlRange(2, 4)` maps each page in an inclusive range to its URL and supports descending ranges. A paginator implements `IReadOnlyList<T>`, allowing indexing, counting, and enumeration of the current page’s items.

`ToDictionary()` and `ToJson()` expose Laravel-style pagination metadata, items, and navigation links. `LinkCollection()` returns previous/next links and a sliding page window with ellipses. Configure nearby page counts with `OnEachSide(3)`.

`Cursor` stores ordered pagination parameters and a next/previous direction. `Encode()` creates a URL-safe token and `Cursor.FromEncoded(token)` decodes it, returning null for malformed tokens. `Parameter(name)` requires the named value to exist.

`CursorPaginator<T>` accepts fetched items including one look-ahead item, a page size, and a function selecting cursor parameters from an item. It trims look-ahead items, reverses backward query results, and exposes `NextCursor` and `PreviousCursor` at the appropriate boundaries.

`OrderBy("team").OrderByDesc("id").CursorPaginate(connection, perPage: 15, cursor: cursor)` traverses rows using bound lexicographic predicates and one look-ahead row. Select all ordering columns and include a unique tie-breaker. The method applies cursor filtering and ordering to the builder. Explicit column orders are required. Raw-order cursor expressions remain pending.

Cursor ordering can reference selected aliases, including `SelectRaw("id + ? as rank", 10).OrderBy("rank")`. Cursor predicates use the original selected expression while cursor tokens retain the alias and selected value.

`InRandomOrder()` appends SQLite’s `RANDOM()` ordering. Combine it with `Limit` to sample rows. `Reorder` clears random ordering.

## Schema inspection

`new SqliteSchemaBuilder(connection)` inspects an open SQLite connection. `HasTable` and `HasView` distinguish tables from views. `GetColumnListing`, `HasColumn`, and `HasColumns` include generated columns and compare names case-insensitively. Use a schema-qualified name such as `other.posts` for attached databases. An optional constructor transaction keeps inspection in the caller’s transaction.

`GetColumns(table)` returns typed column metadata with normalized SQLite type definitions, nullability, SQL defaults, primary-key positions, and stored/virtual generation kinds. `GetColumnType(table, column)` returns the base type name. Pass `fullDefinition: true` to retain size and precision. Generated expressions and collations are still pending.

`GetIndexes(table)` returns index names, ordered columns, and unique/primary flags. `HasIndex(table, name)` checks a name case-insensitively. Pass a sequence of columns to match exact column order, and optionally `"unique"` or `"primary"` to restrict the index kind. Expression SQL and partial-index predicates remain pending.

`GetForeignKeys(table)` returns ordered local/referenced columns, referenced tables, and normalized update/delete actions. `HasForeignKey(table, columns)` checks an exact local-column sequence. SQLite metadata supplies no constraint names or foreign schemas, so those properties are null. Omitted referenced columns are represented by null entries.

`Rename(from, to)`, `Drop(table)`, and `DropIfExists(table)` execute SQLite table operations with quoted identifiers. Rename keeps the table in its current schema. Operations participate in the constructor transaction, allowing rollback.

`Create("users", table => { table.Id(); table.String("name"); table.Text("notes").Nullable(); })` creates a table from a typed blueprint. Common integer, string, text, boolean, datetime, and binary columns are available. Column modifiers include `Primary()`, `AutoIncrement()`, `Nullable()`, and `Default(value)`. Use `SqlExpression` for SQL defaults such as `CURRENT_TIMESTAMP`. SQLite string lengths are accepted for API compatibility and do not constrain stored values.

Use `table.Primary("user_id", "team_id")` and `table.Unique("team_id", "user_id")` for composite constraints. A column’s `Unique()` modifier adds a single-column constraint. SQLite assigns names to indexes backing these inline constraints. Explicit index naming is still pending.

`table.Foreign("parent_id").References("id").On("parents").CascadeOnDelete()` creates a foreign key. Both column lists may contain multiple entries. Actions include `CascadeOnUpdate`, `RestrictOnDelete`, `NullOnDelete`, and validated `OnDelete`/`OnUpdate` strings. Enable SQLite foreign-key enforcement on the connection when required.

`Table("users", table => table.Text("notes").Nullable())` adds columns to an existing table. Multiple additions run atomically within a savepoint and respect the caller’s transaction. Adding table-level constraints to existing tables still requires rebuild support, which is pending.

Additional blueprint types include integer-size aliases, `Float`, `Double`, `Decimal`, `Char`, text-size aliases, `Json`, `Jsonb`, `Uuid`, `Ulid`, `Date`, `Time`, `Timestamp`, and `Year`. SQLite uses integer storage for integer-size aliases, numeric for decimal, text for default JSON types, and varchar for character identifiers. `Timestamps()` adds nullable created/updated timestamps, and `SoftDeletes()` adds a nullable deletion timestamp. Native JSON configuration remains pending.

Column modifiers `VirtualAs("price * 2")` and `StoredAs("price * 3")` define generated expressions using trusted SQL. Generated columns cannot also specify defaults or primary keys. `Collation("nocase")` assigns a quoted SQLite collation name.

`table.Index(new[] { "team_id", "email" }, "team_email_lookup")` creates a named index. Omit its name for the conventional table/columns/index name. `table.Unique(new[] { "email" }, "unique_email")` creates a named unique index. Both work in `Create` and `Table` callbacks. Table creation and its indexes execute atomically.

`RenameColumn(table, from, to)` renames a column and lets SQLite update dependent indexes. `DropColumns(table, columns)` removes a batch atomically. `DropIndex(name)` removes an index and accepts schema-qualified names. SQLite rejects operations that violate dependent constraints.

`GetTables()` lists user tables across attached schemas, including temporary tables. Pass a schema to filter. `GetTableListing()` returns qualified names by default, with `schemaQualified: false` for bare names. `GetViews(schema)` returns view names and SQL definitions. Table-size metadata remains pending.

## Running migrations

`Migration` pairs a unique name with Up/Down callbacks receiving a connection and transaction. `new SqliteMigrator(connection).Run(migrations)` sorts by name, skips applied migrations, and records each successful Up callback in the same transaction. A failed migration rolls back its schema/data and history. Previously completed migrations remain applied. Pass `step: true` for one batch per migration.

`Rollback(migrations)` runs Down callbacks for the latest batch in reverse migration-name order. Pass `steps` to select that many migrations across batches. Each Down callback and history deletion commit together. Missing migration definitions are skipped and retain their history. Failed Down callbacks roll back their own changes.

`Reset(migrations)` runs all available applied Down callbacks in reverse applied order across batches. Missing definitions keep their history. Reset uses the same per-migration transactions as rollback and leaves the history table available for later runs.

`ForeignId("person_id").Constrained()` infers the `people` table and `id` column using the existing pluralizer. Supply a table and referenced column explicitly when needed. Apply `Nullable()` before `Constrained()`, then configure actions on the returned foreign-key definition. `ForeignUuid` and `ForeignUlid` provide character identifier columns.

Pass an `EventDispatcher` as the migrator’s `events` argument to receive typed `MigrationStarted` and `MigrationEnded` events for Up/Down callbacks. Events carry the migration, method, and name. Ended events include elapsed milliseconds and run inside the migration transaction before history is committed. Listener failures roll back that migration.

`DatabaseTransactions(connection).Transaction(transaction => ...)` commits a callback’s result or rolls back on failure. Nested calls on the same manager use savepoints. `AfterCommit(action)` queues actions until the outermost commit and discards actions registered in rolled-back scopes. An after-commit callback failure propagates after the data is committed. Deadlock retry and async callbacks remain pending.

Model `OrFail` helpers join an active managed transaction on the same `DbConnection` instance. Nested helper operations and creation-conflict attempts using its transaction discard after-commit callbacks registered in failed savepoint scopes. Helpers can also accept a manually opened `DbTransaction`; they leave commit, rollback and disposal of that outer transaction to the caller. Providers without savepoint support participate without nested rollback isolation.

## Eloquent model state

Derive from `Database.Eloquent.Model` to use attribute access, original snapshots, dirty tracking, and last-change snapshots. `ForceFill` assigns values directly. `SetRawAttributes(values, sync: true)` hydrates a clean snapshot. `SyncChanges()` captures pending changes and `SyncOriginal()` marks current values clean.

`Model.Fill(values)` applies mass-assignment rules. Override protected `Fillable` and `Guarded` collections to configure attributes. Models are fully guarded by default and throw `MassAssignmentException` when filled. Explicit fillable entries take precedence. `ForceFill` bypasses guarding. Schema-based guardable-column discovery remains pending.

Override `Casts` with attribute-to-cast definitions for `integer`, `boolean`, `float`/`double`, `string`, and `decimal:places`. Reads and original-value access apply casts, and dirty tracking compares cast values. Null remains null. Decimal casts return fixed-precision strings.

JSON casts `array`, `json`, and `object` expose decoded `JsonNode` values and store serialized JSON. Reassign modified values to persist them. Object paths such as `options->enabled` update one nested value while preserving siblings and obey exact fillable entries during `Fill`. Numeric array-path assignment remains pending.

`model.Save(connection)` inserts new models or updates dirty attributes through the query builder. Table names default to plural snake-case class names. Override `Table`, `KeyName`, or `Incrementing` when needed. `Model.Find<T>(connection, id)` hydrates a clean existing model, and `Delete` removes it. Updates use the original primary key, allowing key changes. Optional transactions are passed through.

Models enable `Timestamps` by default. Inserts populate missing created/updated timestamps, and dirty updates populate the updated timestamp unless explicitly changed. Clean saves preserve timestamps. Override `Timestamps`, `CreatedAtColumn`, `UpdatedAtColumn`, or protected `FreshTimestamp()` for configuration and deterministic clocks. A null timestamp-column name disables that field.

`model.SaveOrIgnore(connection, transaction: transaction, uniqueBy: ["email"])` attempts to insert a new model and returns false on an ignored unique conflict. A scalar target is also supported: `SaveOrIgnore(connection, uniqueBy: "email")`. Existing models are rejected. Successful inserts set `Exists`/`WasRecentlyCreated`, adopt the returned primary key when incrementing, refresh configured generated attributes, touch owners and sync originals. Other database defaults are not automatically loaded into the model. The ordinary saving/creating/created/saved events, timestamp preparation, cached accessor values and unique-string-ID generation apply. Cancellation or an ignored insert fires no created/saved events and leaves the model unpersisted; prepared timestamps and generated IDs remain available for retry. Other database errors propagate. An untimed model with completely empty attributes follows Laravel's empty-insert behavior: it returns true and fires saved without inserting a row or setting persisted state. [Laravel model insert-or-ignore tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentModelTest.php#L819), [model implementation](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Model.php#L1480)

Pass `touch: false` to `Save`, `Update`, `SaveQuietly`, `UpdateQuietly`, `SaveOrFail`, `UpdateOrFail` or either `SaveOrIgnore` overload to skip owner touching for that operation. The child's own timestamps, persistence, events, dirty tracking and original synchronization still follow the chosen method. For example, `post.Update(connection, attributes, transaction: transaction, touch: false)` writes the child in the caller's transaction without loading or updating its owners. The flag is not stored on the model: a later ordinary save touches owners again. Delete and explicit `TouchOwners` calls retain their own behavior. [Laravel finish-save touch option](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Model.php#L1527)

`model.Touch(connection, transaction: transaction)` prepares timestamps and saves the instance, including any other dirty attributes. An explicitly dirty updated-at value is retained. `Touch(connection, "published_at")` and `Touch(connection, new[] { "published_at", "verified_at" })` assign one fresh timestamp to named attributes through their setters/casts, then save; explicit attributes work even when automatic timestamps are disabled. An empty sequence uses the default behavior. Touch can insert an unsaved model, retains ordinary save events/cancellation and supports the caller's transaction. `TouchQuietly` provides the same overloads with instance model events suppressed. Timestamp storage honors the model's .NET `DateFormat`, including parsing that format for date casts. [Laravel instance touching](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Concerns/HasTimestamps.php#L49), [multiple-attribute touch test](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentModelTest.php#L2976)

`UsesTimestamps()` combines the model's `Timestamps` metadata with active suppression scopes. Use `using (Model.WithoutTimestamps<User>()) { ... }` or `Model.WithoutTimestampsOn(typeof(User), typeof(Post))` to suppress automatic timestamps for those classes and subclasses. `IsIgnoringTimestamps<User>()` reports scope suppression without changing metadata. Scopes nest, restore on disposal/failure and flow across awaits while remaining isolated from independent execution contexts. Dispose them in reverse order in the active context. Suppression applies to model saves/default touches, bulk updates/counters/upserts and soft-delete updated-at values; explicit timestamp writes and explicit touch attributes still apply. [Laravel timestamp suppression tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentTimestampsTest.php#L103)

Set a model’s `EventDispatcher` to observe `eloquent.saving: Full.Type.Name` and corresponding creating/created, updating/updated, saved, deleting/deleted events. Listeners receive the model as their first payload value. Returning false from a before-event cancels the operation. After-events run after the write, before any caller-owned transaction commits.

`Model.Query<User>(connection).Where("active", true).OrderBy("name").Get()` returns typed hydrated models. Queries also support `First`, `Find`, `Count`, `Exists`, `Limit`, and guarded `Create`. Access `QueryBuilder` for the complete SQL builder API. Set the query’s `EventDispatcher` to propagate events to created/hydrated models, including retrieved events.

`FindMany(ids)` retrieves matched rows once, honoring query ordering, scopes, eager loads and transactions. Empty inputs do not query. `FindOrFailMany(ids)` requires every distinct requested key to match and reports missing/scoped-out IDs in `ModelNotFoundException.Ids`. `FindOrNew(id)` returns a blank unsaved model when absent; it does not assign the requested ID. `FindOr(id, factory)` and `FirstOr(factory)` lazily return a model fallback. `Sole()` requires exactly one match, reading at most two rows; it throws `ModelNotFoundException` for none and `MultipleRecordsFoundException` for multiple matches. `FindSole(id)` adds a primary-key condition.

`FirstOrNew(attributes, values)` returns an existing match or an unsaved model filled from attributes plus overriding values. A values factory runs only on a miss. Filling respects mass-assignment rules and query-time casts. HasMany/HasOne and polymorphic child relationships assign their parent keys/type before returning a new model; saving is explicit. [Laravel model retrieval tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentBuilderTest.php)

`query.ForceCreate(attributes)` creates a model using `ForceFill`, bypassing fillable/guarded filtering for those attributes while retaining setters, casts, timestamps, generated IDs, refreshed attributes and lifecycle events. Child relationships still assign the current parent's foreign key after filling; morph child relationships also replace the discriminator. Guard rules on subsequent ordinary creates remain unchanged. A cancelled creation returns the prepared unsaved model. `CreateQuietly(attributes)` retains normal guarding, while `ForceCreateQuietly(attributes)` bypasses guarding and suppresses model events during persistence and owner traversal. Quiet wrappers retain virtual creation dispatch and restore event behavior after failures. The query's transaction applies to creation and owner touches. [Laravel query force creation](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Builder.php#L1303), [child force creation](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Relations/HasOneOrMany.php#L469)

Many-to-many `ForceCreate(attributes, pivotAttributes, touch: true)` and `ForceCreateQuietly` also attach the saved model, retaining attachment values and deferred touch propagation. They do not attach a cancelled model. Base `ModelQuery<T>` references retain these relationship overrides, including attachment during quiet creation. [Laravel pivot force-create tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentBelongsToManyTest.php#L648)

`query.WithAttributes("visible", true)` adds a qualified equality condition and a default for newly constructed models. A dictionary supplies multiple values; `asConditions: false` adds defaults without filtering reads. Repeated calls accumulate conditions and replace pending defaults by key. Explicit creation attributes, including null, override defaults. `Make(attributes)` constructs an unsaved model with casts and defaults; child relationships also set their current parent keys, morph discriminators and inverse references. `MakeMany(records)` constructs a child batch without SQL. Missing `FindOrNew` results retain those defaults and relationship keys. Existing hydrated rows are not changed by pending defaults. Clones copy the default map independently. [Laravel pending child attribute tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentHasOneOrManyWithAttributesPendingTest.php)

Plain model-query defaults pass through normal fillable rules; force creation bypasses them. Child relationships follow Laravel's separate preparation path: after filling supplied attributes, they assign missing pending defaults through setters even when those defaults are guarded. Relationship keys and morph types still take precedence. Saving an existing instance through a child relation fills only missing defaults, preserving explicit nulls. [Laravel relationship attribute preparation](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Relations/HasOneOrMany.php#L551)

`FirstOrCreate(attributes, values)` retrieves an existing match or persists a new model. Its initial lookup uses a clone, preserving the caller's filters and pagination. `CreateOrFirst(attributes, values)` attempts the insert first and, on a SQLite unique-key violation, retrieves the matching record. A conflict without a visible matching record is rethrown. Soft-delete scopes and relationship constraints apply to recovery. NOT NULL, CHECK, foreign-key and other database failures propagate. `UpdateOrCreate(attributes, values)` fills and saves an existing match or creates a new model, preserving unspecified attributes. Values override lookup attributes when creating; mass-assignment rules, casts, events and timestamps apply. Each method also accepts a values factory, evaluated only when needed; ordinary create/update paths evaluate it once. A competing insert can require a second evaluation when updating the recovered record. `WasRecentlyCreated` identifies the creation path. [Laravel creation tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentBuilderCreateOrFirstTest.php)

HasMany/HasOne and polymorphic child creation assign the parent keys and type. BelongsToMany and polymorphic pivot helpers also attach matching records that already exist outside the relationship. This unrelated-record lookup drops relationship filters and carries removed global scopes: explicitly using `WithTrashed`, `OnlyTrashed` or `WithoutTrashed` removes the default soft-delete global scope from that lookup, following Laravel. Pass a third `pivotAttributes` dictionary to supply attachment values. An existing attachment is retained; `UpdateOrCreate` updates the related model's values, leaving existing pivot values unchanged. Creation attempts and attachments use savepoints inside caller-owned transactions that support them, so a failed attempt does not discard earlier transaction work. These APIs use the supplied single connection; read/write replica routing is not implemented. [Laravel pivot creation tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentBelongsToManyTest.php#L679)

SQLite exception classification uses `Microsoft.Data.Sqlite.Core` at the centrally pinned version. Applications can reference `Microsoft.Data.Sqlite` to include its default native SQLite provider, or configure a compatible SQLitePCLRaw provider themselves. The framework package does not bundle a native SQLite implementation.

`model.Increment(connection, "votes", amount: 1)` and `Decrement` perform atomic SQL arithmetic keyed by the model's original primary key. `IncrementEach` and `DecrementEach` accept a dictionary of column amounts and adjust them in one statement. Pass `extra` values to write additional columns; setters and casts apply to model extras, and extra values override arithmetic on the same column. Model methods return an affected-row count, or `null` when an updating listener cancels the operation (the .NET representation of Laravel's `false` result). They update the loaded attribute values before firing `updating`, then fire `updated` after the database write. Counter originals are synchronized; extra and unrelated dirty attributes remain dirty. Cancellation leaves the changed in-memory values intact. Database arithmetic uses current stored values, so a stale model cannot overwrite a concurrent counter change; its in-memory snapshot can still differ from the database. An unsaved model instance adjusts all default-scoped rows without inserting or changing its own attributes. [Laravel model counter tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentIntegrationTest.php#L728)

`IncrementQuietly`, `DecrementQuietly`, `IncrementEachQuietly` and `DecrementEachQuietly` suppress this model's events while retaining the same database and dirty-tracking behavior. The event dispatcher is preserved, including after exceptions. Custom numeric value objects can implement `IDeviableAttributeCast`: its increment/decrement methods produce the adjusted domain value, and its setter converts the supplied amount into the database delta on an isolated model copy. Runtime primitive casts override custom casts. [Laravel deviable cast tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/DatabaseEloquentModelCustomCastingTest.php#L157)

Model queries and relationships expose `Increment`, `Decrement`, `IncrementEach` and `DecrementEach` for scoped bulk writes. These return affected-row counts without hydrating models or firing model events; filters, soft-delete scopes, joins, limits and the query transaction apply. Counter updates write the model's updated-at timestamp unless disabled or explicitly supplied. Timestamp setters, casts and custom column names apply. An instance's timestamp is not automatically refreshed. Override `Refreshes` with database-generated attribute names to reload them after successful inserts, updates and counter adjustments, before post-write events; counter adjustments then synchronize those refreshed originals as well. [Laravel bulk counter tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentBuilderTest.php#L2798)

`query.IncrementOrCreate(attributes, column: "count", defaultValue: 1, step: 1, extra: values)` creates a matching model with the default counter value or atomically increments the existing one by the step. Creation uses `FirstOrCreate`, including unique-conflict recovery and relationship attachment; existing matches use model increment events and dirty tracking. The caller owns any supplied transaction. [Laravel increment-or-create tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentBuilderCreateOrFirstTest.php#L191)

`query.Update(values)` performs a bulk update and returns the affected-row count. Filters, soft-delete scopes, joined relationship constraints, ordering/limits and the query transaction apply. Values are database values: ordinary model setters, fillable rules and casts are bypassed, while the automatically added updated-at value uses timestamp setters/casts. Explicit updated-at values, including null or qualified column names, take precedence. Bulk writes do not hydrate models, refresh loaded instances or run model events. [Laravel bulk update tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentBuilderTest.php#L2463)

`query.Upsert(rows, uniqueBy: "email", updateColumns: new[] { "name" })` accepts one row dictionary or a sequence, plus a single conflict column or a sequence for composite constraints. The conflict columns must have a matching database unique constraint. Empty inputs return zero. Missing created-at/updated-at values are filled with one fresh timestamp for the batch, preserving explicit values including null. Updated-at is added to conflict updates when enabled. If the update list is omitted, columns from the original first row are inferred before generated IDs and timestamps are added; generated primary keys and created-at therefore stay unchanged on a default conflict update. Explicitly supplied columns participate in inference, so supplying created-at can make it an update column. An empty update list updates only updated-at when timestamps are enabled; otherwise it performs an ordinary insert and returns one for a successful nonempty batch. [Laravel builder upsert test](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentBuilderTest.php#L2559)

Upsert is a bulk database operation: values, including generated timestamps, bypass ordinary model setters/casts, fillable rules and events. It does not hydrate models or attach pivot rows. Query where clauses, soft-delete scopes and limits do not restrict conflict resolution; the database conflict key selects the row. Direct HasMany/HasOne relationships fill the parent foreign key, and morph child relationships fill both parent ID and discriminator, overriding caller values. Explicit update lists still control whether those fields are changed on a conflict. Input rows are copied and the query's transaction applies to the whole statement. [Laravel child and morph upsert tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentIntegrationTest.php#L358)

Models can override `UsesUniqueIds`, `UniqueIds` (the column names) and `NewUniqueId()` to provide application-owned identifier generation; generation is disabled by default and the default factory returns null. Override `Incrementing` to false for a generated string primary key. Normal inserts call `SetUniqueIds()` before `creating`, filling empty values such as null, empty strings and zero while preserving supplied nonempty IDs. `SetUniqueIds()` can also be called explicitly. Upserts generate IDs only for missing keys: an explicitly supplied null is preserved for database validation. Inferred conflict-update columns exclude generated IDs; explicitly supplied IDs can be updated. [Laravel generated-key upsert test](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentUniqueStringPrimaryKeysTest.php#L126), [identifier hooks](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Concerns/HasUniqueIds.php)

Derive from `UuidModel` for UUIDv7 generation using .NET's `Guid.CreateVersion7()`. Its default `UniqueIds` list contains `KeyName`; override the list to generate additional columns, or only secondary columns while retaining an incrementing integer primary key. Generated primary keys report `KeyType == "string"` and disable auto-increment. Custom primary-key names, explicit supplied IDs and model upserts use the same metadata. `UniqueStringIdModel` provides the shared behavior for other identifier formats through `NewUniqueId()` and `IsValidUniqueId(value)` overrides. Normal incrementing models default to `KeyType == "int"`; primary-key reads use that cast unless an explicit declared/runtime cast overrides it. `Replicate()` omits all generated-ID columns so the copy receives fresh identifiers when saved. [Laravel UUID model and upsert tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentUniqueStringPrimaryKeysTest.php)

`UlidModel` supplies the same generated-string-key behavior using lowercase ULIDs, as Laravel's `HasUlids` does. It supports additional generated columns, custom primary-key names, secondary-only identifiers with integer primary keys, quiet saves, replication, upserts and generated-column route validation. Override `NewUniqueId()` to use an application-owned generator when needed. [Laravel ULID model tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentUniqueStringPrimaryKeysTest.php#L59), [ULID model generation](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Concerns/HasUlids.php)

`Str.Ulid()` returns an uppercase 26-character ULID. `Str.Ulid(timestamp)` generates at an explicit `DateTimeOffset`. For isolated state or deterministic tests, construct `UlidGenerator(timeProvider, random)` and call `Generate(timestamp: null)`, optionally supplying a `TimeProvider` and caller-owned `RandomNumberGenerator`. Defaults use system time and .NET's secure random source. Generation is thread-safe and monotonic within a generator for its implicit clock: same-millisecond calls increment the random component, backward clock movement retains the previous timestamp, and random-component overflow advances the logical timestamp and reseeds. An explicit different timestamp starts a fresh random component, including when that timestamp is earlier. Pre-epoch timestamps are rejected. Ordering is scoped to one generator; the static helper shares one generator. [Pinned Symfony generator behavior](https://github.com/symfony/uid/blob/8395a2cc2ed49aa68f602c5c489f60ab853893df/Ulid.php#L153), [ULID encoding specification](https://github.com/ulid/spec)

`SaveQuietly(connection, transaction)` retains ordinary save behavior and identifier generation while suppressing this instance's model events. Event handling is restored after success or failure. UUID route binding validates generated columns before querying; ordinary fields such as slugs retain normal lookup behavior. `ResolveRouteBindingQuery(query, value, field)` is the model hook used by `EloquentRouteModelResolver<T>`. Invalid unique IDs throw `ModelNotFoundException` from the hook; the resolver translates missing-model exceptions to its null result so HTTP model binding uses the existing missing-model response. UUID validation accepts the same UUID string forms as `Str.IsUuid`; newly generated IDs use version 7.

`model.Update(connection, attributes, transaction)` fills and saves an existing model, returning false without filling or querying when it has not been persisted. Ordinary fillable rules, setters, casts, dirty-field updates, original-key targeting, explicit timestamps and cancellable save/update events apply. `UpdateQuietly` fills the attributes, then saves with this instance's model events suppressed. It retains ordinary validation, timestamp and database behavior, including exceptions. [Laravel instance update implementation](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Model.php#L1197), [update integration tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentIntegrationTest.php#L866)

`SaveOrFail(connection, transaction)` runs an ordinary save in a transaction, committing an owned transaction on return and rolling it back on exceptions. `UpdateOrFail(connection, attributes, transaction)` fills before entering the save transaction; `DeleteOrFail(connection, transaction)` wraps deletion. Update/delete variants return false without starting a transaction for unsaved models. An active `DatabaseTransactions` scope on the same connection is joined automatically; pass a manually opened transaction explicitly. Nested scopes use savepoints when supported, and helpers never commit a supplied outer transaction. Exceptions propagate unchanged. A cancelling listener still returns false: it does not become an exception or roll back successful event side effects. Rollback does not rewind attributes, dirty snapshots or existence flags, including when a deferred constraint fails at commit after the model save completed. [Laravel transactional model helpers](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Model.php#L1516), [save and nested transaction tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentIntegrationTest.php#L2614)

`DeleteQuietly`, `RestoreQuietly` and `ForceDeleteQuietly` use the corresponding model lifecycle operation without its model events, including cancelling listeners. They preserve soft-delete state, dirty/original synchronization, exceptions and caller-owned transactions. Suppression and force-delete mode unwind on failures, and the event dispatcher is retained. Transaction rollback changes database state without resetting the model's in-memory flags. Quiet behavior is scoped to the instance; it does not replace application-wide dispatchers. [Laravel quiet delete](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Model.php#L1849), [quiet soft-delete lifecycle](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/SoftDeletes.php#L73)

`ReplicateQuietly(except)` creates an unsaved copy without firing `replicating`; future operations on the copy use its retained dispatcher normally. Both replication variants merge cached accessor mutations before copying raw attributes, omit the primary key, timestamps, generated-ID columns, configured refreshed attributes and `laravel_through_key`, and apply any additional exclusions. Loaded relation references are shared with the source. Excluding refreshed generated columns allows the copy to be inserted without attempting to write database-generated values. [Laravel quiet replication test](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentModelTest.php#L2348), [replication implementation](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Model.php#L2230)

`query.Delete()` physically removes normal models or writes the deleted-at timestamp for soft-deleting models, also updating updated-at when enabled. `Restore()` includes trashed target rows and sets deleted-at to null; the target must use soft deletes. `ForceDelete()` performs a physical delete, bypassing automatic global scopes and delete overrides while retaining explicit filters, parent relationship constraints and pagination. Through-parent automatic scopes are bypassed too. Pivot relationship writes affect related rows; use `Detach` to remove attachment rows. `OnDelete(builder => affectedCount)` replaces the default delete operation with an application callback. Clones retain the callback and pass their own builder to it. [Laravel delete override test](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentBuilderTest.php#L1102), [soft-delete scope implementation](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/SoftDeletingScope.php)

`Model.Destroy<User>(connection, 1, 2, 3)` selects matching models once and calls `Delete` on each, retaining retrieved/deletion events and per-model cancellation. It also accepts a scalar ID, ID sequence or model collection; for example `Model.Destroy<User>(connection, ids, transaction: transaction, events: events)`. Model inputs supply keys only: freshly loaded instances are deleted and supplied snapshots stay unchanged. Strings and byte arrays are scalar keys; `IDictionary` inputs supply their values. Empty inputs do not query, duplicate IDs select a model once, and missing IDs do not contribute to the count. The return value counts model deletion operations that return true. Default soft-delete scopes apply. [Laravel destroy identifier-shape tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentIntegrationTest.php#L682)

`Model.ForceDestroy<SoftUser>(connection, ids, transaction, events)` requires a soft-deleting model, includes already trashed matches and calls `ForceDelete` individually. `IsForceDeleting()` is true during its deleting/deleted events and is cleared before `forceDeleted`, as well as on failures. Neither destroy variant starts a batch transaction: an exception stops subsequent deletions and earlier successful writes remain unless a supplied transaction is rolled back by the caller. The transaction applies to selection and every model write. [Laravel force-destroy tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentSoftDeletesIntegrationTest.php#L249), [force-delete state](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/SoftDeletes.php#L51)

`Touch()` updates the default updated-at column on matching rows, returning an affected-row count or null when timestamps are disabled or that column is absent. `Touch("published_at")` and `Touch(new[] { "published_at", "verified_at" })` touch explicitly named columns even when default timestamps are disabled. Touch writes the fresh timestamp directly, bypasses timestamp setters/casts and does not append other updated-at values. An empty column sequence uses the default-column behavior. [Laravel touch tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentBuilderTest.php#L2581)

`model.Push(connection, transaction)` saves the model, then recursively saves its loaded singular and plural relationships in depth-first order. Null relationships, null collection entries and empty collections are skipped. It uses ordinary save behavior, including setters, timestamps, dirty tracking, touch chains and model events. Only already loaded relations participate; it does not infer foreign keys or attach pivot rows. Use relationship creation/save/attach methods to establish those associations. Active object cycles, including inverse parent references and self references, return successfully without saving the active object again; shared models reached later through a different branch still receive their ordinary save events. [Laravel push tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentModelTest.php#L895)

`PushQuietly(connection, transaction)` retains the same graph traversal and derived `Push` overrides while suppressing model events throughout the traversal. Dispatchers and event behavior are restored after success, cancellation or exceptions. A cancelled save returns false immediately and skips later models. Exceptions propagate. Earlier successful writes remain unless the caller rolls back a transaction; neither push variant starts one implicitly. A supplied transaction is passed to every graph write. Recursion guards unwind on failures so the graph can be retried. As with ordinary rollback, model instances retain their in-memory state after database rollback. [Laravel push implementation](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Model.php#L1377)

`Clone()` on `SqliteQueryBuilder` and `ModelQuery<T>` copies the current query for independent changes. Model query clones retain their connection, transaction, relationship parent, scopes, casts, aggregates and eager-loading configuration. Related model types keep their relationship APIs after cloning. `OnClone(query => ...)` registers callbacks invoked with each new clone; callback changes affect the clone. Connections, parent models and application-supplied configuration callbacks remain shared references. Derived query classes can detach their own mutable state through `CopyCloneState()`. [Laravel query clone tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentBuilderTest.php#L2655)


`parent.HasMany<Post>(connection)` returns a related model query, inferring a foreign key such as `user_id`. Supply foreign/local keys explicitly when needed. Creating through that query assigns the parent key after guarded filling. `child.BelongsTo<User>(connection).First()` resolves an owner, with optional foreign/owner keys. Call `GetResults()` to resolve a relationship; named lazy loading is available through `BuildRelationship` and `GetRelated`, as shown below.

Models can declare named relationship factories and the names whose owners should be touched:

```csharp
class Post : Model
{
    protected override IReadOnlyCollection<string> TouchedRelations => ["user"];

    protected override IModelRelation BuildRelationship(
        string name, DbConnection connection, DbTransaction? transaction) => name switch
    {
        "user" => BelongsTo<User>(connection, "user_id",
            transaction: transaction, relationName: name),
        _ => base.BuildRelationship(name, connection, transaction)
    };
}
```

`post.Relationship("user", connection, transaction)` builds an `IModelRelation`; `post.GetRelated("user", connection, transaction)` resolves and caches its results, including null. Singular relationships return a model or their configured default; plural relationships return a model list. Factories receive the connection and transaction used by the current operation. Forward them to the relationship constructor. `Touches(name)`, `GetTouchedRelations()` and `SetTouchedRelations(names)` inspect or replace the touch list on an instance. Query eager-loading configuration remains explicit.

A dirty successful save touches configured owners after the child's saved event and before syncing its originals. Deletion touches owners after its cancellable deleting event and before removing the child. `TouchOwners(connection, transaction)` also runs the chain explicitly. Each relation writes its related updated-at timestamp directly, then follows the resolved owners' touch lists. Singular owners emit `saved`; collection owners only continue the chain. Parents' other dirty attributes are never saved, and cached parent attributes are not refreshed. Missing owners end that branch. Both cached inverse relationships and cycles that reload the same database row are protected against recursion. [Laravel parent touch tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentIntegrationTest.php#L3093), [recursive owner traversal](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Concerns/HasRelationships.php#L1003)

Use `using (Model.WithoutTouching<User>()) { ... }` or `WithoutTouchingOn(typeof(User), typeof(Post))` to suppress related timestamp writes for selected model classes and their subclasses. Scopes nest, follow the execution context and unwind on exceptions. They do not disable the child's own timestamps or prevent traversal through a suppressed parent to its ancestors. Models with timestamps disabled or no updated-at column are always ignored for related touches; `IsIgnoringTouch<User>()` reports this state. Quiet child writes still touch parents but suppress parent events during the traversal. All updates and lazy reads use the operation's transaction. `SaveOrFail` rolls the child and owner updates back together on failure. [Laravel no-touch tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentIntegrationTest.php#L3182)

Calling parameterless `Touch()` on a relationship uses these owner-touch rules, which differ from plain model queries: ordinary relationships bypass automatic soft-delete scopes while retaining explicit constraints, and many-to-many relationships select their targets from the constrained pivot membership and retain the related model's default soft-delete scope. Explicit-column touch overloads remain bulk query operations. [Laravel relation touch](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Relations/Relation.php#L293), [many-to-many touch](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Relations/BelongsToMany.php#L1452)

`parent.HasMany<Item>(connection).One()` converts the existing relationship to `HasOneRelation<Item>`; `MorphMany<Item>(connection, "subject").One()` returns `MorphOneRelation<Item>`. Conversion preserves parent/foreign/local keys, the morph discriminator and configured inverse reference without adding duplicate constraints. Filters, ordering, selected columns, pending defaults, casts, eager loads, soft-delete options, events and transactions are retained. The singular relation supports `WithDefault` and ordinary creation/save APIs. [Laravel HasMany conversion](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Relations/HasMany.php#L20), [MorphMany conversion](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Relations/MorphMany.php#L20)

Conversion shares the underlying query configuration with its source, matching Laravel. Later filters, defaults, casts and scope changes apply to both; resolving the singular result applies the usual first-row limit to that shared query. Use `many.Clone().One()` when an independent conversion is needed, or clone the resulting singular relation. Explicit clones retain their concrete relationship type and detach query/default/loader state. Conversion does not invoke `OnClone` callbacks; explicit cloning does.

`parent.HasManyThrough<Post, User>(connection).One()` converts a through relationship to `HasOneThroughRelation<Post, User>`. It retains the far parent, intermediate model, all four key names, aliases, selections, ordering, pending attributes, scopes and transaction. `GetResults()` resolves one model or the configured `WithDefault` fallback. The through-key projection is still supplied when custom selections are used. [Laravel through conversion test](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentHasManyThroughTest.php#L481)

Through conversion shares query configuration and through-parent soft-delete options with its source. Explicit clones detach both sets of state. Following Laravel, conversion clears existing joins and rebuilds the intermediate join once; apply any additional joins after calling `One()`. Bindings belonging to removed joins are cleared too. Existing filters and selections remain, so any references to an additional joined table must be updated or that join reapplied. [Laravel join reset during conversion](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Relations/HasManyThrough.php#L25)

`parent.HasOne<Login>(connection, "user_id").LatestOfMany()` selects the greatest primary key per parent; `OldestOfMany()` selects the least. Both shortcuts accept one column or a column sequence. `OfMany("price", "max")` or `OfMany("price", "min")` selects by that column and uses the same aggregate on the primary key to resolve ties. An ordered dictionary, such as `OfMany(new Dictionary<string, string> { ["published_at"] = "max", ["price"] = "min" })`, evaluates columns in that order and appends `MAX(primaryKey)` when the key is missing. The shortcuts use the dictionary path, so `OldestOfMany("price")` resolves tied prices with the greatest primary key, while scalar `OfMany("price", "min")` uses the least key. Only MIN and MAX are accepted. [Laravel one-of-many tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentHasOneOfManyTest.php#L191), [multiple aggregate integration tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentHasOneOfManyTest.php#L68)

`OfMany(columns, configure: candidate => candidate.Where("published_at", "<=", cutoff))` constrains candidate rows at every aggregate stage. The callback may add joins and runs once for each configured column, including an implicit primary-key tie-break. Ordinary relationship filters apply to the final winner and do not change candidate selection; filtering to an older row therefore yields no result. SQL aggregate/null semantics apply: an all-null aggregate group has no matching winner, and later null stages do not fall back to lower-priority rows. Soft deletes apply inside candidates; remove that scope before configuring selection when trashed candidates should participate. A later outer `WithTrashed` does not change the captured candidate scopes.

The same APIs work on `MorphOne` and after `HasMany.One()`/`MorphMany.One()`. Morph groups include both the foreign key and discriminator. The query's `IsOneOfMany` and `OneOfManyAlias` describe its configured selection; `relation:` optionally sets a distinct SQL alias. Defaults, clones and caller transactions retain selection. Aggregate helper columns are excluded from normal model results. [Laravel aggregate-join implementation](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Relations/Concerns/CanBeOneOfMany.php)

Use `configure: related => related.LatestOfMany()` with `WithHasOne` or `WithMorphOne` for batched eager loading. Only winner rows are hydrated, and explicit model-column selections are retained. Nested loading and `LoadMissing` keep the grouping context. `WhereHasOne`, `WhereHasMorphOne`, `WithCount` and `WithExists` callbacks can apply the same selection, including self-referencing relationships. A plain root model query has no parent grouping and rejects one-of-many selection. [Laravel eager selection tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentHasOneOfManyTest.php#L33)

`HasOneThrough<Post, User>(connection).LatestOfMany()`, `OldestOfMany` and `OfMany` select one related row across every intermediate belonging to the far parent. `HasManyThrough(...).One()` supports the same fluent APIs. Each candidate stage joins the intermediate and groups by its far-parent foreign key; custom keys and same-table aliases are retained. Related and intermediate soft-delete scopes both apply inside candidates. Configure `WithTrashed` and/or `WithTrashedParents` before selection when those rows should participate. Later outer scope changes do not alter already captured candidates. Callback constraints, ordered aggregate tie-breaks, null behavior, default models, clones and caller transactions follow the direct one-of-many rules. [Laravel through one-of-many tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentHasOneThroughOfManyTest.php)

`WithHasOneThrough(..., configure: relation => relation.LatestOfMany())` batches winner hydration and keeps `laravel_through_key` for matching, including explicit model-column projections. `WhereHasOneThrough`, `WithThroughCount` and `WithThroughExists` can use the same selection; counts and existence concern the winner rather than every candidate. Candidate callbacks may add joins alongside the intermediate join. [Laravel intermediate candidate join behavior](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Relations/HasOneThrough.php#L109)

HasOne/HasMany and MorphOne/MorphMany provide `SaveQuietly(model)` and `SaveManyQuietly(models)`, assigning the same parent keys and inverse references as ordinary relationship saves while suppressing model events during persistence and owner traversal. `CreateManyQuietly(records)` keeps normal guarding. `ForceCreateMany(records)` and `ForceCreateManyQuietly(records)` bypass guarding while retaining setters, casts and relationship key overrides. Returned lists preserve input order and include cancelled models; cancellation does not stop later records. Each successful child write follows its own save/touch behavior. Empty child batches return without querying or touching owners. Exceptions stop the batch, leaving earlier writes unless the caller rolls back a supplied transaction. Event scopes are restored on failures. [Laravel child save and batch contracts](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Relations/HasOneOrMany.php#L390)

`parent.HasMany<Post>(connection).Save(post)` assigns the parent's current key and persists a new or existing child. It returns the child on success or null when a model event cancels saving. `SaveMany(models)` attempts each save in order and returns the supplied model instances, including any whose saves were cancelled. `CreateMany(records)` creates children through guarded filling and forces the parent's key. These operations use the supplied transaction and do not automatically refresh an already loaded parent collection.

Call `Inverse("user")` on the `HasManyRelation<T>` before querying, saving, or creating children to cache the same parent instance on each child. The inverse is available during model saving events. Bulk writes do not create an implicit transaction; pass a caller-owned transaction when they must commit together. [Laravel inverse relationship tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentInverseRelationHasManyTest.php)

`child.BelongsTo<User>(connection).Associate(owner)` assigns the owner key to the child's foreign key and caches the owner model. Pass an owner ID instead to assign the key and clear a stale cached owner. `Dissociate()` nulls the foreign key and caches a null relation. Both return the child without writing to the database; call `child.Save(connection)` to persist. Supply `relationName: "author"` for a named relation, with optional foreign/owner keys; the default foreign key follows the relation name. The returned `BelongsToRelation<T>` retains model query operations such as `First` and `Get`. Query constraints capture the foreign key when the relation is constructed; construct a new relation query after changing the association. [Laravel association tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentBelongsToTest.php)

`model.ToDictionary()` and `ToJson()` serialize cast attribute values. Override protected `Hidden` or `Visible` collections to control output. `SetHidden`, `SetVisible`, `MakeHidden`, and `MakeVisible` change visibility on an instance while retaining its raw attributes. Relationship serialization and appended accessors remain pending.

Date casts `date`/`immutable_date` return midnight UTC `DateTimeOffset` values. `datetime`/`immutable_datetime` return timestamps, and `timestamp` returns Unix seconds. Date/time assignments accept .NET date values and Unix-second integers, storing database-formatted strings. Override `DateFormat` with a .NET format string when required. Custom per-cast date formats remain pending.

`Fresh(connection)` returns a new clean model from current database values, leaving the original instance’s attributes intact. `Refresh(connection)` reloads the same instance and throws when its persisted row disappeared. Query methods `FirstOrFail` and `FindOrFail` throw `ModelNotFoundException` with model type and requested IDs.

`Replicate(except)` creates an unsaved model copy, excluding its primary key, created/updated timestamps, and optional additional attributes. Loaded relation values are copied into an independent relation map, and a replicating event is emitted. Use `SetRelation`, `GetRelation`, `RelationLoaded`, and `UnsetRelation` to manage loaded state. Relation serialization and batch eager loading remain pending.

`Model.Query<User>(connection).WithHasMany<Post>("posts").Get()` loads children for all returned parents with one related query and caches arrays in each model’s relation map. Override foreign/local keys or supply a related-query callback to constrain children. Missing matches produce empty arrays. `First` also applies configured eager loads.

`WithBelongsTo<User>("user")` loads owners in one related query and caches matching model instances or null. Its default foreign key is the relation name plus the owner key, such as `user_id`. Supply foreign/owner keys and an optional related-query callback to customize matching. Multiple children of the same owner share the hydrated owner instance.

`parent.HasOne<Profile>(connection).GetResults()` returns the first matching child, or null for a missing child or parent key. The relationship supports the same foreign/local key overrides, `Create`, `Save`, transactions, and `Inverse(name)` as `HasMany`. It does not enforce uniqueness in the database; add a unique foreign-key index when required.

`Model.Query<User>(connection).WithHasOne<Profile>("profile").Get()` loads one child per parent through a batched related query. Unmatched parents cache a loaded null relation. Supply foreign/local keys and a query callback to constrain and order matching rows; the first row in each parent group is selected. Related model soft-delete scopes apply to both direct and eager queries. [Laravel HasOne tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentHasOneTest.php)

Call `WithDefault()` before `GetResults()` on a `HasOne` or `BelongsTo` relation to return an unsaved model when no match exists. Pass a dictionary to force-fill default attributes, or `(related, parent) => ...` to configure the new model. `WithDefault(false)` disables the fallback. `First` remains a plain query and does not apply defaults. HasOne defaults receive the current parent foreign key and configured inverse relation before configuration; BelongsTo defaults do not associate or change the child's foreign key.

For eager loading, pass `defaultModel: ModelDefault<Profile>.WithAttributes(values)` or `ModelDefault<Profile>.Configure((profile, parent) => ...)` to `WithHasOne`; the same option applies to `WithBelongsTo`. `ModelDefault<T>.Empty` creates empty defaults, and `Factory` may return a replacement model or null to retain the initialized instance. Each parent gets its own default, initialized before matching; a fetched model replaces it when found. Default initialization never saves a row. [Laravel default-model tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentBelongsToTest.php)

### Loading relations on existing models

`user.Load(connection, query => query.WithHasMany<Post>("posts"))` loads configured relations onto the same model without refetching its attributes. `LoadMissing` preserves loaded relations, including nulls and empty collections. An explicit `Load` refreshes the requested relations. Parent query filters and limits do not filter the supplied instances.

For a batch, call `Model.Query<User>(connection).WithHasMany<Post>("posts").Load(users)` or `LoadMissing(users)`. Related queries are batched as with eager loading. Attributes, original values, pending changes, and unrelated cached relations remain intact. Repeated registration of a relation name uses the latest definition.

Configure nested relations with typed callbacks, for example `WithHasMany<Post>("posts", configure: posts => posts.WithHasMany<Comment>("comments"))`. LoadMissing traverses cached posts, fetches only missing comments, and batches cached and newly fetched parents together. It also supports nested belongs-to, pivot, through, and registered MorphTo relationships while preserving cached model/pivot instances. Pass a caller-owned transaction to the model extension or query constructor when required. [Laravel collection LoadMissing tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentCollectionLoadMissingTest.php)

### Relationship aggregates

`Model.Query<User>(connection).WithCount<Post>("posts").WithExists<Post>("posts").Get()` projects `posts_count` and boolean `posts_exists` attributes in the parent SQL query without loading posts. These typed methods use HasMany/HasOne foreign/local-key rules. Callbacks constrain the related query; override keys or pass `alias` for custom columns. Related soft-delete scopes and self-relation aliases apply.

`WithSum<Post>("posts", "score")`, `WithAvg`, `WithMin`, and `WithMax` project numeric aggregates such as `posts_sum_score`. `WithAggregate` accepts an explicit supported function. Empty sets return zero for counts, false for existence, and null for other aggregates. Set custom parent selections before adding aggregates to preserve both projections. Aggregate aliases can be ordered and used in grouped HAVING queries, including pagination. [Laravel WithCount/WithExists tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentWithCountTest.php)

`WithCasts(values)` adds query-time primitive/date/JSON casts to hydrated models. `model.MergeCasts(values)` changes them on an instance; runtime definitions override declared casts. Casts apply to original values, dirty comparisons, and serialization while raw attributes retain their stored values. WithExists adds a boolean cast automatically. The SQL builder also exposes `SelectSub(query, alias)` for parameterized scalar subquery projections.

`WithPivotCount<Product>("products")`, `WithPivotExists`, and `WithPivotAggregate<Product>("products", "order_product.quantity", "sum")` project aggregates over a many-to-many join. Columns without qualifiers refer to the related model; qualify pivot columns explicitly. A `SqlExpression` may supply a raw aggregate expression. Callbacks support pivot filters, related scopes, and nested constraints; custom tables/keys, aliases, self-relations, and pagination work as with the relationship query. [Laravel pivot aggregate tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentBelongsToManyAggregateTest.php)

`WithMorphPivotCount<Product>("products", "taggable")`, `WithMorphPivotExists`, and `WithMorphPivotAggregate` add the polymorphic discriminator. Pass `inverse: true` for MorphedByMany aggregation. These projections stay scoped to the selected parent type, including inside callback OR groups, and return boolean existence attributes without loading pivot models.

`WithThroughCount<Post, User>("posts")`, `WithThroughExists`, and `WithThroughAggregate<Post, User>("posts", "score", "sum")` project aggregates through an intermediate model. Supply the four optional key overrides, aliases, or a `SqlExpression`. Callbacks support intermediate `WithTrashedParents` and related soft-delete options independently, nested filters, and other query constraints. Correlated self-through aliases, parent selections, pagination bindings, and caller-owned transactions are preserved.

`user.LoadAggregates(connection, query => query.WithCount<Post>("posts").WithExists<Post>("posts"))` refreshes configured aggregates on an existing model. For a batch, call `Model.Query<User>(connection).WithCount<Post>("posts").LoadAggregates(users)`. All configured child, pivot, and through projections share one key-based query, including duplicate keys and soft-deleted parent models. Related scopes still apply. Parent query filters, limits, and eager loads are ignored.

Only aggregate attributes are assigned and synchronized as original values; other pending changes and cached relations remain intact. Boolean/query-time casts merge onto the existing models. Empty inputs and models without keys do not query. Missing keyed rows throw `ModelNotFoundException` before aggregate values are applied. Pass a caller-owned transaction when needed. [Laravel aggregate loading tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentCollectionLoadCountTest.php)

### Relationship existence filters

`Model.Query<User>(connection).WhereHasMany<Post>(posts => posts.Where("published", true)).Get()` filters parents using a correlated subquery. `WhereDoesntHaveMany` excludes matching parents. `WhereHasOne`/`WhereDoesntHaveOne` use the same foreign/local-key rules. Supply custom `foreignKey` and `localKey` values when required.

`WithWhereHasMany<Post>("published", posts => posts.Where("live", true))` filters parent rows and eagerly loads matching children using the same callback. `WithWhereHas<Post>` is the many-child shorthand. Count comparisons select parents, while eager loading returns all matching related rows rather than limiting them to that count. A zero-count comparison retains parents with empty matches; singular helpers can supply the usual default model. Both query phases retain soft-delete options and caller transactions. Callback OR predicates are grouped under the selected parent keys during loading. [Laravel combined filtering/loading](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Concerns/QueriesRelationships.php#L186)

| Relationship | Combined helper |
| --- | --- |
| Direct children | `WithWhereHasMany`, `WithWhereHasOne` |
| Owner | `WithWhereHasBelongsTo` |
| Pivot | `WithWhereHasBelongsToMany` |
| Through | `WithWhereHasManyThrough`, `WithWhereHasOneThrough` |
| Morph children | `WithWhereHasMorphMany`, `WithWhereHasMorphOne` |
| Morph pivot | `WithWhereHasMorphToMany`, `WithWhereHasMorphedByMany` |

The name is the cache key at the current relationship level. `"published:id,user_id,title"` also selects those related columns and caches them as `published`. Include keys needed for matching, such as a child's foreign key or an owner's key; pivot and through matching retain their own attachment/through fields. The selection applies to eager loading, before the callback, and does not replace the existence query's projection. Configure deeper relationships through typed nested callbacks. Callbacks may run during filtering, loading and loader replay. Custom keys, pivot filters, morph names and comparison/count arguments follow the corresponding existence APIs. Owner helpers infer the foreign key from the related model type when it is omitted, independently of the cache alias. One-of-many callbacks select the same winner in both phases, including through relationships. [Laravel self-reference and projection tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentIntegrationTest.php#L2049)

`WhereHasBelongsTo<User>` and `WhereDoesntHaveBelongsTo<User>` correlate an owner key to the current model's foreign key. All existence filters accept related-query callbacks and respect related soft-delete options. `OrWhereHasMany`, `OrWhereDoesntHaveMany`, and `OrWhereHasBelongsTo` combine alternatives while the parent's soft-delete scope remains active. Callback predicates are grouped before correlation, including OR conditions.

Pass `comparison: ">=", count: 2` to a `WhereHas` filter for count comparisons; existence/absence cases use EXISTS/NOT EXISTS. Callbacks can nest further relationship filters. Self-relations receive isolated table aliases; `query.Qualify("name")` returns the current query's qualified column for callbacks that need an explicit qualifier. These filters run in the parent SQL query and do not load related models. [Laravel relationship-filter tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentWhereHasTest.php)

The SQL builder exposes `WhereExists`, `WhereNotExists`, `OrWhereExists`, and `OrWhereNotExists` with a `SqliteQueryBuilder` subquery. Subquery parameters are imported into isolated bindings across joins, raw projections, filters, grouping, having, ordering, and nested subqueries. Quoted text and comments are preserved.

Callback limits and offsets remain part of count subqueries as in Laravel. They apply to the aggregate result: `Limit(0)` or an offset that skips that result makes the count predicate fail. A positive limit does not cap the number of rows counted by `count(*)`.

`WhereHasBelongsToMany<Tag>(tags => tags.WherePivot("active", true))` and `WhereDoesntHaveBelongsToMany<Tag>` filter pivot-backed relationships. Supply the same table and key overrides as `BelongsToMany`; count comparisons and `OrWhereHasBelongsToMany` are supported. Callbacks receive a relationship query, so pivot filters and related-model soft-delete options apply to the correlated join.

`WhereHasMorphMany<Comment>("commentable")`, `WhereDoesntHaveMorphMany`, and `WhereHasMorphOne` constrain child IDs and the parent's `MorphClass`. `WhereHasMorphToMany<Tag>("taggable")` and `WhereHasMorphedByMany<Post>("taggable")` use type-scoped pivot joins in either direction, with corresponding `WhereDoesntHave` variants. These filters support callbacks, custom columns/keys, count comparisons, nested relationships, and self-relation aliases without loading related models. Built-in type and pivot constraints remain outside callback OR groups.

### Relationships through an intermediate model

`country.HasManyThrough<Post, User>(connection).Get()` joins posts through users. Defaults use `users.country_id`, `posts.user_id`, the country's primary key, and the user's primary key. Override `firstKey`, `secondKey`, `localKey`, and `secondLocalKey` for custom schemas and string keys. `HasOneThrough<Post, User>(connection).GetResults()` returns one match or null and supports `WithDefault` without assigning an intermediate foreign key.

`WithHasManyThrough<Post, User>("posts")` and `WithHasOneThrough<Post, User>("post")` batch eager loading with related-query callbacks, custom keys, per-parent limits/offsets, and caller-owned transactions. HasOneThrough eager loads accept a `defaultModel`. Related models retain Laravel's `laravel_through_key` attribute, including when selected columns are customized, to identify their far parent.

Soft-deleted intermediate rows are excluded independently of related-model soft deletes. `WithTrashedParents()` includes them; pass false to restore filtering. `WithTrashed` and `OnlyTrashed` still apply to the related model. Use qualified columns when names overlap across the join. These relationships query the existing intermediate graph; create or change its links through the corresponding direct relationships. [Laravel through relationship tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentHasManyThroughIntegrationTest.php)

`WhereHasManyThrough<Post, User>`/`WhereDoesntHaveManyThrough` and `WhereHasOneThrough<Post, User>`/`WhereDoesntHaveOneThrough` filter far parents without loading related rows. Supply a relationship callback, the four optional key overrides, and optional count comparisons. Callbacks support related constraints, nested relationships, and `WithTrashedParents`; intermediate and related soft-delete scopes remain independent. Self-through queries alias conflicting related/intermediate tables before correlation.

### Polymorphic child relationships

`post.MorphMany<Comment>(connection, "commentable")` constrains both `commentable_id` and `commentable_type`. `MorphOne` offers the same query and persistence operations, with `GetResults()` returning one match or null. Both support `Create`, `CreateMany`, `Save`, `SaveMany`, inverse-parent caching, and caller-owned transactions. Writes assign both parent fields after guarded filling. Override the type/ID column names and local key for custom schemas.

`Model.MorphClass` defaults to the model's full .NET type name. Override it with a stable discriminator such as `"post"` when database values should survive namespace/type renames. Parents with equal IDs but different discriminators remain separate.

`WithMorphMany<Comment>("comments", "commentable")` and `WithMorphOne<Comment>("comment", "commentable")` batch eager loading by parent IDs and type. Supply related-query callbacks for ordering, per-parent limits/offsets, and soft-delete options. MorphOne supports direct `WithDefault` and eager `defaultModel` definitions; defaults receive the parent ID and type before configuration and remain unsaved. [Laravel polymorphic constraints tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentMorphTest.php)

### Inverse polymorphic relationships

Create an explicit model registry with `var types = new MorphMap().Register<Post>().Register<Video>();`. Registration uses each model's `MorphClass`, or an explicit discriminator argument. Keep aliases aligned with the discriminator written by parent `MorphMany`/`MorphOne` relationships. Duplicate aliases/types are rejected, and unknown stored discriminators throw instead of resolving arbitrary .NET types. Registries are application-owned instances rather than global state.

`comment.MorphTo(connection, "commentable", types).GetResults()` resolves the stored ID/type to a registered model. Override type/ID columns and owner keys for custom schemas. `Associate(owner)` assigns both fields and caches the owner; `Dissociate()` or `Associate(null)` nulls both fields and caches null. Call the child model's `Save` to persist these changes.

`WithMorphTo("commentable", types)` eager loads one query per distinct stored type, sharing matching owners between children. Configure type-specific queries with `Constrain<Post>(query => ...)`, or supply a registration callback for shared constraints and nested eager loads. `WithTrashed`, `OnlyTrashed`, and `WithoutTrashed` control related soft-delete scopes. Caller transactions propagate to owner queries.

Direct and eager `WithDefault` configurations create unsaved defaults for missing matches. A known discriminator creates its registered type; a missing discriminator creates an empty model. Pass `WithDefault(ModelDefault<Post>.Empty)` to choose an explicit default type. Defaults initialize per child before eager matching. [Laravel MorphTo tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentMorphToTest.php)

`WhereHasMorphTo<Post>("commentable", types, post => ...)` filters children with a matching registered Post owner. `WhereDoesntHaveMorphTo<Post>` selects rows whose stored type is Post but whose owner fails the constraints. The nongeneric overloads consider all registered types, or an explicit `discriminators` sequence, with `Constrain<T>` callbacks and soft-delete controls through their options callback. Registered query constraints, custom owner keys/columns, nested relationships, self-owner aliases, count comparisons, and `OrWhere` variants apply without loading owners.

Absence across all registered types also includes null morph types; absence for an explicitly selected type list does not. These alternatives stay grouped with other parent predicates. An empty type selection compares a related count of zero. Unknown requested discriminators throw, and unselected stored types are excluded. [Laravel polymorphic filter tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentWhereHasMorphTest.php)

### Many-to-many relationships

`user.BelongsToMany<Role>(connection).Get()` joins roles through a pivot table. The default table combines alphabetically sorted singular model names, such as `role_user`, with `user_id` and `role_id` keys. Override the table, pivot keys, and parent/related keys for existing schemas or string identifiers. Related soft-delete scopes apply. Use qualified column names such as `roles.id` when both joined tables contain that name.

`Attach(id, attributes)` links one ID or model; `AttachMany(idsOrModels, attributes)` links a sequence with shared pivot attributes. `Detach(id)`, `DetachMany(idsOrModels)`, and parameterless `Detach()` delete links for the current parent and return affected row counts. Related models remain intact. `UpdateExistingPivot(id, attributes)` changes pivot attributes. `WherePivot(column, comparison, value)` constrains reads, updates and detach operations; `OrderByPivot(column, direction)` orders related results.

Each related model loads a `Pivot` in its `pivot` relation. `WithPivot("flag")` includes additional columns; `As("membership")` changes the relation name. Pivot attributes serialize separately from the related model. A loaded pivot supports `Save`, `Fresh`, `Refresh`, and `Delete`, using its original composite keys when it has no selected primary key. Pivot metadata exposes the table and both key names.

`AllRelatedIds()` returns pivot membership for the current parent, including pivot constraints and morph discriminators. Related read filters and soft-delete scopes do not filter this ID list. `Named("labels", inverseName: "articles")` sets explicit names for touch detection; default names are camel-case plural model class names, such as `TouchingTag` becoming `touchingTags`. Named factories resolved through `model.Relationship(name, ...)` automatically supply their actual name. Clones keep their own name configuration.

`TouchIfTouching()` checks both directions: when the related model's touch list contains the inverse name, it calls the parent's ordinary `Touch`, including its dirty attributes and events; when the parent's touch list contains the relationship name, it touches the currently attached related rows. Attach, detach, pivot updates, save/create and toggle propagate by default. Pass `touch: false` to their overloads to skip that propagation. Related save/create operations suppress owner touching while saving the model, then propagate after attachment. Sync and toggle defer propagation until their mutation batch completes, and no-op syncs/toggles do not propagate. Direct detach/update attempts may propagate even when no row matches; an empty explicit detach collection returns immediately. Touch propagation and pivot writes share the supplied transaction. [Laravel pivot touch integration tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentBelongsToManyTest.php#L1030), [pivot mutation touch rules](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Relations/Concerns/InteractsWithPivotTable.php)

`WithPivotValue("type", "meta")` adds a pivot equality filter and an attachment default. A dictionary configures several columns; null defaults are rejected. Explicit attachment attributes override defaults, while reads, updates, membership IDs and detach operations keep the configured pivot filter. Use it together with `WithAttributes(..., asConditions: false)` to provide related-model and pivot defaults separately. It works for ordinary, morph and inverse morph many-to-many relations, including transaction-bound copies and independent clones. [Laravel pending pivot attribute tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentBelongsToManyWithAttributesPendingTest.php)

`WithTimestamps()` adds and loads `created_at` and `updated_at`; optional column names configure custom timestamps. Set the relationship's `TimeProvider` for deterministic clocks. `Create(attributes, pivotAttributes)` creates and attaches a related model; `Save(model, pivotAttributes)` saves and attaches an existing instance, returning null if saving is cancelled. These writes use the supplied transaction and do not refresh cached relationship collections. They do not create an implicit transaction or suppress duplicate links; configure pivot uniqueness and caller-owned transactions as needed. [Laravel many-to-many tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentBelongsToManyTest.php)

`SaveMany(models, pivotAttributes)` saves and attaches new or existing model instances, returning them in input order. `CreateMany(records, pivotAttributes)` fills, saves and attaches a sequence of attribute dictionaries. Optional pivot dictionaries are paired by position; missing entries use ordinary defaults. Both defer configured touch propagation until the whole batch completes. Cancelled models remain in the returned list, are not attached, and do not stop later records. An exception stops the operation; earlier writes remain unless the caller rolls back the supplied transaction. An empty batch still runs the final configured touch step, matching Laravel. [Laravel many-to-many batch persistence](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Relations/BelongsToMany.php#L1521)

`SaveQuietly(model, pivotAttributes, touch: true)` and `CreateQuietly(attributes, pivotAttributes, touch: true)` suppress related model events and parent events during touch propagation. `SaveManyQuietly` and `CreateManyQuietly` provide the same behavior for batches. Database validation, casts, timestamps, attachment values and transactions still apply. Event behavior is restored after exceptions as well as success. The single-model methods accept `touch: false` to skip the attachment's propagation. [Laravel quiet persistence wrappers](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Relations/BelongsToMany.php#L1505)

`Sync(idsOrModels)` makes the current parent's pivot links match a sequence, returning `PivotChanges` with `Attached`, `Detached`, and `Updated` IDs. `SyncWithoutDetaching` preserves unlisted links. `SyncRecords([new PivotRecord(id, attributes)])` supplies per-ID pivot attributes; repeated IDs use the final attributes. `SyncWithPivotValues(ids, attributes)` applies shared attributes to new and existing links. An empty sync removes current links unless detaching is disabled; the disabled case returns without querying.

`Toggle(idsOrModels)` removes requested existing links and attaches requested missing ones. `ToggleRecords` accepts per-ID attributes for new links. It returns attached/detached IDs. Sync and toggle honor pivot filters, preserve other parents' links, and use the supplied transaction. They do not create an implicit transaction: wrap the operation in a caller-owned transaction when a failure must roll back all changes. Change reports serialize with Laravel's lowercase keys.

Many-to-many mutations have transactional variants: `AttachOrFail`, `AttachManyOrFail`, `DetachOrFail`, `DetachManyOrFail`, `UpdateExistingPivotOrFail`, `SyncOrFail`, `SyncWithoutDetachingOrFail`, `SyncWithPivotValuesOrFail`, `SyncRecordsOrFail`, `ToggleOrFail` and `ToggleRecordsOrFail`. Arguments, return values, pivot filters, morph discriminators and touch flags follow the corresponding ordinary methods. A root operation starts and commits a transaction; exceptions roll back pivot changes and propagated timestamp writes together. A supplied transaction or active `DatabaseTransactions` scope is reused with a savepoint when supported, preserving earlier outer work on failure and leaving commit ownership with the caller. Callbacks registered during a failed managed savepoint are discarded. Providers without savepoint support cannot isolate a nested failure from the rest of the outer transaction. Model objects retain their in-memory state after rollback. [Laravel transactional pivot tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentBelongsToManyOrFailTest.php)

The transactional variants use an internal copy bound to the active transaction; the original relationship remains reusable and its public `OnClone` callbacks are not invoked by this internal operation. Transaction binding also applies to queries used for membership and touch propagation. [Laravel transactional mutation wrappers](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Database/Eloquent/Relations/Concerns/InteractsWithPivotTable.php)

`Model.Query<User>(connection).WithBelongsToMany<Role>("roles").Get()` loads all parents' related rows with one additional joined query. Each parent caches an array, including an empty array when no links match. Shared related rows use separate model instances for each pivot association. This preserves per-parent pivot values and accessor names.

Pass optional table and key overrides as with `BelongsToMany`. The `configure` callback receives a `BelongsToManyRelation<T>` for pivot columns, filters, ordering, accessor names, nested eager loads, and related soft-delete options. Eager loading also applies to `First` and paginated parent items, uses caller transactions, and skips the related query when no parent keys exist.

In `WithHasMany`, `WithHasOne`, and `WithBelongsToMany` callbacks, `OrderBy(...).Limit(2).Offset(1)` selects rows within each parent's group. SQLite window functions apply the limit before rows are hydrated, retaining one batched related query. HasOne defaults to one row per parent; an offset skips rows within that group. Direct model/relationship queries retain ordinary global limits. The SQL builder exposes `GroupLimit(count, partitionColumn)` for explicit grouped queries and removes its internal row-number field from returned rows. [Laravel eager-limit tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentEagerLoadingLimitTest.php)

### Polymorphic many-to-many relationships

`post.MorphToMany<Tag>(connection, "taggable")` uses the `taggables` table with `taggable_id`, `taggable_type`, and `tag_id`. `tag.MorphedByMany<Post>(connection, "taggable")` reads or writes the inverse direction, constraining the type to Post's `MorphClass`. Override table, pivot keys, model keys, and type column for custom schemas. The usual pivot attributes, timestamps, aliases, create/save, attach/detach, sync, and toggle operations apply in both directions.

All pivot queries and writes are scoped to the discriminator, so parents of different types can share the same ID and tag. Loaded pivots expose `MorphType` and `MorphDiscriminator`; their saves, refreshes, and deletes include the type alongside the original pivot keys.

`WithMorphToMany<Tag>("tags", "taggable")` and `WithMorphedByMany<Post>("posts", "taggable")` batch eager loads through the same type-scoped join. They support related-query callbacks, per-parent limits, soft-delete options, custom keys, and caller transactions. [Laravel polymorphic many-to-many tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentPolymorphicRelationsIntegrationTest.php)

Custom pivot subclasses and touching related timestamps remain pending.

Loaded models and model sequences are included recursively by `ToDictionary`/`ToJson`. Relation keys become snake case, and hidden/visible rules apply to the original relation names. Circular references serialize repeated models’ attributes without traversing their relations again.

Override `AttributeAccessors` with `ModelAttribute` getter/setter delegates to transform attribute access and assignment. Getters receive raw stored values, and setters return stored values. Protected `Appends` and instance `Append(names)` include computed getters in serialization. Hidden/visible rules also apply to appended values. Multi-column setter results and accessor caching remain pending.

A `ModelAttribute` setter may return an `IReadOnlyDictionary<string, object?>` to assign several raw columns. Set `Cache: true` to reuse a getter’s result until attribute assignment or raw hydration invalidates the cache. Automatic persistence of mutations inside cached objects remains pending.

Cached accessor values with setters are merged back into raw attributes before dirty checks, raw attribute reads, and original-state synchronization. Mutating a cached value object and saving the model therefore persists the setter’s mapped columns.

Models implement `IUrlRoutable`. Override `RouteKeyName` for slug URLs, or use explicit binding fields. Register `EloquentRouteModelResolver<User>` as the scoped `IRouteModelResolver<User>` service with an open scoped `DbConnection` to resolve incoming `RouteModel<User>` parameters through Eloquent queries. Scoped child bindings and soft-delete route options remain pending.

Standard `JsonSerializer.Serialize(model)` uses model attribute/relation serialization, including hidden fields, through its read-only dictionary contract. This also applies to models inside paginator JSON. JSON deserialization into models is intentionally explicit through attribute assignment/hydration APIs so mass-assignment rules can be chosen by the caller.

`Model.Query<User>(connection).WithHasMany<Post>("posts").Paginate(15, 2)` returns typed model items with length-aware totals and page metadata. Eager loads apply to page items, and paginator JSON uses model serialization rules. Empty results return an empty page with a zero total.

Override `UsesSoftDeletes` to enable timestamp-based deletion. Model queries exclude deleted rows by default, with `WithTrashed`, `OnlyTrashed`, and `WithoutTrashed` controlling filtering. `Restore` restores a row and `ForceDelete` removes it permanently. The default column is `deleted_at`. Queries apply these scopes through model query terminal methods.

`OnlyTrashed` and `WithoutTrashed` append explicit not-null/null filters and remove the default global soft-delete scope. `WithTrashed` removes that global scope but retains explicit filters already added. Thus `OnlyTrashed().Restore()` targets deleted rows only, whereas a fresh builder's `Restore()` updates all matching rows, including live ones. [Laravel soft-delete scope tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseSoftDeletingScopeTest.php)

`RestoreOrCreate(attributes, values)` includes trashed records, retrieves or creates a match, then calls its `Restore` method. `CreateOrRestore(attributes, values)` attempts creation first, recovers a matching unique-key conflict, then restores the result. Without a unique constraint, the create-first variant can insert another row even when matching attributes already exist. Existing matches retain their attribute values; `values` are used for creation. Both accept dictionaries or lazy values factories, retain `WasRecentlyCreated`, honor custom keys and deleted-at columns, and leave the builder including trashed rows. The target model must use soft deletes. [Laravel model restoration tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Database/DatabaseEloquentSoftDeletesIntegrationTest.php#L477)

The helpers work on direct, polymorphic child, through and pivot relationships. Parent constraints still apply; through parents remain independently scoped and are not restored. Pivot variants accept a third `pivotAttributes` dictionary, attach unrelated existing matches and preserve existing attachment values. Restoration uses the query's connection, transaction and event dispatcher. It runs for newly created models as well as existing ones. As in Laravel, the helper returns the model even when a restoring/saving listener cancels restoration; inspect its state or call `Restore` directly when its boolean result is needed. Savepoints protect creation attempts inside an active transaction; an attachment followed by cancelled restoration is retained unless the caller rolls back. [Laravel relationship restoration tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Database/EloquentRelationRestoreOrCreateTest.php)

Override `CustomCasts` with `IAttributeCast` instances for application value types. Get/Set methods receive the model, key, value, and raw attribute snapshot. Set may return a single stored value or a dictionary of raw columns. Original reads supply the original snapshot. Custom-cast object caching and custom serialization hooks remain pending.

## Migration history

`SqliteMigrationRepository` records applied migrations on an open SQLite `DbConnection`. The caller owns the connection. The default table is `migrations`. Supply a different table name or an active transaction in the constructor when needed.

```csharp
var history = new SqliteMigrationRepository(connection);
if (!history.RepositoryExists()) history.CreateRepository();
var batch = history.GetNextBatchNumber();
history.Log("2026_01_01_create_posts", batch);
```

`GetRan()` lists names by batch and then name. `GetLast()` returns the latest batch in descending migration-name order for rollback. `Delete(name)` removes that migration’s history. An empty history has no last batch and its next batch is 1.

Use `GetMigrations(steps)` to select rollback records across positive-numbered batches, newest batch first and descending by migration name within each batch. Use `GetMigrationsByBatch(batch)` to select one batch in descending migration-name order.

`GetMigrationBatches()` maps each applied migration name to its batch number. If the history contains a name more than once, the lookup returns its latest batch. `DeleteRepository()` drops the configured history table.

`SimplePaginate(connection, perPage: 15, page: 1, pageName: "page", transaction: transaction)` returns a [simple paginator](pagination.md) by fetching one extra row and issuing no total-count query. `ModelQuery<T>.SimplePaginate(perPage, page, pageName)` applies model and soft-delete scopes and the query's existing transaction. Both replace prior offset/limit settings; filter, projection and ordering choices remain in effect. Configure the returned paginator's path and appended query values as needed.

Model cursor pagination is available through `Model.Query<User>(connection).CursorPaginate(15, cursor, "after")`. It shares normal model hydration, scopes, eager loading and transactions, defaults to the qualified primary key when unordered, and fetches one look-ahead row without counting. See [pagination](pagination.md) for ordering, cursor names and date serialization.

`Latest()` and `Oldest()` on a model query order by its `CreatedAtColumn`; a null timestamp column falls back to `created_at`. When the query has joins, the default column is qualified with the model table to avoid ambiguous timestamps. An explicit column such as `Latest("published_at")` is used as supplied. Both methods return the same query and compose with normal retrieval, pagination and cursor pagination.

SQLite queries compose with `Union(otherQuery)` and `UnionAll(otherQuery)`. Each arm is an independent snapshot; later changes to the supplied query do not change the compound query. `Clone()` copies every arm. Configure an arm's ordering/limits before adding it; ordering, limits and offsets added after the first union apply to the compound result. Aggregate reads and pagination counts include union rows, while pagination counts remove the compound page bounds. Parameter namespaces remain independent through nested unions and imported subqueries.

Union cursor pages resolve selected aliases and expressions separately in every arm. Supply a deterministic ordering tuple that is unique across the entire result, including arms; `UnionAll` retains duplicate rows, which identical cursor tuples cannot distinguish. Nested unions support recursive cursor constraints in .NET. This deliberately extends the pinned Laravel runtime, whose deeper union arms can repeat rows during cursor traversal; native reference comparisons cover nested reads/counts, and separate .NET checks require complete, progressing traversal. SQLite's normal compound-query ordering restrictions still apply.

Typed model queries expose `Union(otherModelQuery)` and `UnionAll(otherModelQuery)`, including queries for a different model type. The added arm snapshots that model's read preparation, soft-delete state and registered scopes. A raw `SqliteQueryBuilder` can also be supplied. All rows hydrate as the root model and execute through the root query's connection and transaction; align the selected output columns across arms.

`ToBase()` returns an independent `SqliteQueryBuilder` snapshot with read preparation and model scopes applied, without executing a query. Later changes to either query remain independent. This internal snapshot does not invoke public `OnClone` callbacks. It is useful for scoped SQL composition that does not require model hydration.

`FromSub(source, alias)` replaces a raw or model query's source with an independent subquery snapshot. Source bindings remain isolated from outer predicates, selections and joins; nested and union sources compose normally. Replacing the source discards the previous source bindings, and cloning preserves an independent copy. A model query accepts another model query as the source, applying its read preparation and scopes through `ToBase` first. The outer query controls execution and model hydration.

For model scopes and relationship predicates that use the model's qualified table name, use that table name as the subquery alias and retain the required columns. With a subquery source, `Latest()`/`Oldest()` keep the default creation timestamp unqualified even when joins exist, matching Laravel. Supply an explicit qualified column if multiple projected sources expose the timestamp.

`Chunk(count, callback)` processes ordered query results a batch at a time; the callback receives a read-only batch and a one-based page number. Return `false` to stop immediately. Raw queries take the connection first and an optional transaction last; model queries retain their connection, transaction, scopes, hydration and eager loading. A raw query requires explicit ordering. A model query defaults to its qualified primary key. Initial limits and offsets constrain the entire traversal. `Chunk(0, ...)` performs no reads after ordering validation; negative sizes throw.

`Each(callback, count: 1000)` calls a boolean callback for every item, stopping on `false`; its zero-based callback index resets in each batch, matching Laravel. `ChunkMap(callback, count: 1000)` transforms items batch by batch and returns a materialized read-only list containing every mapped value.

`Lazy(chunkSize: 1000)` returns a deferred `IEnumerable` and requires a positive size. It captures the initial bounds when created, reads only when enumerated and releases completed batches before fetching another. Early disposal or LINQ `Take` stops further reads; repeated enumeration starts from the captured bounds. Keep the caller's connection and transaction available during enumeration. Chunking/lazy reads mutate the query's page bounds, so clone the query before traversal when retaining its original state. `GetLimit()` and `GetOffset()` inspect raw query bounds, including compound-union bounds.

```csharp
var completed = Model.Query<User>(connection).Chunk(200, (users, page) =>
{
    ProcessBatch(users, page);
    return true;
});
foreach (var user in Model.Query<User>(connection).Lazy(200))
    ProcessUser(user);
```

`ChunkById(count, callback)` and `ChunkByIdDesc` traverse ascending/descending keys; `OrderedChunkById` accepts an explicit direction. `EachById(callback, count: 1000)` supplies a global zero-based index. `LazyById(chunkSize: 1000)` and `LazyByIdDesc` defer reads and stop fetching when enumeration ends. These methods clone the query per batch, preserve its original state, apply an initial offset only to the first batch and respect the total limit. Model clone callbacks execute for each clone, including the zero-count guard clone.

The default key column is `id` for raw queries or the model's `KeyName`. Supply `column` and `alias` when ordering by a qualified or renamed selected field, for example `ChunkById(200, callback, "users.id", "user_id")` with `id as user_id` selected. Missing continuation fields raise the native operation-specific error; an early callback stop does not require a continuation key. Model traversal uses `GetRawOriginal(alias)`, preserving text keys and avoiding cast/accessor or callback changes to the current attribute. `GetRawOriginal()` returns the raw original snapshot, while its keyed overload accepts a default for missing attributes.

Direct unions are rejected for key-based batching. Wrap union results with `FromSub` to constrain the complete compound result before traversal. Offset-based `Chunk` and `Lazy` continue to support direct unions. Use a unique monotonic key and avoid conflicting earlier ordering when processing rows that may be updated or deleted. Lazy enumerator disposal releases the retained batch even when traversal ends early.

`SqliteQueryBuilder.Cursor(connection, transaction)` streams rows through one deferred database reader. Model `Cursor()` prepares the query/scopes and hydrates each streamed row. It leaves eager-load definitions unevaluated, matching Laravel; use batched `Lazy` when relations must be eager loaded. Opening/enumerating the cursor does not require ordering, and query projections, bounds, union sources and subquery sources compose normally. Each enumeration opens a new command/reader from the query's current state. Creating a raw cursor initializes its default selection to `*`.

Keep the caller's connection and transaction available throughout enumeration. `foreach`, LINQ `Take` and normal enumerator disposal release the reader/command on completion, early stop or consumer exceptions, without closing the caller's connection. Rows are independent snapshots. A group-window cursor retains the native `laravel_row` field; ordinary limits remain inside the window query. Streaming uses a live reader, so provider rules govern other commands issued during enumeration.

```csharp
foreach (var user in Model.Query<User>(connection).OrderBy("id").Cursor())
    ProcessUser(user);
```

Raw/model query `Tap(callback)` invokes a callback immediately and returns the same query, ignoring its result. `Pipe(callback)` returns a non-null result, or the original query when the callback returns null/void. Builder-returning and void overloads preserve the fluent query type; callbacks returning arbitrary values expose an `object` result for pattern matching or casting. False, zero, empty strings and empty arrays are retained. Exceptions propagate with their original identity. These helpers only execute SQL when the callback requests a database operation.

With `using LaravelDotnet.Support`, queries also use the existing generic `When`/`Unless` extensions: PHP truthiness, optional default callbacks and deferred condition callbacks apply to raw/model queries. A null callback result retains the query. Use `WhenResult`/`UnlessResult` when a callback may return a scalar or another result type.

```csharp
using LaravelDotnet.Support;

var query = Model.Query<User>(connection)
    .Tap(q => q.OrderBy("id"))
    .When(minimumId, (q, value) => q.Where("id", ">=", value));
if (query.Pipe(q => q.Count()) is long count)
    ProcessCount(count);
```

Relative-date filters are available on raw/model queries: `WherePast`, `WhereNowOrPast`, `WhereFuture`, `WhereNowOrFuture`, `WhereToday`, `WhereBeforeToday`, `WhereTodayOrBefore`, `WhereAfterToday` and `WhereTodayOrAfter`, with corresponding `OrWhere...` variants. Each accepts one column or an `IEnumerable<string>`. Multiple columns use the method's AND/OR conjunction directly; an empty collection adds no predicates.

An optional `TimeProvider` supplies the clock; the default is `TimeProvider.System`. Predicates capture one UTC reading when configured and bind fixed values, so later clock changes and cloning do not change the comparison. Instant comparisons use the SQL timestamp's second precision; today-relative comparisons use the UTC calendar date. Supply a fixed provider for deterministic tests or application clocks. No clock/provider is retained by the query.

The 72 single/multiple-column raw/model wrappers are generated from `tools/relative-date-predicates.json`. Regenerate with `python tools/generate-relative-date-predicates.py`; the local release gate runs `--check` to detect drift. The native exporter invokes Laravel's methods independently to verify the metadata's comparisons against the pinned behavior.

SQLite JSON filtering is available on raw/model queries through `WhereJsonContains`/`WhereJsonDoesntContain`, `WhereJsonContainsKey`/`WhereJsonDoesntContainKey` and `WhereJsonLength`, with `OrWhere...` variants. Length comparisons accept equality shorthand or an explicit operator. SQLite containment accepts one scalar or trusted `SqlExpression`; structured containment values are rejected. `JsonElement`, `JsonDocument` and `JsonNode` scalar inputs are converted when the predicate is configured, so later document disposal does not affect bound values. Length values follow the native integer/first-array-value conversion.

Arrow selectors such as `options->languages`, `users.options->nested->value` and `options->matrix[0][1]` work in predicates, ordinary comparisons, null checks, projections and ordering. Use `Select("options->languages[0] as language")` to name extracted output. Dots inside a path segment denote a literal key; arrows separate nested keys. Paths preserve the pinned SQLite grammar's quoting for apostrophes, Unicode keys and array-index suffixes.

Key existence distinguishes an explicit JSON null from a missing path: `WhereJsonContainsKey("options->language")` includes present null values. Ordinary `WhereNull` on an arrow selector uses SQLite's extracted value, which is null for missing paths and JSON nulls. Predicates bind scalar values independently and compose through cloning and imported subqueries. The underlying SQLite connection must support its JSON functions.

SQLite `Update` accepts JSON paths in its value dictionary, including model bulk updates. Paths targeting the same document become one `json_patch(ifnull(column, json('{}')), json(parameter))` assignment. Nested objects merge; arrays replace their target value; patch nulls remove object keys. A SQL-null document starts as an empty object. Ordinary array/dictionary column values are encoded as whole JSON documents. Ordinary `SqlExpression` assignments remain trusted SQL, and date/time assignments use the native SQL timestamp format.

Write paths follow Laravel's SQLite merge-patch grouping rules. Numeric arrow segments construct array-shaped patches when sequential. Bracket suffixes such as `meta->tags[0][2]` become literal object keys in the patch, as in the pinned tests; they do not perform an indexed array-element replacement. Multiple path updates share one canonical PHP-compatible JSON encoder, also used by cursor tokens, preserving Unicode/slash escaping and finite-number spelling. Caller transactions, row limits and joined-update filters remain available. Invalid stored JSON errors propagate from SQLite.

```csharp
Model.Query<User>(connection).Where("id", 1).Update(new Dictionary<string, object?>
{
    ["options->security->enabled"] = true,
    ["options->languages"] = new[] { "en", "fr" },
    ["options->obsolete"] = null,
});
```


### Scalar subquery comparisons

`Where(source, comparison, value)` and `OrWhere` accept a raw query builder, a trusted `SqlExpression`, or an `Action<SqliteQueryBuilder>` configuring a tableless scalar source on the left. A query builder or model query can also be the value on the right of a column comparison. Model query overloads accept model sources on either side and apply source read preparation and scopes through `ToBase`.

```csharp
var title = new SqliteQueryBuilder("posts").Select("title").Where("id", 1);
var sameTitle = new SqliteQueryBuilder("posts").Where("title", title).Get(connection);
var scalar = new SqliteQueryBuilder().SelectRaw("?", "Foo Post");
var matches = new SqliteQueryBuilder("posts").Where(scalar, "=", "Foo Post").Get(connection);
var byCallback = Model.Query<Post>(connection).WhereSubquery("id", q => q.SelectRaw("?", 1)).Get();
```

Use `WhereSubquery`/`OrWhereSubquery` for a callback on the right of a column comparison. These explicit names preserve the existing `Where("column", null)` overload. Sources are captured as independent SQL/binding snapshots when the predicate is configured; later source mutations do not change the outer query. Tableless builders support scalar `SelectRaw`, execution, cloning and nested predicates. `Select()` resets the projection to `*`; an explicit empty array retains its existing behavior. SQLite determines scalar semantics for empty or multirow sources.

The `scalar-subqueries` fixture expands pinned Laravel integration cases `testWhereValueSubQuery`, `testWhereValueSubQueryBuilder` and `testSelect` into raw/model, callback/expression/builder, comparison and conjunction scenarios. The exporter runs these translated cases against the pinned native framework and checks SQL, positional bindings and selected IDs.


### Subquery membership

`WhereIn`, `WhereNotIn`, `OrWhereIn` and `OrWhereNotIn` accept a raw query builder or a callback configuring a fresh tableless builder. Typed model queries also accept model sources, applying their read preparation and scopes before capturing SQL and bindings. Use `modelSource.ToBase()` when passing a model source to a raw builder. Existing collection-valued predicates remain available on both raw and model queries.

```csharp
var eligible = new SqliteQueryBuilder("users").Select("id").Where("age", ">", 25).Limit(3);
var selected = new SqliteQueryBuilder("users").WhereIn("id", eligible).Get(connection);
var excluded = Model.Query<User>(connection).WhereNotIn("id", q =>
    q.From("users", "source").Select("source.id").Where("source.age", ">", 25)).Get();
```

Sources are independent snapshots and can contain unions or correlated column predicates. Empty sources and null-valued projections retain SQLite's `IN`/`NOT IN` semantics. The caller must project a single column. `From(table, alias)` replaces the table source and discards any previous `FromSub` bindings; it retains the query's other clauses. Use the model's expected table name/alias when its scopes or relationships qualify columns.

The `subquery-membership` reference fixture expands Laravel's pinned `DatabaseQueryBuilderTest::testSubSelectWhereIns` across raw/model roots, builder/callback/model sources, AND/OR, negation, limits, empty and null results, unions and correlated sources. Native SQL, positional bindings and selected IDs are compared with the port.


### Subquery ordering

`OrderBy(source, direction)` and `OrderByDesc(source)` accept a raw query builder or callback configuring a fresh tableless builder. Typed model queries also accept a model query as the ordering source; its scopes are applied through `ToBase`. Scalar sources can correlate with the outer query.

```csharp
var latestLogin = new SqliteQueryBuilder("logins").Select("created_at")
    .WhereColumn("user_id", "users.id").OrderByDesc("created_at").Limit(1);
var users = Model.Query<User>(connection).OrderByDesc(latestLogin).OrderBy("id").Get();
```

Ordering captures an independent SQL/binding snapshot. Clones retain their own order bindings; `Reorder` clears them; pagination counts omit them with the order clauses. Ordering added after a union belongs to the compound query. SQLite restricts compound ordering expressions to its output columns, so use a projected alias or wrap the union in `FromSub` when execution requires a scalar ordering expression. For cursor pagination, project the computed value under an alias and order by that alias so the cursor can read it from each row.

The `subquery-ordering` fixture expands the pinned `DatabaseQueryBuilderTest::testOrderBySubQueries` into SQLite-compatible builder, callback and model sources, correlated latest-login queries, bound filters, nested sources, both directions and the descending helper. SQL, bindings, selected IDs and pagination counts are checked against native Laravel.


### Subquery and expression projections

`SelectSub(source, alias)` appends a scalar projection. A raw query accepts another raw builder or a callback configuring a fresh tableless builder. A typed model query additionally accepts another model query, applying its read preparation and scopes through `ToBase`. Model queries expose fluent `Select`, `AddSelect`, `SelectRaw` and `SelectExpression` methods alongside `SelectSub`.

```csharp
var posts = Model.Query<Post>(connection).Select("id", "title")
    .SelectSub(q => q.Select("content"), "foo")
    .SelectExpression("1 + 1", "expr").Get();
```

The tableless `select content` in this example reads the outer row's content, matching Laravel's integration test. A source with its own `From` can instead select from another table or use correlated predicates. Sources capture independent SQL/binding snapshots, including bound literals and unions. Call `Select` first when retaining base columns; `SelectSub` alone projects only the subquery. Replacing the selection clears previous selection bindings. `Select()` restores `*`, and `AddSelect` appends columns without removing existing projections.

`SelectExpression` accepts a trusted SQL string or `SqlExpression`, wraps it in parentheses and assigns the supplied alias. Use `SelectRaw(sql, values)` or a bound `SelectSub` source for parameterized values.

The `subquery-projections` reference fixture expands pinned integration cases `testSelectWithSubQuery`/`testAddSelectWithSubQuery` and unit cases `testSubSelect`, `testSubSelectResetBindings` and `testSelectExpression`. It checks native SQL, positional bindings and raw/model attributes for correlated, bound, union and tableless sources with appended or replaced projections.


### Existence subquery sources

`WhereExists`, `WhereNotExists`, `OrWhereExists` and `OrWhereNotExists` accept raw builders or callbacks configuring fresh tableless builders. Typed model queries accept raw, callback and model sources; model sources apply read preparation and scopes through `ToBase`. Pass `modelSource.ToBase()` when using a model source with a raw builder.

```csharp
var users = Model.Query<User>(connection).WhereExists(q => q.From("orders")
    .WhereColumn("orders.user_id", "users.id").Where("active", 1)).Get();
```

Callbacks run once when the predicate is configured. SQL and bindings are captured independently, so later source changes and outer clones do not rerun callbacks or alter the captured source. Correlated predicates, nested sources, unions and empty results retain native SQLite existence semantics. An existence source's selected values may be null; existence depends on rows, not their projected values.

The `existence-subqueries` fixture expands Laravel's pinned `DatabaseQueryBuilderTest::testWhereExists` across conjunctions, negation, raw/model roots, callback/builder/model sources, nested and union queries, empty results and a filtering global scope. It checks native SQL, positional bindings and selected IDs.


### Fluent model predicates

Model queries expose the raw builder's ordinary OR/negation, null, column, row-value, range, pattern, raw SQL and all/any/none predicates directly. Dictionary and `ValueComparison` collections provide grouped conditions; nested callbacks receive a `SqliteQueryBuilder` and retain the outer model query's fluent return type.

```csharp
var users = Model.Query<User>(connection).WhereBetween("age", 18, 65)
    .WhereNotNull("email").WhereColumn("age", ">=", "min_age")
    .Where(q => q.Where("active", true).OrWhere("role", "admin")).Get();
```

The 118 additional overloads are generated from `tools/model-predicate-forwarders.json`. Run `python tools/generate-model-predicate-forwarders.py` after reviewing metadata changes. The generator checks each source signature against `SqliteQueryBuilder`; the local gate runs `--check` to reject drift. The `model-predicates` fixture executes 144 scenarios through native Eloquent, expanding the pinned Laravel ordinary, negated, null, pattern, column, range, row-value and all/any/none query-builder tests and comparing SQL, bindings and selected model IDs.


### Absolute date and time predicates

Raw and model queries expose `WhereDate`, `WhereTime`, `WhereDay`, `WhereMonth` and `WhereYear`, plus their OR variants. Each accepts an equality shorthand or explicit comparison. Dates accept strings, `DateOnly`, `DateTime` and `DateTimeOffset`; times accept strings, `TimeOnly`, `DateTime` and `DateTimeOffset`; calendar parts accept integers/strings or supported date values. Date/time values use their own calendar/clock fields, including an offset value's local fields.

```csharp
var events = Model.Query<Event>(connection).WhereDate("created_at", new DateOnly(2015, 12, 21))
    .WhereTime("created_at", ">=", new TimeOnly(22, 0)).Get();
```

These predicates also accept trusted `SqlExpression` values, including date, time and numeric expressions. Expressions remain inline inside SQLite's cast and add no value binding. Ordinary values bind their normalized date/time/calendar representation. The 20 model overloads are included in the predicate generator metadata.

The `calendar-predicates` fixture expands Laravel's pinned SQLite date, day, month, year and time query-builder tests into 400 raw/model scenarios covering explicit/shorthand comparisons, conjunctions, scalar values, date/time values, offsets, .NET date/time-only equivalents and SQL expressions.


### Model grouping, HAVING and ordering

Typed model queries expose `GroupBy`/`GroupByRaw`, ordinary/OR/nested/raw/null/range HAVING predicates, `OrderByDesc` for columns, `OrderByRaw`, `Reorder`, `InRandomOrder` and `Distinct`. Every method retains the model query's fluent type. Nested HAVING callbacks receive a `SqliteQueryBuilder`.

```csharp
var departments = Model.Query<Sale>(connection).Select("department")
    .SelectRaw("count(*) as total").GroupBy("department")
    .Having("total", ">=", 2).OrderByDesc("department").Get();
```

Raw grouping, HAVING and ordering each maintain their own binding namespace. `Reorder()` clears ordinary and compound order bindings; `Reorder(column, direction)` replaces them. Grouped pagination counts retain grouping/HAVING bindings and omit ordering with its bindings.

The 42 forwarding overloads are reviewed in `tools/model-clause-forwarders.json`. The existing generator handles all metadata sets by default; use `python tools/generate-model-predicate-forwarders.py --group clauses` to regenerate only these clauses. Its `--check` mode validates source signatures and generated output for all groups. The `model-clauses` reference fixture expands Laravel's pinned grouping, ordering, reordering, ordinary/nested/raw HAVING tests into 168 native Eloquent scenarios, comparing SQL, bindings, hydrated attributes and pagination counts.


### Model joins

Typed model queries expose inner, left, right and cross table joins, ON callbacks, literal-value join predicates and subquery joins. `JoinSub`, `LeftJoinSub`, `RightJoinSub` and `CrossJoinSub` accept raw query builders or typed model sources. Model sources apply read preparation/scopes through `ToBase` before capturing independent SQL and bindings. Joined rows hydrate the outer model type.

```csharp
var activeOrders = Model.Query<Order>(connection).Where("active", 1);
var users = Model.Query<User>(connection).Select("users.*")
    .JoinSub(activeOrders, "orders", "users.id", "orders.user_id").Get();
```

Choose explicit projections when joined tables expose overlapping column names. Repeated joined rows remain repeated models unless the query requests `Distinct`. ON callbacks receive `SqliteJoinClause`; its column comparisons and bound value predicates remain separate from outer WHERE bindings. Right joins require SQLite support for that join type.

The 35 overloads are generated from `tools/model-join-forwarders.json`. Entries marked `modelSource` also generate a constrained model-source overload through the common snapshot helper. Regenerate all groups with `python tools/generate-model-predicate-forwarders.py`, or select `--group joins`. The `model-joins` fixture expands pinned Laravel basic/cross/subquery join tests into 69 native Eloquent scenarios, comparing SQL, bindings, hydrated attributes and counts for table, callback and scoped subquery sources, including unmatched rows.


### Integer-only membership

Raw and model queries expose `WhereIntegerInRaw`, `WhereIntegerNotInRaw` and their OR variants. They recursively flatten collections/dictionaries and capture integer literals instead of adding one parameter per value, matching Laravel's integer membership methods. Large ID sets can therefore avoid SQLite's bound-variable limit.

```csharp
var users = Model.Query<User>(connection).WhereIntegerInRaw("id", new object?[]
{
    "1a", 2, new Dictionary<string, object?> { ["id"] = 5 }
}).Get();
```

Values use the pinned 64-bit PHP integer coercion rules: numeric string prefixes, truncation, booleans/nulls and numeric enum values normalize to integer literals. Duplicates retain their input order. Empty inclusion/exclusion sets become `0 = 1`/`1 = 1`. Sources enumerate once during configuration; later source changes, reads and clones retain the captured literals. Nested cycles and unsupported object values fail before a predicate is added. Use ordinary `WhereIn` for bound values requiring their original types.

The `integer-membership` fixture expands the pinned Laravel integer inclusion/exclusion tests into 256 raw/model and array/collection scenarios, checking SQL, bindings and selected IDs for nested dictionaries, enums, scalar coercion, string prefixes, 64-bit boundaries, floating-point conversion and non-finite values. A local 50,000-ID case verifies execution without value parameters, plus source enumeration, snapshot and validation checks.


### Expression and subquery range operands

`WhereBetweenColumns`, `WhereNotBetweenColumns` and their OR variants accept column-name strings or trusted `SqlExpression` bounds, including mixed pairs. The compared column can also be a SQL expression, raw scalar query or model scalar query. Model sources apply scopes and capture an independent SQL/binding snapshot. Use the named `WhereBetweenColumnsSubquery`/`WhereNotBetweenColumnsSubquery` methods and OR variants for callbacks configuring a fresh scalar builder.

`WhereValueBetween`, `WhereValueNotBetween` and their OR variants compare a scalar value against each row's lower/upper columns or expressions. Ordinary values bind normally; a `SqlExpression` value remains inline. Both families expose fluent model APIs through the predicate metadata generator.

```csharp
var ranges = Model.Query<Range>(connection)
    .WhereValueBetween(7, "min_value", "max_value")
    .WhereBetweenColumns("score", new SqlExpression("min_value + 1"), "max_value").Get();
```

Use ordinary `WhereBetween` when lower/upper values should be parameters. Column-based bounds are names or explicit SQL expressions. Bounds are validated before scalar-source bindings are imported, so rejected operands do not append a partial predicate or its bindings. Nulls and inverted ranges retain SQLite's range semantics.

The `expression-ranges` fixture expands the pinned Laravel column/value BETWEEN tests into 480 raw/model scenarios, comparing SQL, positional bindings and selected IDs for mixed expression bounds, scalar builder/callback/scoped model sources, values, nulls, inverted ranges and date strings. Additional checks cover snapshots, callback timing, existing string overloads and rejected-bound isolation.


### Typed boolean SQL conditions

`ISqlConditionExpression` supplies a trusted boolean SQL fragment through its `Sql` property. `SqlConditionExpression` provides an immutable implementation. Raw and model `Where`/`OrWhere` and `Having`/`OrHaving` accept this contract directly, including inside nested callbacks.

```csharp
var sales = Model.Query<Sale>(connection)
    .Where(new SqlConditionExpression("price >= 20 or price is null")).Get();
```

Condition fragments retain the SQL precedence written by their author; add parentheses when the fragment should form a group. The SQLite adapter captures the `Sql` property once at configuration and retains that text through cloning and subquery imports. Custom implementations should provide stable SQL. Empty/null condition text is rejected before a clause is added. Conditions supply SQL without additional value bindings; use `WhereRaw`/`HavingRaw` with values for parameterized fragments. `SqlExpression` remains the scalar/value-expression API.

The `condition-expressions` fixture expands Laravel's pinned `testWhereExpression` and `testHavingExpression` cases through the native condition contract, with its contract source hashes checked alongside the runtime. It compares 112 raw/model WHERE/HAVING scenarios for SQL, positional bindings and hydrated rows, including quoted parameter-like text. Additional checks cover custom condition capture, validation, nesting and imported-query parameter namespaces.


### Custom SQL value expressions

`ISqlExpression` provides a stable SQL value fragment through its `Sql` property. `SqlExpression` implements this contract, and `ISqlConditionExpression` extends it, mirroring Laravel's expression/condition contract hierarchy. Custom implementations work in value predicates, memberships, date/time/calendar comparisons, JSON containment/length, range operands, projections, ordering, ordinary updates, inserts and schema defaults.

```csharp
sealed class SqlValue(string sql) : ISqlExpression { public string Sql => sql; }

var items = Model.Query<Item>(connection).Where("score", new SqlValue("1 + 2"))
    .SelectExpression(new SqlValue("score + 1"), "computed").Get();
```

Expression-valued INSERT, batch INSERT, ignore, identity-returning and UPSERT rows emit their SQL directly and omit those values from the parameter list. Other row fields keep their ordinary bindings. SQLite's identity helper uses `RETURNING last_insert_rowid()`; the native reference uses an INSERT followed by its driver's identity API. Expression fragments supply trusted SQL without new value bindings, and should return stable text. Existing concrete expression overloads remain available.

Model `WithAggregate` and `WithSum`/`WithAvg`/`WithMin`/`WithMax` accept expression arguments, as do pivot/through aggregate expression APIs. Default aliases use Laravel's naming rules, including numeric expression suffixes. A condition expression used as the first WHERE argument retains condition dispatch, even through an `ISqlExpression` reference.

The `expression-contracts` fixture expands pinned expression, date, membership, insert/identity and aggregate cases into 150 native scenarios across built-in expressions, custom value expressions and condition expressions. It compares executed SQL, prepared bindings and results across read/write paths; the identity case accounts for the documented SQLite RETURNING adaptation. Additional checks verify custom schema defaults, returning inserts, conflict handling and rejected expression text.


### Expression columns in predicates and grouping

Raw and model queries accept `ISqlExpression` columns in ordinary BETWEEN predicates, single/list null predicates, grouping and ordinary/null/range HAVING clauses. Column comparisons accept mixed column-name/expression pairs with equality shorthand or an explicit operator. Null/group expression lists capture all fragments before appending clauses, so invalid expressions leave the query unchanged.

```csharp
var items = Model.Query<Item>(connection).WhereNull(new SqlExpression("nullif(score, 3)"))
    .WhereColumn(new SqlExpression("score + 1"), ">", "baseline").Get();
```

Expression columns and groups add no bindings of their own; comparison values and range bounds keep their normal WHERE/HAVING parameter namespaces. A condition-marker expression in the first ordinary HAVING argument retains native condition dispatch. Use parentheses within an expression when its SQL precedence requires them.

The metadata generator validates signatures across every `SqliteQueryBuilder` partial file and generates the matching model APIs. The `expression-columns` fixture expands pinned column/null/range/grouping/HAVING tests into 240 native raw/model cases across built-in, custom and condition expressions, comparing SQL, bindings and rows. Additional checks cover invalid-list isolation, snapshots and parameterless compatibility.


### SQLite bitwise predicates

The comparison APIs accept SQLite's `&`, `|`, `<<` and `>>` operators in raw/model WHERE, negated WHERE, column comparisons and HAVING clauses. SQLite evaluates the integer result as the clause's truth value; zero/null results do not satisfy a clause. Values use ordinary bindings or explicit SQL expressions.

```csharp
var writable = Model.Query<User>(connection).Where("permissions", "&", 2).Get();
```

Masks and shifts retain SQLite's signed 64-bit behavior, including negative shift counts and counts at/above the word width. Literal null operands are rejected for ordinary WHERE/HAVING operator/value calls before mutation, matching Laravel's argument validation. SQL-expression nulls and nullable columns retain the database's null behavior. Operators unsupported by SQLite, such as `^`, remain rejected.

The `sqlite-bitwise` fixture expands the pinned `DatabaseQueryBuilderTest::testBitwiseOperators` into 512 raw/model cases across conjunctions, negation, column comparisons, grouped HAVING, bound/expression operands, signed boundaries and shifts. It compares native SQL, bindings and rows, and records 16 native null-operand rejection cases with unchanged query SQL.

### Before-query callbacks

`BeforeQuery(Action<SqliteQueryBuilder>)` registers a mutation on raw or model queries. Callbacks receive the raw builder and run in registration order before SQL compilation or execution. `ApplyBeforeQueryCallbacks()` applies them explicitly; `BeforeQueryCallbacks` exposes a read-only view of the pending queue.

Successful application clears the queue, including callbacks registered during application. A callback exception retains the queue for retry; mutations already made remain. Clones copy pending callbacks into independent queues. Count and pagination counts apply callbacks to a clone, leaving the original pending; cursors wait until enumeration. Empty inserts do not consume callbacks. Source snapshots retain their existing independent-copy behavior.

As a .NET safeguard, recursively compiling or executing the same builder from its callback throws `InvalidOperationException`. A callback may execute a different builder. Callbacks and builders are not thread-safe.

The `before-query` fixture translates Laravel's pinned `testPreserveAddsClosureToArray`, `testApplyPreserveCleansArray` and `testPreservedAreAppliedBy*` lifecycle cases into native SQLite scenarios for compilation, reads, deferred cursors, cloning, aggregates and writes. SQLite truncate is covered by its own native fixture.

### SQLite truncate

`SqliteQueryBuilder.Truncate(connection, transaction)` and `ModelQuery<T>.Truncate()` delete every row and reset the table's identity sequence. They ignore filters, ordering and limits. Model truncate bypasses scopes, soft deletes and deletion events. Before-query callbacks run first and may replace the source.

SQLite executes two statements: delete the target's entry from `sqlite_sequence`, then delete its rows. Schema-qualified references target that schema's sequence. Pass a transaction to make both operations transactional; no implicit transaction is added. As in Laravel, a database without `sqlite_sequence` raises a SQLite error before row deletion. The API rejects tableless, aliased, derived and three-part sources before sending statements.

The `sqlite-truncate` fixture translates the pinned truncate, prefix/schema and before-query tests into 48 native raw/model scenarios, comparing statement order, bindings, identity reset, ignored filters and rollback. Existing .NET table prefixes are supplied through explicit physical table names.

### Raw SQL inspection

`ToRawSql()` on raw/model builders embeds escaped binding literals for inspection without opening a connection or executing SQL. Model scopes and before-query callbacks apply as they do for compilation. Normal execution continues to use bound parameters.

Named placeholders inside quoted literals, identifiers and comments remain unchanged. Strings use SQLite single-quote escaping; nulls, booleans and numeric values use invariant literals. Dates use Laravel's second-precision format. .NET decimals, date-only/time-only values and GUIDs use quoted invariant strings; enums use their underlying integers. Byte arrays use SQLite hexadecimal blob literals, validated against the native connection's explicit binary escape API. The pinned PHP query renderer cannot render resource bindings itself, so byte arrays are a .NET extension. Null-containing strings, invalid Unicode, non-finite numbers and unsupported objects are rejected.

The `raw-sql` fixture expands pinned `DatabaseQueryBuilderTest::testToRawSql` into 132 native raw/model scenarios across projections, source snapshots, HAVING, unions and callbacks. Additional tests cover named tokens, comments, repeated references, closed connections, model scopes and .NET binding types.

### Mixed multi-column predicates

`WhereAll`, `WhereAny`, `WhereNone` and their `Or` variants accept `IEnumerable<object>` containing column names, `ISqlExpression`, `ISqlConditionExpression` and scalar `Action<SqliteQueryBuilder>` callbacks. For example, `WhereAny(new object[] { "score", new SqlExpression("coalesce(bonus, 0)") }, 2)` compares both operands with 2. Model overloads are generated from the checked forwarding metadata.

All combines comparisons with AND, Any with OR, and None negates the OR group. Empty lists add no predicate. Condition expressions ignore the comparison and value. With a comparison, callback operands build scalar subqueries; the existing callback-only overloads continue to build nested condition groups. Expressions are captured and the complete list validated before callbacks run or query bindings change.

The `mixed-column-predicates` fixture expands the pinned Laravel All/Any/None and Or tests into 240 raw/model cases comparing native rendered SQL and selected IDs for expressions, mixed names, scalar callbacks, boolean conditions, nulls and empty lists.

### Expression columns in row tuples

`WhereRowValues` and `OrWhereRowValues` accept `IEnumerable<object>` with string columns and `ISqlExpression` operands, alongside the existing string-list overloads. For example, `WhereRowValues(new object[] { "score", new SqlExpression("coalesce(bonus, 0)") }, "<", new object?[] { 2, 2 })` compares the two-field tuple. Raw and model builders support the same overloads.

Values may also contain trusted expression contracts. Both lists are enumerated once, expressions captured, and arity/operator validation completed before binding values. The `row-value-expressions` fixture expands pinned row-value and validation tests into 216 raw/model scenarios with mixed operands, expression values, nulls, conjunctions and six comparison operators, checking native rendered SQL, bindings and row IDs.

### Expression columns in membership predicates

`WhereIn`, `WhereNotIn`, `OrWhereIn`, `OrWhereNotIn` and all four integer-raw variants accept `ISqlExpression` columns on raw and model queries. Membership supports list values, raw query sources and scalar query callbacks; model builders also accept scoped model sources. Raw builders use `modelQuery.ToBase()` for model sources, as with string columns.

Expression columns and list expression values are captured at configuration. Invalid column expressions are rejected before source callbacks run; invalid list expressions are rejected before importing bindings. Boolean expression contracts are ordinary SQL operands here. Empty lists preserve Laravel's constant true/false predicates.

The `expression-membership` fixture expands pinned ordinary, raw, empty, integer and subquery membership tests into 144 native raw/model scenarios, comparing rendered SQL and selected IDs across conjunctions, negation, expressions, nulls and source forms.

### Direct model aggregates and expression operands

Model queries expose `Count(column)`, `Sum`, `Average`/`Avg`, `Min` and `Max` with string or `ISqlExpression` operands. Raw builders gain matching expression overloads and the `Avg` alias. Model scopes and transactions apply. Counts return `long`, sums return the provider value or zero, averages return nullable `double`, and min/max return nullable provider values.

Aggregate execution preserves query projections and applies pending before-query callbacks to independent clones. Expression operands also work with distinct queries, grouped HAVING and unions. The `direct-aggregates` fixture expands pinned aggregate, reset, HAVING and union tests into 252 native raw/model cases, comparing executed SQL, bindings, numeric/null results and callback lifecycle. Additional tests verify model scopes and projection preservation.

### Negated expression and scalar comparisons

`WhereNot` and `OrWhereNot` now accept expression operands, raw scalar query builders and scalar query callbacks, with equality shorthand or an explicit comparison. Model queries also accept scoped model sources. `ISqlConditionExpression` can be supplied alone; it ignores comparison/value arguments when present, matching ordinary condition dispatch.

The existing string, array and nested predicate callback overloads retain their behavior. A callback without a comparison/value creates a nested predicate group; a callback with a comparison/value creates a scalar subquery. The `negated-expressions` fixture expands the pinned basic/nested WhereNot and expression tests into 160 raw/model cases, comparing native rendered SQL and row IDs across conditions, scalar sources, expression values, nulls and conjunctions.

### Pattern predicates with expression columns

`WhereLike`, `WhereNotLike`, `OrWhereLike` and `OrWhereNotLike` accept `ISqlExpression` columns on raw and model builders. Expression text is captured when configured. Case-insensitive matching uses SQLite LIKE; case-sensitive matching uses the existing Laravel GLOB conversion, escaping literal `*`/`?` and converting `%`/`_` wildcards. Boolean condition contracts remain ordinary operands for these methods.

The `expression-patterns` fixture expands pinned `testWhereLikeClauseSqlite` into 384 raw/model cases, comparing native rendered SQL, bindings and IDs across expression columns, nulls, Unicode, wildcard literals, conjunctions, negation and both case modes. Generated forwarding metadata checks the model APIs.

### Calendar predicates with expression columns

Date, time, day, month and year predicates accept `ISqlExpression` columns, with explicit comparisons or equality shorthand and matching `Or` variants on raw/model builders. They reuse existing normalization for scalar values, dates, times, offsets and expression values. Column expressions are captured when configured; invalid expressions do not add bindings.

The `expression-calendar` fixture expands the pinned SQLite calendar tests into 360 native raw/model scenarios across coalesced and shifted timestamps, date/time/calendar parts, null source values, value kinds and conjunctions, comparing rendered SQL, bindings and selected IDs. The model forwarding generator checks all twenty overloads.

### Join expression contracts

`SqliteJoinClause.On`/`OrOn` accept mixed string and expression operands. Join `Where`/`OrWhere`, null checks and list membership accept `ISqlExpression` columns; boolean conditions can be supplied directly. String-column comparisons and membership also inline expression values correctly instead of binding expression objects. Nested joins retain independent parameter scopes.

Join expressions are captured during configuration and share the main builder's comparison/membership validation. The `join-expressions` fixture expands pinned nested join, null and membership tests into 176 raw/model scenarios comparing native rendered SQL, bindings and joined rows for inner/left joins, mixed operands, expression values, conjunctions and nested groups.

### Join membership subqueries

Join `WhereIn`/`WhereNotIn` and their `Or` variants accept raw builders, tableless query callbacks and scoped `ModelQuery<T>` sources with string or expression columns. Query SQL and bindings are imported when the join is configured. Model sources use independent scoped base snapshots; raw source before-query callbacks run during compilation. Source SQL changes afterward do not alter the join.

The shared importer assigns join-local parameter names while preserving quoted tokens and comments, including nested/derived source bindings. The `join-subquery-membership` fixture expands pinned join membership tests into 160 native raw/model cases across inner/left joins, negation, conjunctions, nullable source values, expression columns, model scopes and derived sources. SQL comparison normalizes the existing .NET scope parentheses and unqualified soft-delete column in unjoined model subqueries; bindings and joined rows are compared directly.

### Existence conditions in joins

Join `WhereExists`, `WhereNotExists`, `OrWhereExists` and `OrWhereNotExists` accept raw builders, callbacks and scoped model sources. Correlated predicates and nested membership sources use independent join-local bindings. Source callbacks run when compiled; SQL and model scopes are captured during join configuration.

The `join-existence` fixture expands pinned basic/advanced join subquery conditions into 80 native raw/model scenarios, comparing SQL, bindings and joined rows across correlated sources, inner/left joins, negation, conjunctions, model scopes and nested membership. Scoped model SQL comparisons normalize the existing .NET scope grouping/qualification. Additional checks cover callback timing, comments, snapshots and nested binding isolation.

### Nested joined tables

Join callbacks can add inner, left, right and cross joins to their table, using column shorthand, explicit comparisons or child callbacks. `JoinWhere`, `LeftJoinWhere` and `RightJoinWhere` add value conditions. The compiler groups joined tables in parentheses, recursively, and supports ordinary or derived parent sources. Nested join expressions and existence subqueries retain the same APIs.

Bindings from nested tables precede parent ON-condition bindings regardless of registration order, matching Laravel. Child and condition groups have separate parameter namespaces. The `nested-joins` fixture expands pinned single/multiple nested joins and advanced correlated conditions into 192 native raw/model cases, comparing rendered SQL, ordered bindings and rows across join kinds, derived parents, multiple nesting levels and registration order. Additional checks cover shorthand/value/cross APIs and rejected child isolation.

### Derived tables inside nested joins

Nested `JoinSub`, `LeftJoinSub` and `RightJoinSub` support raw builders, callbacks and model sources with equality shorthand, explicit comparisons or child condition callbacks. `CrossJoinSub` supports the same source forms. Derived tables can contain unions/derived queries and their own nested joined tables.

Source bindings precede child-table and parent-condition bindings. Sources compile before condition callbacks, matching Laravel at root and nested levels. Failed condition callbacks leave imported source bindings out of the parent query. The `nested-derived-joins` fixture expands pinned derived/nested join tests into 280 native raw/model cases comparing SQL, ordered bindings and rows, and records native callback ordering at both levels. Additional checks cover all thirty overloads and rejected-source isolation.

### Raw predicates in joins and expression SQL

Join callbacks expose `WhereRaw` and `OrWhereRaw` with SQL strings or `ISqlExpression` fragments and positional values. Raw/model query builders also accept expression-backed raw SQL. These methods use the shared placeholder parser, preserving quoted text, identifiers and comments, and support nested condition groups.

Supply one value for each unnumbered placeholder. SQL fragments and expression values are captured before binding; invalid expressions or placeholder counts leave conditions and bindings unchanged. Existing .NET inline expression-value behavior is retained. The `raw-join-predicates` fixture expands pinned advanced join conditions into 384 native root/join scenarios comparing prepared SQL, bindings and rows across groups, contracts, nulls, quoted/commented placeholders and SQLite calendar extraction. Prepared SQL is used because Laravel's debug substitution treats some comment placeholders differently.
