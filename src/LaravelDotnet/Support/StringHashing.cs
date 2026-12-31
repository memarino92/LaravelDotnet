using System.Text;
using System.Buffers.Binary;
using HashLib4CSharp.Base;
using HashLib4CSharp.Checksum;
using HashLib4CSharp.Interfaces;
using System.IO.Hashing;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Crypto.Engines;

namespace LaravelDotnet.Support;

internal static class StringHashing
{
    private static readonly Dictionary<string, Func<IHash>> Factories = new(StringComparer.OrdinalIgnoreCase)
    {
        ["md2"] = HashFactory.Crypto.CreateMD2,
        ["md4"] = HashFactory.Crypto.CreateMD4,
        ["md5"] = HashFactory.Crypto.CreateMD5,
        ["sha1"] = HashFactory.Crypto.CreateSHA1,
        ["sha224"] = HashFactory.Crypto.CreateSHA2_224,
        ["sha256"] = HashFactory.Crypto.CreateSHA2_256,
        ["sha384"] = HashFactory.Crypto.CreateSHA2_384,
        ["sha512/224"] = HashFactory.Crypto.CreateSHA2_512_224,
        ["sha512/256"] = HashFactory.Crypto.CreateSHA2_512_256,
        ["sha512"] = HashFactory.Crypto.CreateSHA2_512,
        ["whirlpool"] = HashFactory.Crypto.CreateWhirlPool,
        ["snefru"] = HashFactory.Crypto.CreateSnefru_8_256,
        ["snefru256"] = HashFactory.Crypto.CreateSnefru_8_256,
        ["gost"] = HashFactory.Crypto.CreateGost,
        ["adler32"] = HashFactory.Checksum.CreateAdler32,
        ["crc32b"] = HashFactory.Checksum.CRC.CreateCrc32PKZip,
        ["crc32c"] = HashFactory.Checksum.CRC.CreateCrc32Castagnoli,
        ["fnv1a32"] = HashFactory.Hash32.CreateFNV1a,
        ["fnv1a64"] = HashFactory.Hash64.CreateFV1a64,
        ["joaat"] = HashFactory.Hash32.CreateOneAtTime,
        ["murmur3a"] = HashFactory.Hash32.CreateMurmurHash3_x86_32,
        ["murmur3c"] = HashFactory.Hash128.CreateMurmurHash3_x86_128,
        ["murmur3f"] = HashFactory.Hash128.CreateMurmurHash3_x64_128,
        ["sha3-224"] = HashFactory.Crypto.CreateSHA3_224,
        ["sha3-256"] = HashFactory.Crypto.CreateSHA3_256,
        ["sha3-384"] = HashFactory.Crypto.CreateSHA3_384,
        ["sha3-512"] = HashFactory.Crypto.CreateSHA3_512,
        ["ripemd128"] = HashFactory.Crypto.CreateRIPEMD128,
        ["ripemd160"] = HashFactory.Crypto.CreateRIPEMD160,
        ["ripemd256"] = HashFactory.Crypto.CreateRIPEMD256,
        ["ripemd320"] = HashFactory.Crypto.CreateRIPEMD320,
        ["tiger128,3"] = HashFactory.Crypto.CreateTiger_3_128,
        ["tiger160,3"] = HashFactory.Crypto.CreateTiger_3_160,
        ["tiger192,3"] = HashFactory.Crypto.CreateTiger_3_192,
        ["tiger128,4"] = HashFactory.Crypto.CreateTiger_4_128,
        ["tiger160,4"] = HashFactory.Crypto.CreateTiger_4_160,
        ["tiger192,4"] = HashFactory.Crypto.CreateTiger_4_192,
        ["haval128,3"] = HashFactory.Crypto.CreateHaval_3_128,
        ["haval160,3"] = HashFactory.Crypto.CreateHaval_3_160,
        ["haval192,3"] = HashFactory.Crypto.CreateHaval_3_192,
        ["haval224,3"] = HashFactory.Crypto.CreateHaval_3_224,
        ["haval256,3"] = HashFactory.Crypto.CreateHaval_3_256,
        ["haval128,4"] = HashFactory.Crypto.CreateHaval_4_128,
        ["haval160,4"] = HashFactory.Crypto.CreateHaval_4_160,
        ["haval192,4"] = HashFactory.Crypto.CreateHaval_4_192,
        ["haval224,4"] = HashFactory.Crypto.CreateHaval_4_224,
        ["haval256,4"] = HashFactory.Crypto.CreateHaval_4_256,
        ["haval128,5"] = HashFactory.Crypto.CreateHaval_5_128,
        ["haval160,5"] = HashFactory.Crypto.CreateHaval_5_160,
        ["haval192,5"] = HashFactory.Crypto.CreateHaval_5_192,
        ["haval224,5"] = HashFactory.Crypto.CreateHaval_5_224,
        ["haval256,5"] = HashFactory.Crypto.CreateHaval_5_256,
        ["crc32"] = () => HashFactory.Checksum.CRC.CreateCRC(CRCModel.CRC32_BZIP2),
    };
    internal static byte[] Digest(ReadOnlySpan<byte> input, string algorithm)
    {
        ArgumentNullException.ThrowIfNull(algorithm);
        var name = algorithm.ToLowerInvariant();
        byte[] bytes;
        if (name is "fnv132" or "fnv164")
        {
            // PHP uses FNV-1's offset basis; HashLib's CreateFNV starts at zero (FNV-0).
            bytes = new byte[name == "fnv132" ? 4 : 8];
            unchecked
            {
                if (bytes.Length == 4)
                {
                    uint hash = 2166136261;
                    foreach (var value in input) hash = hash * 16777619 ^ value;
                    BinaryPrimitives.WriteUInt32BigEndian(bytes, hash);
                }
                else
                {
                    ulong hash = 14695981039346656037;
                    foreach (var value in input) hash = hash * 1099511628211 ^ value;
                    BinaryPrimitives.WriteUInt64BigEndian(bytes, hash);
                }
            }
        }
        else if (name == "xxh32") bytes = XxHash32.Hash(input);
        else if (name == "xxh64") bytes = XxHash64.Hash(input);
        else if (name == "xxh3") bytes = XxHash3.Hash(input);
        else if (name == "xxh128") bytes = XxHash128.Hash(input);
        else if (name == "gost-crypto")
        {
            var digest = new Gost3411Digest(Gost28147Engine.GetSBox("D-A"));
            digest.BlockUpdate(input);
            bytes = new byte[digest.GetDigestSize()]; digest.DoFinal(bytes, 0);
        }
        else if (Factories.TryGetValue(name, out var factory)) bytes = factory().ComputeBytes(input.ToArray()).GetBytes();
        else throw new ArgumentException("Unknown hashing algorithm.", nameof(algorithm));
        if (name == "crc32") Array.Reverse(bytes);
        return Encoding.ASCII.GetBytes(Convert.ToHexStringLower(bytes));
    }
}
