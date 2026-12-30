using System.Buffers.Binary;
using System.IO.Compression;

namespace LaravelDotnet.Validation;

public sealed partial class ImageHeaderDimensionsReader
{
    private static ImageDimensions? Flash(Stream stream, bool compressed)
    {
        if (!Skip(stream, 4)) return null; // The declared file length is not a dimension constraint in PHP.
        Span<byte> rectangle = stackalloc byte[64];
        rectangle.Clear();
        if (!compressed)
        {
            if (!Read(stream, rectangle[..32])) return null;
        }
        else
        {
            // PHP requires the initial 64 compressed bytes even if a shorter zlib stream is valid.
            if (!Read(stream, rectangle)) return null;
            using var input = new MemoryStream();
            input.Write(rectangle); stream.CopyTo(input); input.Position = 0;
            rectangle.Clear();
            using var source = new SingleByteInput(input);
            try
            {
                using var inflater = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
                Span<byte> block = stackalloc byte[8192];
                var copied = 0;
                uint first = 1, second = 0;
                int count;
                while ((count = inflater.Read(block)) > 0)
                {
                    var take = Math.Min(count, rectangle.Length - copied);
                    block[..take].CopyTo(rectangle[copied..]); copied += take;
                    foreach (var value in block[..count]) { first = (first + value) % 65521; second = (second + first) % 65521; }
                }
                // Single-byte input preserves the actual zlib end before any allowed trailing data.
                // Checking the trailer also rejects truncated streams that .NET can otherwise return at EOF.
                if (input.Position < 6 || BinaryPrimitives.ReadUInt32BigEndian(input.GetBuffer().AsSpan((int)input.Position - 4, 4)) != (second << 16 | first)) return null;
            }
            catch (InvalidDataException) { return null; }
        }
        var bits = (int)Bits(rectangle, 0, 5);
        var left = Bits(rectangle, 5, bits); var right = Bits(rectangle, 5 + bits, bits);
        var top = Bits(rectangle, 5 + 2 * bits, bits); var bottom = Bits(rectangle, 5 + 3 * bits, bits);
        return new(unchecked(right - left) / 20, unchecked(bottom - top) / 20);
    }
    private static uint Bits(ReadOnlySpan<byte> bytes, int offset, int count)
    {
        uint value = 0;
        for (var index = 0; index < count; index++)
        {
            var bit = offset + index;
            value = value << 1 | (uint)(bytes[bit / 8] >> (7 - bit % 8) & 1);
        }
        return value;
    }
    // Prevent decompressor read-ahead from hiding the checksum boundary or consuming trailing bytes.
    private sealed class SingleByteInput(Stream stream) : Stream
    {
        public override int Read(Span<byte> buffer) => stream.Read(buffer[..Math.Min(buffer.Length, 1)]);
        public override int Read(byte[] buffer, int offset, int count) => stream.Read(buffer, offset, Math.Min(count, 1));
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
