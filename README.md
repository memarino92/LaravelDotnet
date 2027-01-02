# LaravelDotnet

A community port of Laravel to .NET 10. Laravel PHP supplies the reference behavior. ASP.NET Core supplies hosting, endpoint dispatch, and handler injection. Laravel Rust takes a similar approach with Axum and Tokio. [Laravel Rust announcement](https://laravel.com/blog/introducing-laravel-for-rust)

## Try a route

Install the .NET SDK pinned in [global.json](global.json) (currently 10.0.102). From a directory where you keep projects, clone the port and create an ASP.NET Core app alongside it.

```sh
git clone https://github.com/memarino92/LaravelDotnet.git
cd LaravelDotnet
dotnet new web --framework net10.0 --output ../LaravelDemo
dotnet add ../LaravelDemo/LaravelDemo.csproj reference src/LaravelDotnet/LaravelDotnet.csproj
```

Replace `../LaravelDemo/Program.cs` with the following code.

```csharp
using LaravelDotnet.Routing;

var app = WebApplication.CreateBuilder(args).Build();
app.MapLaravelGet("/posts/{post:slug}", (string post) => $"Post slug = {post}")
    .WithName("posts.show");
app.MapLaravelGet("/latest", (HttpContext context) =>
    Results.LocalRedirect(context.RouteUrl("posts.show", new { post = "first-post" }, absolute: false)));
app.Run();
```

From the repository root, start the app.

```sh
dotnet run --project ../LaravelDemo --no-launch-profile -- --urls http://127.0.0.1:5080
```

Open [the example route](http://127.0.0.1:5080/posts/first-post) to see `Post slug = first-post`. The handler receives the path value. The endpoint's `RouteUri.BindingFields` metadata records `post → slug` for model lookup. Optional parameters use `{post:slug?}` with a nullable handler parameter. GET endpoints also accept HEAD.

## Framework guides

| Guide | Coverage |
| --- | --- |
| [Console commands](docs/console-commands.md) | Signatures, structured/argv input, scoped execution and interactive choices |
| [Console application](docs/console-application.md) | Command discovery, named calls, five descriptor formats and shell completion |
| [Cursor controls](docs/console-cursor.md) | Fluent cursor movement, clearing, visibility and host position lookup |
| [Progress indicators](docs/console-progress-indicator.md) | Indeterminate animation, clock injection and section-aware redraws |
| [Console progress](docs/console-progress.md) | Progress callbacks, iterator tracking, redrawable sections and taskbar indicators |
| [Table rendering](docs/console-tables.md) | Command tables, spans, layouts, widths, styles and section appends |
| [Console output channels](docs/console-output-channels.md) | Independent stdout/stderr, sections, memory buffers and capture while writing |
| [Command isolation](docs/console-command-isolation.md) | Cache mutexes, optional isolated execution, blocked exit codes and cleanup |
| [Manual command failure](docs/console-command-failure.md) | Deliberate failure status, rendered errors, exception identity and isolation cleanup |
| [Task components](docs/console-task-components.md) | Task status rendering, runtime formatting, async callbacks and shared text mutators |
| [View messages](docs/console-view-messages.md) | Labeled messages, alerts, lists, two-column details and command component access |
| [Component questions](docs/console-component-questions.md) | Styled stream prompts, defaults, retries, choices, secrets and host input integration |
| [Terminal questions](docs/console-terminal-questions.md) | Completion editing, key replay, Unicode cursor movement, multiselect context and hidden input |
| [Console processes](docs/console-process-helper.md) | Owned argv commands, stream callbacks, diagnostic verbosity and cancellation |
| [Process-debug formatting](docs/console-debug-formatter.md) | Session borders, output/error transitions and result markup |
| [Message formatting helper](docs/console-formatter-helper.md) | Section markup, escaped aligned blocks and width-aware truncation |
| [Styled messages](docs/console-styled-messages.md) | Background and outlined blocks, headings, lists, prefixes and shared output spacing |
| [Style-guide tables](docs/console-style-tables.md) | Themed table factories, horizontal tables, definition lists and section-aware output |
| [Console trees](docs/console-trees.md) | Tree nodes, lazy children, branch styles, identity checks and style-guide rendering |
| [Error output styles](docs/console-error-style.md) | Fresh diagnostic styles, stderr selection and live output settings |
| [Style-guide progress](docs/console-style-progress.md) | Themed progress factories, retained progress control, lazy iteration and stderr routing |
| [Output wrapping](docs/console-output-wrapping.md) | Tagged column widths, Unicode clusters, URL policies, custom breaks and UTF-8 input |
| [Table cells and styles](docs/console-table-styles.md) | Cell values, span metadata, separators, alignment and table style configuration |
| [Pagination](docs/pagination.md) | Simple look-ahead pages, count-aware and cursor paginator models |
| [Database](docs/database.md) | SQLite select queries, migration history, and batch ordering |
| [Authentication and authorization](docs/auth.md) | ASP.NET Core guards, credential providers, abilities, policies, and endpoint filters |
| [Routing and model binding](https://github.com/memarino92/LaravelDotnet/blob/main/docs/routing.md) | HTTP methods, named URLs, model resolution, constraints, redirects, and fallback routes |
| [HTTP requests](https://github.com/memarino92/LaravelDotnet/blob/main/docs/http.md) | Paths, segments, full URLs, query strings, and content negotiation |
| [Uploaded-file validation](docs/file-validation.md) | Typed uploads, MIME/image/dimension/encoding and extension/size policies, defaults, application callbacks, SVG opt-in, nested file groups, and HTTP rejection |
| [Validation](https://github.com/memarino92/LaravelDotnet/blob/main/docs/validation.md) | JSON rules, wildcard fields, message bags, and HTTP 422 responses |
| [Macros and mixins](docs/macros.md) | Named extension callbacks, receiver contexts, protected mixin factories and per-host registries |
| [Tappable](docs/tappable.md) | Side effects and typed higher-order callbacks that preserve the fluent target |
| [Conditionable](docs/conditionable.md) | Conditional callbacks, resolved values and typed higher-order selection |
| [String helpers](docs/string-casing.md) | Unicode casing, naming, titles, replacement, matching and Base64 |
| [Fluent strings](docs/stringable.md) | Stringable transformations, raw bytes, JSON, offsets and extension callbacks |
| [Regex strings](docs/string-regex.md) | PCRE predicates, extraction, callback replacement and raw bytes |
| [Path and callback names](docs/string-paths.md) | Explicit Unix/Windows parsing, suffixes, drive prefixes and callback tuples |
| [HTML values](docs/string-html.md) | ASP.NET Core HTML rendering, nullable values and PHP tag removal |
| [String scanning](docs/string-scanning.md) | Typed formatted fields, byte captures, widths and numbered destinations |
| [ASCII conversion](docs/string-ascii.md) | Language-aware mappings, transliteration fallback and malformed-byte cleanup |
| [Transliteration](docs/string-transliteration.md) | Table-based and strict ICU transforms, raw fallbacks and replacement history |
| [Slug generation](docs/string-slugs.md) | Language-aware slugs, ordered dictionaries, separators and raw bytes |
| [Markdown](docs/string-markdown.md) | CommonMark/GFM HTML, nested configuration, strict text boundaries and Markdig extensions |
| [String hashing](docs/string-hashing.md) | All 60 pinned PHP digest/checksum algorithms, raw bytes and lowercase hex |
| [Fluent dumping](docs/string-dumping.md) | Ordered inspection callbacks, labels, raw values and CLR console rendering |
| [Encryption](docs/encryption.md) | Laravel AES payloads, key rotation, PHP value envelopes, fluent APIs and request scopes |
| [URI values](docs/uri-values.md) | Immutable components, nested query data and updates, identifiers, redirects, macros and fluent conversion |
| [Date values](docs/date-values.md) | Immutable date creation, PHP formats, clock scopes and pinned timezone history |
| [Interval values](docs/interval-values.md) | Calendar duration components, fractions, named units and explicit TimeSpan conversion |
| [Configuration and array helpers](https://github.com/memarino92/LaravelDotnet/blob/main/docs/configuration.md) | Typed configuration, dotted lookups, nested writes, and key selection |
| [Cache and rate limiting](https://github.com/memarino92/LaravelDotnet/blob/main/docs/cache.md) | In-memory storage, expiration, locks, cache-aside callbacks, and request throttling |
| [Synchronous queue](docs/synchronous-queue.md) | Immediate job execution, snapshots, lifecycle events, failure hooks and transaction callbacks |
| [Failover queues](docs/failover-queues.md) | Ordered submission retries, transition events, delayed bulk jobs and first-connection reads |
| [Encrypted queue commands](docs/encrypted-queue-commands.md) | Encrypted command bodies, scoped restoration, key rotation and managed sync execution |
| [Queue retry windows](docs/queue-retry-windows.md) | Relative retry deadlines, explicit overrides, queue clocks and worker expiration |
| [Null queue transport](docs/null-queue.md) | Discarded submissions, empty inspection and scoped connection configuration |
| [Queued event listeners](docs/queued-event-listeners.md) | Optional queueing, typed durable event schemas, scoped execution, failure callbacks, unique leases and debouncing |
| [Missing queued models](docs/queue-model-restoration.md) | Restoration delete/fail policy and inherited queue attributes |
| [Batch JSON](docs/batch-json.md) | Native metadata shape, callback projection, UTC timestamps and HTTP/MVC converters |
| [Named batch callbacks](docs/named-batch-callbacks.md) | Durable callback keys, scoped handler factories and PHP option storage |
| [Model lifecycle hooks](docs/model-lifecycle.md) | Boot once, initialize hydrated models and apply named global scopes |
| [Queued pivot identifiers](docs/queued-pivot-identifiers.md) | Restore composite and morph pivot identities and collections |
| [Queued model identifiers](docs/queued-model-identifiers.md) | Capture model identities and restore current database rows in queue scopes |
| [Failed-job storage](docs/failed-jobs.md) | Persist, inspect, filter and prune queue failures in SQLite, JSON files or DynamoDB |
| [Database queue](docs/database-queue.md) | Submit named handlers, reserve and release SQLite jobs, inspect states and sizes |
| [Durable command schemas](docs/durable-queue-commands.md) | Persist registered CLR commands and restore them in a fresh process |
| [Queue connections](docs/queue-connections.md) | Resolve scoped named queues, register database drivers and monitor job duration |
| [SQS queues](docs/sqs-queues.md) | AWS SDK transport, FIFO options, batch sends, overflow storage and scoped durable delivery |
| [AWS credential caching](docs/aws-credential-cache.md) | Refresh windows, primary/fallback stores, SDK credential providers and distributed-cache integration |
| [Deferred callbacks](docs/deferred-callbacks.md) | Named callbacks, scoped HTTP/job completion, filtering, nested draining and async invocation |
| [Failed-job retries](docs/failed-job-retries.md) | Failed payload requeueing, lazy keyed groups, refreshed deadlines and provider acknowledgement |
| [Failed batch retries](docs/failed-batch-retries.md) | Batch failure requeueing, command isolation and worker delivery accounting |
| [Failed-job maintenance](docs/failed-job-maintenance.md) | Forgetting, queue/retention-filtered flushing and capability-based pruning |
| [Failed-job listing](docs/failed-job-listing.md) | Safe job-name projections, queue filtering and JSON/text output |
| [Queue clearing](docs/queue-clearing.md) | Guarded, ordered clearing of configured queues with transport capabilities |
| [Queue restart signals](docs/queue-restarts.md) | Permanent cooperative restart timestamps and worker restart guards |
| [Queue monitoring](docs/queue-monitoring.md) | Transport metrics, threshold snapshots, JSON/text output and busy events |
| [Redis queue](docs/redis-queue.md) | Atomic Lua storage, durable delivery, cluster keys, blocking polls and inspection |
| [Beanstalkd queue](docs/beanstalkd-queue.md) | Stateful TCP sessions, durable jobs, delayed delivery, reservation, release and burying |
| [Batch-history pruning](docs/batch-history-pruning.md) | Finished, unfinished and cancelled metadata retention with capability-based cutoffs |
| [Queue pausing](docs/queue-pausing.md) | Individual/global signals, lifetimes, events and command-level pause/resume controls |
| [Queue worker](docs/queue-worker.md) | Poll queues, execute object/named jobs and apply retry/failure policy |
| [Queue listener](docs/queue-listener.md) | Fresh one-job worker processes, output forwarding, parent memory limits and child cleanup |
| [Queue exceptions](docs/queue-exceptions.md) | Job-specific failure factories, timeout families and typed exception subtypes |
| [Pending dispatch](docs/pending-dispatch.md) | Deterministic dispatch lifetime, uniqueness, debounce and hidden queue context |
| [Unique job locks](docs/unique-job-locks.md) | Acquire owner-aware command leases, expiry and safe release |
| [Pending chains](docs/pending-chains.md) | Build, conditionally dispatch, prepend and append chains with queue defaults |
| [Pending batches and chains](docs/pending-batches.md) | Dispatch, callback order, lifecycle events, queued delegates and nested chains |
| [Batch repositories](docs/batch-repository.md) | Durable SQLite metadata, atomic counters, transactions and pruning |
| [Batch job references](docs/batch-job-references.md) | Typed lookups, batch status, fake lifecycle and captured state |
| [Exception throttling](docs/queue-exception-throttling.md) | Failure budgets, backoff, reporting and terminal exception rules |
| [Queued job rate limits](docs/queue-rate-limits.md) | Named policies, multiple windows, retry delays and captured settings |
| [Named rate-limit policies](docs/named-rate-limits.md) | Enum policy names, limit definitions, duplicate windows and macros |
| [Prevent overlapping jobs](docs/queue-overlap-middleware.md) | Runtime cache leases, contention delays, shared keys and async cleanup |
| [Queue control middleware](docs/queue-control-middleware.md) | Conditional skip/release and exception-filtered manual failure |
| [Queued job middleware](docs/queued-job-middleware.md) | Ordered async stages, mapped job context and unique-lock release timing |
| [Queueable options](docs/queueable-options.md) | Chain defaults, message groups, deduplicators and middleware options |
| [Job interactions](docs/queue-interactions.md) | Release backoff, manual failures and fake interaction assertions |
| [Queue routing](docs/queue-routing.md) | Type defaults, bulk registration, forwarding and enum-valued options |
| [Command bus](docs/command-bus.md) | DI command handlers, middleware, queue routing, delays and bulk dispatch |
| [Events and pipelines](https://github.com/memarino92/LaravelDotnet/blob/main/docs/events-and-pipelines.md) | Listeners, subscribers, deferred events, and middleware pipelines |

## Verify the port

From the repository root, use the SDK version in [global.json](global.json).

```powershell
./tools/setup-redis-reference.ps1 -ServerOnly -NativeWindows # Windows; omit -NativeWindows on Linux/WSL
./tools/test-port.ps1 -VerifyPackage
```

The runner performs locked restore, checks generated code, executes disjoint test partitions and owns the real standalone/cluster Redis servers and build-server cleanup. The suite also uses checked-in PHP reference data and exercises HTTP behavior through loopback Kestrel. To regenerate a dataset, advance the Laravel pin, or open and rebase merge a feature PR, follow the [contribution guide](https://github.com/memarino92/LaravelDotnet/blob/main/docs/contributing.md).

## License

Original LaravelDotnet framework code is distributed under the [MIT License](LICENSE). Code and test cases adapted from Laravel retain Taylor Otwell's [upstream MIT notice](LICENSE.laravel.md). Symfony-derived HTTP behavior, URL syntax and preferred MIME extensions carry the [Symfony MIT notice](LICENSE.symfony.md). The English inflection rules and reference cases carry the [Doctrine Project MIT notice](LICENSE.doctrine.md). Email syntax validation adapts Egulias and carries its [MIT notice](LICENSE.egulias.md). Timezone identifier metadata carries the [timelib MIT notice](LICENSE.timelib.md). Unicode casing and script metadata carries [Unicode License V3](LICENSE.unicode.md); script restriction logic retains the [ICU notice](LICENSE.icu.md).

Content detection uses BSD-licensed libmagic through Joveler.FileMagician. Its Windows binaries dynamically link LGPL-2.1-or-later libgnurx. The package includes [dependency notices](LICENSE.libmagic.md), the [LGPL text](LICENSE.libgnurx.md) and [corresponding source/build instructions](third-party/libgnurx-source.zip). The NuGet package declares `MIT AND Unicode-3.0 AND BSD-2-Clause AND BSD-3-Clause AND LGPL-2.1-or-later AND PHP-3.01 AND Zend-2.0 AND TCL AND Apache-2.0` for its combined contents. These component terms do not change the MIT license of original LaravelDotnet framework code.

AVIF metadata parsing adapts libavifinfo and retains its [BSD license and Alliance for Open Media patent notice](LICENSE.avifinfo.md) in the repository and package.

Regex splitting adapts PHP's matching loop and retains its [PHP License 3.01 notice and acknowledgment](LICENSE.php.md). This component remains under its upstream terms.

Path parsing retains the [Zend Engine notice](LICENSE.zend.md). This product includes the Zend Engine, freely available at http://www.zend.com. The Zend Engine is freely available at http://www.zend.com.

String scanning retains the [Tcl scanner license](LICENSE.tcl.md) alongside the PHP notice. The SPDX identifier is [TCL](https://spdx.org/licenses/TCL.html).

ASCII conversion retains the [portable-ascii MIT notice](LICENSE.portable-ascii.md) for its language and transliteration tables.

Strict transliteration uses pinned ICU 77.1 native dependencies with their [runtime package notices](LICENSE.icu-runtime.md).

Markdown uses [Markdig](LICENSE.markdig.md) and adaptations from [League CommonMark](LICENSE.commonmark.md). Specification test material retains separate [CC BY-SA terms](LICENSE.commonmark-spec.md) and is excluded from the framework package.

String hashing integrates System.IO.Hashing, HashLib4CSharp and Bouncy Castle with their [dependency notices](LICENSE.hashing.md).

Redis transport integrates StackExchange.Redis and RESPite with their [MIT dependency notices](LICENSE.redis-client.md).

URI values adapt League URI component conventions and retain its [MIT notices](LICENSE.uri.md).

Date and interval creation retain [Carbon's MIT notice](LICENSE.carbon.md); dates use pinned timezone transition observations from the PHP/timelib reference runtime.

Native regex validation uses PCRE.NET and PCRE2, with their BSD and sljit notices in [LICENSE.pcre.md](LICENSE.pcre.md).

ANSI color conversion retains the credited [colormath MIT notice](LICENSE.colormath.md), alongside the Symfony Console notice. Terminal wrapping retains the [wcwidth MIT notice](LICENSE.wcwidth.md) for the pinned Unicode width tables.
