using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Validation;

public sealed partial class ImageHeaderDimensionsReader
{
    private static ImageDimensions? Jpeg2000(Stream stream)
    {
        Span<byte> data = stackalloc byte[12];
        if (!Read(stream, data)) return null;
        var width = U32(data[4..]); var height = U32(data[8..]);
        if (!Skip(stream, 24) || !Read(stream, data[..2])) return null;
        var components = BinaryPrimitives.ReadUInt16BigEndian(data);
        if (components > 256) return null;
        // The component bit depths do not affect the canvas dimensions, including incomplete component records.
        _ = Skip(stream, components * 3);
        return new(width, height);
    }
    private static ImageDimensions? Jp2(Stream stream)
    {
        Span<byte> box = stackalloc byte[8];
        Span<byte> signature = stackalloc byte[4];
        while (Read(stream, box))
        {
            var length = U32(box);
            if (length == 1) return null;
            if (box[4..].SequenceEqual("jp2c"u8))
            {
                if (!Read(stream, signature) || signature[3] != 0x51) return null;
                return Jpeg2000(stream);
            }
            if (length < 8 || length > int.MaxValue || !Skip(stream, length - 8)) return null;
        }
        return null;
    }
    private static ImageDimensions? Iff(Stream stream)
    {
        Span<byte> chunk = stackalloc byte[9];
        if (!Read(stream, chunk[..8]) || !(chunk[4..8].SequenceEqual("ILBM"u8) || chunk[4..8].SequenceEqual("PBM "u8))) return null;
        while (Read(stream, chunk[..8]))
        {
            var length = U32(chunk[4..]);
            if (length > int.MaxValue || length == int.MaxValue && (length & 1) != 0) return null;
            var padded = length + (length & 1);
            if (chunk[..4].SequenceEqual("BMHD"u8))
            {
                if (padded < 9 || !Read(stream, chunk)) return null;
                var width = BinaryPrimitives.ReadInt16BigEndian(chunk);
                var height = BinaryPrimitives.ReadInt16BigEndian(chunk[2..]);
                if (width > 0 && height > 0 && chunk[8] is > 0 and <= 32) return new(width, height);
            }
            else if (!Skip(stream, padded)) return null;
        }
        return null;
    }
    private static ImageDimensions? Wbmp(Stream stream)
    {
        if (stream.ReadByte() != 0) return null;
        int next;
        do { next = stream.ReadByte(); if (next < 0) return null; } while ((next & 128) != 0);
        static int Dimension(Stream stream)
        {
            var value = 0;
            int next;
            do
            {
                next = stream.ReadByte();
                if (next < 0) return 0;
                value = value << 7 | next & 127;
                if (value > 2048) return 0;
            } while ((next & 128) != 0);
            return value;
        }
        var width = Dimension(stream);
        if (width == 0) return null;
        var height = Dimension(stream);
        return height == 0 ? null : new(width, height);
    }
    [GeneratedRegex(@"\A#define[\x09-\x0d ]*([^\x09-\x0d ]+)[\x09-\x0d ]+([+-]?[0-9]+)", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, 1000)]
    private static partial Regex XbmDefine();
    private static ImageDimensions? Xbm(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.Latin1, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        long width = 0, height = 0;
        var line = new StringBuilder();
        while (true)
        {
            var character = reader.Read();
            if (character >= 0 && character != '\n') { line.Append((char)character); continue; }
            var match = XbmDefine().Match(line.ToString());
            if (match.Success && long.TryParse(match.Groups[2].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) && value is > 0 and <= int.MaxValue)
            {
                var name = match.Groups[1].Value;
                name = name[(name.LastIndexOf('_') + 1)..];
                if (name == "width") width = value;
                if (name == "height") height = value;
                if (width > 0 && height > 0) return new(width, height);
            }
            if (character < 0) return null;
            line.Clear();
        }
    }
    // Replays the sniffed prefix and any bytes consumed by the WBMP probe before the XBM fallback.
    private sealed class HeaderReplayStream(byte[] prefix, Stream tail) : Stream
    {
        private readonly MemoryStream cache = new();
        private int position;
        private bool replaying;
        private readonly byte[] initial = prefix;
        public void Replay(bool recordTail = false) { replaying = !recordTail; position = 0; }
        public void StopRecording() => replaying = true;
        public override int Read(Span<byte> buffer)
        {
            var cachedLength = initial.Length + (int)cache.Length;
            if (position < cachedLength)
            {
                var source = position < initial.Length ? initial.AsSpan(position) : cache.GetBuffer().AsSpan(position - initial.Length, (int)cache.Length - position + initial.Length);
                var count = Math.Min(source.Length, buffer.Length);
                source[..count].CopyTo(buffer); position += count; return count;
            }
            var read = tail.Read(buffer);
            if (!replaying) { cache.Write(buffer[..read]); position += read; }
            return read;
        }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) cache.Dispose(); base.Dispose(disposing); }
    }
}
