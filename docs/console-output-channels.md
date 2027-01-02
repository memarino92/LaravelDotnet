# Console output channels and buffers

`ConsoleOutput` provides standard and error channels over caller-owned writers. Omitting the writers uses `Console.Out` and `Console.Error`; decoration is detected independently for those terminal streams. Supplied writers default to undecorated output unless decoration is specified explicitly.

```csharp
using var output = new ConsoleOutput(stdout, stderr, decorated: true);
output.WriteLine("<info>Ready</info>");
output.ErrorOutput.WriteLine("<error>Could not connect</error>");
var section = output.Section();
section.WriteLine("Working");
```

Construction gives stderr its own formatter. When a formatter is supplied, stdout retains that exact instance and stderr receives a clone. Changing stderr decoration initially leaves stdout decoration unchanged. Assigning `Formatter` afterward shares the supplied formatter between both current channels, matching the upstream setter contract. Changes to `Decorated` and `Verbosity` propagate to the current error channel. Replacing `ErrorOutput` retains the replacement's existing settings until the next setter call.

`Section()` creates sections sharing the standard stream and redraw group. Sections capture the current standard-channel verbosity and formatter when created; replacing the root formatter or verbosity does not retroactively reconfigure existing sections. The normal/raw/plain output modes and async writer methods remain available on both channels.

`BufferedOutput` writes only to an in-memory buffer. `Fetch()` returns the rendered text and clears the buffer; a second fetch returns an empty string. Visibility filtering happens before capture, so hidden messages are absent, while raw messages retain their markup.

```csharp
using var buffer = new BufferedOutput();
buffer.WriteLine("<info>Captured</info>");
var text = buffer.Fetch();
```

`BufferedConsoleOutput` captures standard output while continuing to write it to stdout. `Fetch()` clears only that capture, leaving the external writer untouched. Error-channel messages and section writes bypass the capture, as in Laravel's buffered console output. Nested `OutputStyle` instances and async writes participate in capture. Cancellation checked before a write leaves the capture unchanged.

Both buffers implement `IConsoleOutputBuffer`. Passing either to `ConsoleApplication.CallAsync` makes `ConsoleApplication.Output()` fetch and clear that buffer, including text written to it after the command returns. Custom writer buffers can implement the same interface. An ordinary `OutputStyle` over an external stream remains unbuffered.

All external writers remain caller-owned, including replaced error channels. Discarding stdout with `TextWriter.Null` still permits capture and stderr output. Capture occurs before forwarding, so an external write failure leaves the attempted rendered text available to `Fetch()`. .NET's console and writer APIs handle stream encoding; PHP-specific descriptor opening and OS400 stream fallback are not applicable to the .NET host.

The reference is Laravel 13.45.0 with Symfony Console 8.2.3. All five original `ConsoleOutputTest` methods execute unchanged through `tools/test-native-framework.ps1 -Suite console-output-channels` (ten assertions). The deterministic `console-output-channels` fixture contains 48 channel/state/capture programs, 24 in-memory buffer programs and three real application calls, checked against hash-pinned production sources. The 81 CLR tests also check formatter identity, async cancellation, failed writes and writer ownership; the fresh NuGet consumer exercises both channels, section creation, capture reset and application buffer fetching.

For fresh diagnostic message spacing over stderr or the current output, see [error output styles](console-error-style.md).

See [cursor controls](console-cursor.md) for explicit movement, visibility and clearing sequences over a selected channel.
