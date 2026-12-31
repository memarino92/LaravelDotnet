# String hashing

`Stringable.Hash(string algorithm)` computes a digest of the receiver's bytes and returns its lowercase hexadecimal representation in a new Stringable. The original value remains unchanged, and derived facades retain their subclass factory.

```csharp
Str.Of("foo").Hash("xxh3").Value();
Str.Of("foobarbaz").Hash("sha256").Value();
new Stringable(new byte[] { 0xff, 0, 0x80 }.AsSpan()).Hash("sha256").Value();
```

All 60 algorithms exposed by the pinned PHP 8.4.29 runtime are supported. Names are case insensitive; unknown names, whitespace-padded names and embedded NULs throw `ArgumentException`. A null CLR algorithm throws `ArgumentNullException`. Hashing reads raw bytes, including malformed UTF-8, without decoding or normalization. There is no default algorithm.

| Family | Names |
| --- | --- |
| MD | `md2`, `md4`, `md5` |
| SHA | `sha1`, `sha224`, `sha256`, `sha384`, `sha512/224`, `sha512/256`, `sha512`, `sha3-224`, `sha3-256`, `sha3-384`, `sha3-512` |
| RIPEMD | `ripemd128`, `ripemd160`, `ripemd256`, `ripemd320` |
| Other digests | `whirlpool`, `snefru`, `snefru256`, `gost`, `gost-crypto` |
| Tiger | `tiger128,3`, `tiger160,3`, `tiger192,3`, `tiger128,4`, `tiger160,4`, `tiger192,4` |
| HAVAL | `haval128,3` through `haval256,5`, with 128/160/192/224/256 bits and 3/4/5 passes |
| Checksums | `adler32`, `crc32`, `crc32b`, `crc32c` |
| Other hashes | `fnv132`, `fnv1a32`, `fnv164`, `fnv1a64`, `joaat`, `murmur3a`, `murmur3c`, `murmur3f`, `xxh32`, `xxh64`, `xxh3`, `xxh128` |

The implementation integrates pinned System.IO.Hashing 10.0.15, HashLib4CSharp 1.5.0 and BouncyCastle.Cryptography 2.7.0. Each call owns its digest state. The adapter selects PHP's GOST parameter sets and CRC byte order; FNV-1 uses the standard offset basis because HashLib's `CreateFNV` factories implement the zero-basis variant. No external PHP process is needed at application runtime.

The `string-hashing` fixture contains 2,769 observations from the actual Laravel facade, including the complete original `testHash`, all 60 algorithm names and uppercase variants, empty/raw/malformed-byte input, block and xxHash length boundaries, and invalid names. The main `stringable` suite also replays the complete original method. CLR tests check immutability, independent copies, subclass factories, null arguments and concurrent calls.

Regenerate or verify with `./tools/fixtures.ps1 -Suite string-hashing -Php <pinned-php> [-Check]`. The exporter verifies the installed Stringable source hash and PHP version. Package locks pin all dependencies; [hashing notices](../LICENSE.hashing.md) retain their licenses and provenance.
