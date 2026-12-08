# Database migrations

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
