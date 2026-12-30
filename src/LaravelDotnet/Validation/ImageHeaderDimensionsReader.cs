using System.Buffers.Binary;

namespace LaravelDotnet.Validation;

/// <summary>Reads raster headers, including JPEG 2000, IFF, WBMP and XBM, without decoding pixels.</summary>
public sealed partial class ImageHeaderDimensionsReader : IImageDimensionsReader
{
    public static ImageHeaderDimensionsReader Instance { get; } = new();
    public ImageDimensions? ReadDimensions(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        Span<byte> header = stackalloc byte[32];
        if (!Read(stream, header[..2])) return null;
        if (!Read(stream, header[2..4])) return null;
        if (header[..3].SequenceEqual("FWS"u8)) return Flash(stream, compressed: false);
        if (header[..3].SequenceEqual("CWS"u8)) return Flash(stream, compressed: true);
        if (header[..3].SequenceEqual(new byte[] { 0xff, 0xd8, 0xff }))
        {
            using var markers = new HeaderReplayStream(header[2..4].ToArray(), stream);
            markers.StopRecording(); return Jpeg(markers);
        }
        if (header[..4].SequenceEqual("II*\0"u8)) return Tiff(stream, bigEndian: false);
        if (header[..4].SequenceEqual("MM\0*"u8)) return Tiff(stream, bigEndian: true);
        if (header[..4].SequenceEqual(new byte[] { 0, 0, 1, 0 })) return Icon(stream);
        if (header[..4].SequenceEqual("FORM"u8)) return Iff(stream);
        if (header[..3].SequenceEqual(new byte[] { 0xff, 0x4f, 0xff })) return header[3] == 0x51 ? Jpeg2000(stream) : null;
        var count = 4;
        while (count < header.Length)
        {
            var read = stream.Read(header[count..]);
            if (read == 0) break;
            count += read;
        }
        var bytes = header[..count];
        if (bytes[..3].SequenceEqual("8BP"u8)) return count >= 22 ? new(U32(bytes[18..]), U32(bytes[14..])) : null;
        if (bytes[0] == 0x89 && bytes[1..3].SequenceEqual("PN"u8))
            return count >= 25 && bytes[1..8].SequenceEqual("PNG\r\n\x1a\n"u8) ? new(U32(bytes[16..]), U32(bytes[20..])) : null;
        if (count >= 11 && bytes[..3].SequenceEqual("GIF"u8))
            return new(U16(bytes[6..]), U16(bytes[8..]));
        if (bytes[..2].SequenceEqual("BM"u8))
        {
            if (count < 30) return null;
            var size = BinaryPrimitives.ReadUInt32LittleEndian(bytes[14..]);
            if (size == 12) return new(U16(bytes[18..]), U16(bytes[20..]));
            if (size > 12 && (size <= 64 || size is 108 or 124)) return new(BinaryPrimitives.ReadUInt32LittleEndian(bytes[18..]), Math.Abs((long)BinaryPrimitives.ReadInt32LittleEndian(bytes[22..])));
            return null;
        }
        if (bytes[..3].SequenceEqual("RIF"u8))
        {
            if (count < 30 || !bytes[8..12].SequenceEqual("WEBP"u8)) return null;
            if (bytes[12..16].SequenceEqual("VP8X"u8) && count >= 30)
                return new(1 + U24(bytes[24..]), 1 + U24(bytes[27..]));
            if (bytes[12..16].SequenceEqual("VP8L"u8))
                return new(1 + (bytes[21] | (bytes[22] & 0x3f) << 8), 1 + ((bytes[22] >> 6) | bytes[23] << 2 | (bytes[24] & 0xf) << 10));
            if (bytes[12..16].SequenceEqual("VP8 "u8))
                return new(U16(bytes[26..]) & 0x3fff, U16(bytes[28..]) & 0x3fff);
            return null;
        }
        using var replay = new HeaderReplayStream(bytes.ToArray(), stream);
        if (count >= 12 && bytes[..12].SequenceEqual(new byte[] { 0, 0, 0, 12, 0x6a, 0x50, 0x20, 0x20, 13, 10, 0x87, 10 }))
        { replay.StopRecording(); if (!Skip(replay, 12)) return null; return Jp2(replay); }
        var avif = new AvifParser(replay);
        if (avif.Identify()) { replay.StopRecording(); return avif.Dimensions(); }
        replay.Replay(recordTail: true);
        var wireless = Wbmp(replay);
        if (wireless is not null || count < 12) return wireless;
        replay.Replay();
        return Xbm(replay);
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
    private static ImageDimensions? Icon(Stream stream)
    {
        Span<byte> entry = stackalloc byte[16];
        if (!Read(stream, entry[..2])) return null;
        var count = BinaryPrimitives.ReadUInt16LittleEndian(entry);
        if (count is 0 or > 255) return null;
        long width = 0, height = 0;
        var bestDepth = 0;
        for (var index = 0; index < count && Read(stream, entry); index++)
        {
            var depth = BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]);
            if (depth < bestDepth) continue;
            bestDepth = depth; width = entry[0]; height = entry[1];
        }
        return new(width == 0 ? 256 : width, height == 0 ? 256 : height);
    }
    private static ImageDimensions? Tiff(Stream stream, bool bigEndian)
    {
        Span<byte> buffer = stackalloc byte[12];
        if (!Read(stream, buffer[..4])) return null;
        var offset = Word32(buffer, bigEndian);
        if (offset < 8 || !Skip(stream, offset - 8)) return null;
        if (!Read(stream, buffer[..2])) return null;
        var count = Word16(buffer, bigEndian);
        long width = 0, height = 0;
        for (var index = 0; index < count; index++)
        {
            if (!Read(stream, buffer)) return null;
            var tag = Word16(buffer, bigEndian);
            var type = Word16(buffer[2..], bigEndian);
            long? value = type switch
            {
                1 or 6 => buffer[8],
                3 => Word16(buffer[8..], bigEndian),
                8 => unchecked((uint)(short)Word16(buffer[8..], bigEndian)),
                4 or 9 => Word32(buffer[8..], bigEndian),
                _ => null
            };
            if (value is null) continue;
            if (tag is 256 or 40962) width = value.Value;
            if (tag is 257 or 40963) height = value.Value;
        }
        if (!Read(stream, buffer[..4]) || width == 0 || height == 0) return null;
        return new(width, height);
    }
    private static ushort Word16(ReadOnlySpan<byte> value, bool bigEndian) => bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(value) : BinaryPrimitives.ReadUInt16LittleEndian(value);
    private static uint Word32(ReadOnlySpan<byte> value, bool bigEndian) => bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(value) : BinaryPrimitives.ReadUInt32LittleEndian(value);
    private static bool Skip(Stream stream, long length)
    {
        Span<byte> buffer = stackalloc byte[512];
        while (length > 0)
        {
            var count = (int)Math.Min(buffer.Length, length);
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
