# Cursor controls

`ConsoleCursor` sends the pinned Symfony cursor-control sequences to a caller-owned writer. Methods return the same cursor so operations can be chained.

```csharp
var cursor = new ConsoleCursor(output);
cursor.SavePosition().Hide().MoveUp().ClearLine();
try
{
    output.Write("Updated status");
}
finally
{
    cursor.RestorePosition().Show();
}
```

`MoveUp`, `MoveDown`, `MoveLeft` and `MoveRight` default to one line/column. `MoveToColumn(column)` writes the supplied column unchanged. `MoveToPosition(column, row)` adds one to the supplied row and writes the column unchanged, matching the upstream coordinate convention. Zero and negative values are emitted without clamping. Coordinate digits use invariant formatting, including under custom process cultures.

`SavePosition` / `RestorePosition`, `Hide` / `Show`, `ClearLine`, `ClearLineAfter`, `ClearOutput` and `ClearScreen` preserve the exact upstream escape sequences. Showing includes the native device-attribute sequence after the visibility sequence. These operations retain the supplied channel: a `ConsoleOutput` means stdout, while its `ErrorOutput` selects stderr. Decoration does not suppress cursor codes; verbosity filtering still applies. Callers decide whether their destination is an interactive terminal.

`GetCurrentPosition()` returns a `(Column, Row)` tuple with one-based coordinates. As upstream, Windows and redirected output use `(1, 1)`. On supported Unix terminals, .NET supplies the coordinates through `Console.GetCursorPosition`; no shell process or terminal-mode mutation is needed. Hosts can supply a lazy `positionProvider` callback for embedded terminals or deterministic tests. Merely constructing or moving a cursor does not invoke that callback.

The original Symfony `CursorTest` runs unchanged. Generated reference cases compare fluent identity and every movement/clearing sequence across decoration, all verbosity levels, console channels and signed 32-bit boundaries. CLR checks cover invariant coordinates, host lookup and non-owning streams.
