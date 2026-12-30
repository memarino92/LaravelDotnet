// Adapted from libavifinfo bundled with PHP 8.4.29.
// Copyright (c) 2021, Alliance for Open Media. All rights reserved.
// BSD-2-Clause and Alliance for Open Media Patent License 1.0; see LICENSE.avifinfo.md.
using System.Text;

namespace LaravelDotnet.Validation;

public sealed partial class ImageHeaderDimensionsReader
{
    private sealed class InvalidAvif : Exception;
    private sealed class AvifParser(Stream stream)
    {
        private sealed record Box(uint Size, string Type, uint Version, uint Flags, uint Content);
        private sealed record DimensionProperty(uint Index, uint Width, uint Height);
        private sealed record ChannelProperty(uint Index, uint Depth, uint Channels);
        private sealed record Association(uint Item, uint Index);
        private sealed record Tile(uint Parent, uint Child, uint Index);
        private readonly List<DimensionProperty> dimensions = [];
        private readonly List<ChannelProperty> channels = [];
        private readonly List<Association> associations = [];
        private readonly List<Tile> tiles = [];
        private uint boxes, pendingFtyp, primary, width, height, depth, channelCount, gainmapIndex, toneMappedItem;
        private bool hasPrimary, hasAlpha, hasGainmap, infoParsed, referencesParsed;
        private static void Require(bool condition) { if (!condition) throw new InvalidAvif(); }
        private byte[] Take(int count)
        {
            var bytes = new byte[count]; Require(Read(stream, bytes)); return bytes;
        }
        private uint Number(int count)
        {
            Span<byte> bytes = stackalloc byte[4];
            Require(Read(stream, bytes[..count]));
            uint value = 0;
            foreach (var item in bytes[..count]) value = value << 8 | item;
            return value;
        }
        private void Advance(uint count)
        {
            // PHP's seek callback may advance beyond EOF; a following read detects truncation.
            Span<byte> bytes = stackalloc byte[512];
            while (count > 0)
            {
                var read = stream.Read(bytes[..(int)Math.Min(count, (uint)bytes.Length)]);
                if (read == 0) break;
                count -= (uint)read;
            }
        }
        private Box ReadBox(int level, uint remaining)
        {
            Require(remaining >= 8);
            var size = Number(4); var type = Encoding.ASCII.GetString(Take(4));
            uint header = 8;
            if (size == 1)
            {
                header += 8; Require(header <= remaining);
                Require(Number(4) == 0); size = Number(4);
            }
            else if (size == 0) { Require(level == 0); size = remaining; }
            Require(size >= header && size <= remaining);
            var full = type is "meta" or "pitm" or "ipma" or "ispe" or "pixi" or "iref" or "auxC" or "iinf" or "infe";
            if (full) header += 4;
            Require(size >= header);
            if (level != 0 || type != "ftyp") Require(++boxes < 4096);
            uint version = 0, flags = 0;
            if (full)
            {
                version = Number(1); flags = Number(3);
                var supported = type switch
                {
                    "meta" or "ispe" or "pixi" or "auxC" => version == 0,
                    "pitm" or "ipma" or "iref" or "iinf" => version <= 1,
                    "infe" => version is 2 or 3,
                    _ => false
                };
                if (!supported) type = "skip";
            }
            return new(size, type, version, flags, size - header);
        }
        public bool Identify()
        {
            try
            {
                var box = ReadBox(0, uint.MaxValue);
                Require(box.Type == "ftyp" && box.Content >= 8);
                for (uint index = 0; index + 4 <= box.Content; index += 4)
                {
                    var brand = Encoding.ASCII.GetString(Take(4));
                    if (index == 4) continue;
                    if (brand is "avif" or "avis") { pendingFtyp = box.Content - index - 4; return true; }
                    Require(index <= 128);
                }
                return false;
            }
            catch (InvalidAvif) { return false; }
        }
        public ImageDimensions? Dimensions()
        {
            try
            {
                Advance(pendingFtyp);
                while (true)
                {
                    var box = ReadBox(0, uint.MaxValue);
                    if (box.Type == "meta") return Meta(1, box.Content) ? new(width, height) : null;
                    Advance(box.Content);
                }
            }
            catch (InvalidAvif) { return null; }
        }
        private bool Features()
        {
            if (!hasPrimary || dimensions.Count == 0 || channels.Count == 0) return false;
            if (toneMappedItem != 0 && tiles.Any(tile => tile.Parent == toneMappedItem && tile.Index == 1)) hasGainmap = true;
            if (!hasGainmap && gainmapIndex != 0 && associations.Any(pair => pair.Index == gainmapIndex)) hasGainmap = true;
            if (!hasGainmap && (!infoParsed || toneMappedItem != 0 && !referencesParsed)) return false;
            if (!ItemFeatures(primary, 0)) return false;
            if (hasAlpha) channelCount++;
            return true;
        }
        private bool ItemFeatures(uint item, int tileDepth)
        {
            foreach (var pair in associations)
            {
                if (pair.Item != item) continue;
                if (item == primary && (width == 0 || height == 0))
                {
                    var property = dimensions.FirstOrDefault(property => property.Index == pair.Index);
                    if (property is not null)
                    {
                        width = property.Width; height = property.Height;
                        if (depth != 0 && channelCount != 0) return true;
                    }
                }
                if (depth == 0 || channelCount == 0)
                {
                    var property = channels.FirstOrDefault(property => property.Index == pair.Index);
                    if (property is not null)
                    {
                        depth = property.Depth; channelCount = property.Channels;
                        if (width != 0 && height != 0) return true;
                    }
                }
            }
            if (tileDepth < 3)
                foreach (var tile in tiles)
                    if (tile.Parent == item && ItemFeatures(tile.Child, tileDepth + 1)) return true;
            return false;
        }
        private bool Meta(int level, uint remaining)
        {
            do
            {
                var box = ReadBox(level, remaining);
                switch (box.Type)
                {
                    case "pitm":
                        var size = box.Version == 0 ? 2u : 4u;
                        Require(size <= remaining); primary = Number((int)size); Require(primary <= 255); hasPrimary = true;
                        Advance(unchecked(box.Content - size)); break;
                    case "iprp": if (Properties(level + 1, box.Content)) return true; break;
                    case "iref": if (References(level + 1, box.Content)) return true; break;
                    case "iinf": Information(level + 1, box.Content, box.Version); break;
                    default: Advance(box.Content); break;
                }
                remaining -= box.Size;
            } while (remaining != 0);
            return false;
        }
        private bool Properties(int level, uint remaining)
        {
            do
            {
                var box = ReadBox(level, remaining);
                if (box.Type == "ipco") PropertyContainer(level + 1, box.Content);
                else if (box.Type == "ipma")
                {
                    uint consumed = 4; Require(box.Content >= consumed);
                    var count = Number(4); var idSize = box.Version == 0 ? 2u : 4u;
                    var indexSize = (box.Flags & 1) != 0 ? 2u : 1u;
                    var mask = indexSize == 2 ? 0x8000u : 0x80u;
                    for (uint entry = 0; entry < count && entry < 32 && associations.Count < 32; entry++)
                    {
                        consumed += idSize + 1; Require(box.Content >= consumed);
                        var item = Number((int)idSize); var countForItem = Number(1);
                        uint property = 0;
                        for (; property < countForItem && property < 32 && associations.Count < 32; property++)
                        {
                            consumed += indexSize; Require(box.Content >= consumed);
                            var index = Number((int)indexSize) & ~mask;
                            if (item <= 255 && index <= 255) associations.Add(new(item, index));
                        }
                        if (property < countForItem) break;
                    }
                    if (Features()) return true;
                    Advance(box.Content - consumed);
                }
                else Advance(box.Content);
                remaining -= box.Size;
            } while (remaining != 0);
            return false;
        }
        private void PropertyContainer(int level, uint remaining)
        {
            uint index = 1;
            do
            {
                var box = ReadBox(level, remaining);
                uint consumed = 0;
                switch (box.Type)
                {
                    case "ispe":
                        Require(box.Content >= 8); consumed = 8;
                        var x = Number(4); var y = Number(4); Require(x != 0 && y != 0);
                        if (dimensions.Count < 8 && index <= 255) dimensions.Add(new(index, x, y));
                        break;
                    case "pixi":
                        Require(box.Content >= 1); var count = Number(1); Require(count >= 1 && box.Content >= count + 1);
                        var bits = Number(1); Require(bits >= 1); consumed = count + 1;
                        for (uint channel = 1; channel < count; channel++) { Require(Number(1) == bits); Require(channel <= 32); }
                        if (channels.Count < 8 && index <= 255) channels.Add(new(index, bits, count));
                        break;
                    case "av1C":
                        Require(box.Content >= 3); var bytes = Take(3); consumed = 3;
                        var high = (bytes[2] & 0x40) != 0; var twelve = (bytes[2] & 0x20) != 0;
                        Require(!twelve || high);
                        if (channels.Count < 8 && index <= 255) channels.Add(new(index, high ? twelve ? 12u : 10u : 8u, (bytes[2] & 0x10) != 0 ? 1u : 3u));
                        break;
                    case "auxC":
                        const string alpha = "urn:mpeg:mpegB:cicp:systems:auxiliary:alpha";
                        if (box.Content >= 29)
                        {
                            var start = Take(29); consumed = 29;
                            if (CString(start) == "urn:com:photo:aux:hdrgainmap") { if (index <= 255) gainmapIndex = index; }
                            else if (box.Content >= 44 && start.AsSpan().SequenceEqual(Encoding.ASCII.GetBytes(alpha)[..29]))
                            { consumed = 44; if (CString(Take(15)) == alpha[29..]) hasAlpha = true; }
                        }
                        break;
                }
                Advance(box.Content - consumed); index++; remaining -= box.Size;
            } while (remaining != 0);
        }
        private static string CString(byte[] bytes)
        { var end = Array.IndexOf(bytes, (byte)0); return Encoding.ASCII.GetString(bytes, 0, end < 0 ? bytes.Length : end); }
        private bool References(int level, uint remaining)
        {
            referencesParsed = true;
            while (remaining > 0)
            {
                var box = ReadBox(level, remaining);
                if (box.Type == "dimg")
                {
                    // The pinned parser uses the non-full dimg box version (zero), including inside iref v1.
                    uint consumed = 4; Require(box.Content >= consumed);
                    var parent = Number(2); var count = Number(2);
                    for (uint index = 0; index < count && index < 16; index++)
                    {
                        consumed += 2; Require(box.Content >= consumed); var child = Number(2);
                        if (parent <= 255 && child <= 255 && tiles.Count < 16) tiles.Add(new(parent, child, index));
                    }
                    if (Features()) return true;
                    Advance(box.Content - consumed);
                }
                else Advance(box.Content);
                remaining -= box.Size;
            }
            return false;
        }
        private void Information(int level, uint remaining, uint version)
        {
            infoParsed = true;
            var countSize = version == 0 ? 2u : 4u; Require(countSize <= remaining);
            var count = Number((int)countSize); remaining -= countSize;
            for (uint entry = 0; entry < count; entry++)
            {
                var box = ReadBox(level, remaining);
                if (box.Type == "infe")
                {
                    var idSize = box.Version == 2 ? 2u : 4u; Require(idSize + 6 <= box.Content);
                    var id = Number((int)idSize); Advance(2); var type = Encoding.ASCII.GetString(Take(4));
                    if (type == "tmap" && id <= 255) toneMappedItem = id;
                    Advance(box.Content - idSize - 6);
                }
                else Advance(box.Content);
                remaining -= box.Size; if (remaining == 0) break;
            }
        }
    }
}
