# Path names and callback parsing

`Stringable.Basename`, `Dirname` and `ClassBasename` return new facades through the subclass factory. They parse names without accessing the filesystem, resolving dot segments or normalizing separator runs inside the returned path.

```csharp
using LaravelDotnet.Support;

var name = Str.Of("/framework/src/Str.php").Basename(".php"); // Str
var parent = Str.Of("/framework/tests/Support").Dirname(2); // /framework
var type = Str.Of("Vendor\\Package\\Thing").ClassBasename(); // Thing
var callback = Str.Of("Class@method").ParseCallback(); // (Class, method)
```

`StringPathStyle.Native` uses the host's Windows or Unix conventions. Pass `Unix` or `Windows` to make the result independent of the host. Unix treats only slash as a separator. Windows also recognizes backslashes and PHP's drive-prefix rules. These differ from `System.IO.Path`, including drive-only and relative-drive results.

`Basename` removes trailing separators and returns the last component. A suffix is removed only when it matches the ending exactly and is shorter than the component; a suffix equal to the whole name leaves it intact. Matching is byte-sensitive. The span overload accepts arbitrary suffix bytes. `ClassBasename` first converts PHP namespace backslashes to slashes, then applies basename parsing. It operates on PHP-qualified name text rather than CLR type metadata.

`Dirname` requires a positive `long` level count. Each iteration removes a filename component and the preceding separator run. It stops when the result no longer shrinks, matching PHP even for very large level counts. Empty paths remain empty. Roots retain the style's root separator, and relative names without a parent become a dot. Windows drive-only names retain their prefix; a relative drive path such as `C:foo` becomes `C:.`. Extended Windows path prefixes are removed when PHP removes them.

The facade retains raw bytes. Unix dirname and both basename styles parse bytes directly in PHP's ASCII-compatible locale behavior. Windows dirname follows the pinned UTF-8 runtime and its Windows-1252 fallback when input is malformed; its drive-letter classification is embedded reference metadata, including BMP characters recognized by that runtime. Some PHP drive-prefix operations can retain partial byte sequences. `ToBytes` preserves such outputs, while text conversion remains strict UTF-8.

## Callback tuples

`ParseCallback(defaultMethod)` returns a named tuple `(Target, Method)` using the shared `Str.ParseCallback` implementation. Ordinary names split at the first `@`. Anonymous-class names containing `@anonymous` followed by a null byte retain their marker; when another separator exists, the last `@` separates the method. A missing method uses the optional default, which can be null or empty.

`ParseCallbackUtf8()` returns byte arrays with a nullable method. The span overload supplies a raw default method and distinguishes an explicitly empty default from no default. These results are independent copies. The text API requires valid UTF-8.

## Reference generation

The facade fixture replays all four original Laravel methods. `stringable-paths` compares both path styles across separators, suffixes, roots, drive forms, levels, null bytes and every possible leading byte. It also records callback tuples, including anonymous-class and malformed-byte examples. Windows expectations come from the pinned Windows PHP runtime. Unix expectations execute the unmodified pinned C basename/dirname routines compiled to WebAssembly; Node supplies inputs and reads outputs. The harness selects PHP's ASCII-compatible basename branch and Unix separator macros.

`windows-path-letters` exports the runtime's BMP drive-letter ranges and byte fallback observations. Tests check the complete BMP classification and all fallback bytes through the public facade. This metadata is embedded in the package so explicit Windows style works on other operating systems.

Regeneration requires 64-bit Windows PHP 8.4.29 in UTF-8 mode, Composer reference dependencies, LLVM clang with its WebAssembly linker, and Node.js on PATH:

```powershell
./tools/fixtures.ps1 -Suite windows-path-letters [-Check]
./tools/fixtures.ps1 -Suite stringable-paths [-Check]
./tools/fixtures.ps1 -Suite stringable [-Check]
```

The manual verification workflow uses a Windows runner for these native observations; automatic CI remains disabled. Checked-in tests exercise both styles independently of their host.

The path adaptations retain the [PHP notice](../LICENSE.php.md) and [Zend Engine notice](../LICENSE.zend.md). This product includes the Zend Engine, freely available at http://www.zend.com. The Zend Engine is freely available at http://www.zend.com.
