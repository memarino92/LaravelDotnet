# Encryption

`LaravelDotnet.Encryption.Encrypter` implements Laravel's AES payload format through .NET `Aes` and `AesGcm`. Supported ciphers are `aes-128-cbc`, `aes-256-cbc`, `aes-128-gcm` and `aes-256-gcm`, with case-insensitive names. The default is AES-128-CBC. Constructors take raw key bytes or a UTF-8 string; key sizes must be exactly 16 or 32 bytes for the selected mode.

```csharp
using LaravelDotnet.Encryption;
using LaravelDotnet.Support;

var key = Encrypter.GenerateKey("aes-256-gcm");
var encrypter = new Encrypter(key, "aes-256-gcm");
var payload = encrypter.EncryptString("hello");
var text = encrypter.DecryptString(payload); // "hello"

var fluent = Str.Of("hello").Encrypt(encrypter).Decrypt(encrypter);
```

`EncryptString` and `EncryptBytes` encrypt without serialization. `DecryptString` strictly decodes UTF-8; `DecryptBytes` returns arbitrary bytes. String arguments require valid UTF-16. `Encrypt(value, serialize: true)` serializes values using PHP's wire format by default. `Decrypt(payload, unserialize: true)` returns the decoded value. With unserialization disabled, valid UTF-8 returns a string and malformed UTF-8 returns a byte array. `IEncrypter` exposes the value/key contract; `IStringEncrypter` exposes the typed string/byte methods.

Every production encryption call obtains a fresh IV/nonce from `RandomNumberGenerator`. Payloads are Base64-encoded JSON with `iv`, `value`, `mac` and `tag` fields, matching Laravel. CBC uses PKCS#7 padding and HMAC-SHA256; GCM carries a 16-byte authentication tag. Encryption/decryption failures use `EncryptException` and `DecryptException`, derived from `CryptographicException`. Invalid cipher/key combinations throw `ArgumentException`. Error messages retain the upstream contract.

`PreviousKeys(keys)` validates and snapshots the whole key list before replacing it, then returns the encrypter. New encryption always uses the current key. Decryption checks current and previous keys in order. CBC validates each key's MAC and decrypts only with the first validated key; GCM tries authenticated decryption per key. `GetKey`, `GetAllKeys` and `GetPreviousKeys` return independent copies. Temporary key snapshots used during decryption are cleared afterward.

`Supported(key, cipher)` checks exact key lengths. `GenerateKey(cipher)` uses the mode's size, or 32 bytes for an unrecognized cipher, matching Laravel. `AppearsEncrypted(value)` checks the outer payload's required non-null fields. Its result describes the payload shape; successful decryption still requires the configured key and cipher.

## Execution scopes and ASP.NET Core

`Crypt.SetEncrypter(provider)` installs an `IEncrypter` for the current execution flow and returns the previous provider. `Crypt.WithEncrypter` and `WithEncrypterAsync` restore it in `finally`. Child tasks inherit the provider; changing it in a child does not replace the parent's provider. Missing configuration throws `InvalidOperationException`.

`Crypt.Encrypt`/`Decrypt` default to serialization, while fluent `Stringable.Encrypt`/`Decrypt` default to raw strings, matching Laravel's corresponding APIs. Fluent methods use the subclass factory and preserve the receiver's bytes. The explicit-encrypter overloads are useful with constructor-injected services. `Crypt` also supplies string/byte helpers, key getters and static key/payload checks.

```csharp
builder.Services.AddLaravelEncryption(new Encrypter(
    Convert.FromBase64String(builder.Configuration["Encryption:Key"]
        ?? throw new InvalidOperationException("Configure Encryption:Key.")),
    "aes-256-gcm"));

var app = builder.Build();
app.UseLaravelEncryption();
app.MapGet("/example", () => Str.Of("hello").Encrypt().Value());
```

Load the application's Base64 key from configuration or a secret store and decode it before construction. `AddLaravelEncryption` preserves existing service registrations. `UseLaravelEncryption` resolves `IEncrypter` from each request's services and restores the outer execution scope when the request completes or fails. Applications can register their own scoped `IEncrypter` implementations.

## Serialized values

The codec supports null, booleans, signed 64-bit integers, doubles, strings, byte arrays, iterable arrays, and explicit PHP object envelopes. Integer/float boundaries, negative zero, non-finite values and binary strings retain PHP wire conventions. CLR dictionaries and iterables map to PHP arrays. Deserialized arrays use `PhpArray`, whose keys are integers, UTF-8 strings or byte arrays. Numeric string keys normalize using PHP's canonical integer form; binary keys remain lossless and are copied when exposed.

`PhpObject` retains a PHP class name and its property array, including NUL-delimited private/protected names. `PhpCustomObject` retains the class name and custom serialized bytes. `PhpEnum` retains the class and case names. These are data envelopes: decoding creates containers without activating PHP or CLR classes. Class names also have raw-byte constructors/accessors. Shared scalar/array references use `PhpReference.Value`; repeated objects retain their identity. References and cycles can be serialized again.

Encoding and decoding use iterative traversal. Decoding honors PHP's 4,096-level default nesting boundary, accepts the legacy escaped-string form, and ignores trailing data after the first value. Invalid serialized syntax returns false; PHP diagnostics are captured in reference fixtures rather than emitted as CLR warnings. PHP custom serialization/magic methods and CLR object activation are represented by the explicit envelope data contracts.

## Reference verification

The `encryption` suite replays every complete original `EncrypterTest` method, including its provider rows. Additional scenarios cover all four ciphers, key generation, raw and Unicode bytes, scalar/array/object serialization, aliases/cycles, binary keys, numeric boundaries, malformed serialized data, depth limits and JSON/UTF-8 validation. The main `stringable` suite replays the complete original `testEncryptAndDecrypt`, using Laravel's hash-pinned Foundation helpers.

Only the PHP reference-export process uses deterministic test entropy. CLR reference checks supply each recorded IV through an internal test seam to compare exact payloads; public API tests independently exercise fresh production IVs, round trips and key copies. Integration checks cover explicit/ambient fluent APIs, subclass factories, asynchronous scope isolation and ASP.NET Core middleware.

Regenerate or verify with `./tools/fixtures.ps1 -Suite encryption -Php <pinned-php> [-Check]`. PHP 8.4.29, Laravel v13.45.0 sources and the installed reference package are pinned and checked. Package verification also exercises encryption through the isolated NuGet consumer. The implementation retains the [Laravel license notice](../LICENSE.laravel.md).
