using System.Buffers.Binary;

namespace LaravelDotnet.Validation;

/// <summary>Reads PNG, JPEG, GIF, BMP and WebP raster headers without decoding pixels.</summary>
public sealed class ImageHeaderDimensionsReader : IImageDimensionsReader
{
    public static ImageHeaderDimensionsReader Instance { get; } = new();
    public ImageDimensions? ReadDimensions(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        Span<byte> header = stackalloc byte[32];
        if (!Read(stream, header[..2])) return null;
        if (header[0] == 0xff && header[1] == 0xd8) return Jpeg(stream);
        var count = 2;
        while (count < header.Length)
        {
            var read = stream.Read(header[count..]);
            if (read == 0) break;
            count += read;
        }
        var bytes = header[..count];
        if (count >= 25 && bytes[0] == 0x89 && bytes[1..8].SequenceEqual("PNG\r\n\x1a\n"u8))
            return new(U32(bytes[16..]), U32(bytes[20..]));
        if (count >= 11 && bytes[..3].SequenceEqual("GIF"u8))
            return new(U16(bytes[6..]), U16(bytes[8..]));
        if (count >= 26 && bytes[..2].SequenceEqual("BM"u8))
        {
            var size = BinaryPrimitives.ReadUInt32LittleEndian(bytes[14..]);
            if (size == 12) return new(U16(bytes[18..]), U16(bytes[20..]));
            if (size >= 40 && count >= 30) return new(BinaryPrimitives.ReadInt32LittleEndian(bytes[18..]), Math.Abs((long)BinaryPrimitives.ReadInt32LittleEndian(bytes[22..])));
        }
        if (count >= 30 && bytes[..4].SequenceEqual("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8))
        {
            if (bytes[12..16].SequenceEqual("VP8X"u8) && count >= 30)
                return new(1 + U24(bytes[24..]), 1 + U24(bytes[27..]));
            if (bytes[12..16].SequenceEqual("VP8L"u8) && bytes[20] == 0x2f)
                return new(1 + (bytes[21] | (bytes[22] & 0x3f) << 8), 1 + ((bytes[22] >> 6) | bytes[23] << 2 | (bytes[24] & 0xf) << 10));
            if (bytes[12..16].SequenceEqual("VP8 "u8) && count >= 30 && bytes[23..26].SequenceEqual(new byte[] { 0x9d, 0x01, 0x2a }))
                return new(U16(bytes[26..]) & 0x3fff, U16(bytes[28..]) & 0x3fff);
        }
        return null;
    }
    private static ImageDimensions? Jpeg(Stream stream)
    {
        Span<byte> data = stackalloc byte[5];
        while (true)
        {
            var prefix = stream.ReadByte();
            if (prefix != 0xff) return null;
            int marker;
            do { marker = stream.ReadByte(); } while (marker == 0xff);
            if (marker < 0 || marker is 0xda or 0xd9) return null;
            if (marker is 0x01 or >= 0xd0 and <= 0xd8) continue;
            if (marker is >= 0xc0 and <= 0xcf && marker is not (0xc4 or 0xc8 or 0xcc))
            {
                // PHP retains a recognized frame even when a truncated component reads as zero.
                _ = stream.ReadByte(); _ = stream.ReadByte(); _ = stream.ReadByte();
                return Frame(stream);
            }
            if (!Read(stream, data[..2])) return null;
            var length = BinaryPrimitives.ReadUInt16BigEndian(data) - 2;
            if (length < 0) return null;
            if (!Skip(stream, length)) return null;
        }
    }
    private static ImageDimensions Frame(Stream stream)
    {
        static long Component(Stream stream)
        {
            var high = stream.ReadByte(); var low = stream.ReadByte();
            return high < 0 || low < 0 ? 0 : high << 8 | low;
        }
        var height = Component(stream);
        return new(Component(stream), height);
    }
    private static bool Skip(Stream stream, int length)
    {
        Span<byte> buffer = stackalloc byte[512];
        while (length > 0)
        {
            var count = Math.Min(buffer.Length, length);
            if (!Read(stream, buffer[..count])) return false;
            length -= count;
        }
        return true;
    }
    private static bool Read(Stream stream, Span<byte> destination)
    {
        var count = 0;
        while (count < destination.Length)
        {
            var read = stream.Read(destination[count..]);
            if (read == 0) return false;
            count += read;
        }
        return true;
    }
    private static long U32(ReadOnlySpan<byte> value) => BinaryPrimitives.ReadUInt32BigEndian(value);
    private static long U16(ReadOnlySpan<byte> value) => BinaryPrimitives.ReadUInt16LittleEndian(value);
    private static long U24(ReadOnlySpan<byte> value) => value[0] | value[1] << 8 | value[2] << 16;
}
