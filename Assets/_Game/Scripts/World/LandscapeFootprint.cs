using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace S.World
{
    // Signed ground clearance in local XZ. The connected component is baked once,
    // including holes and raised scenery. Sampling never queries physics or allocates.
    internal sealed class LandscapeFootprint
    {
        readonly int width;
        readonly float spacing;
        readonly short[] map;
        readonly Vector2 safe;
        internal readonly int Signature;

        internal LandscapeFootprint(TextAsset source)
        {
            var bytesIn = source.bytes;
            foreach (byte v in bytesIn) Signature = unchecked(Signature * 31 + v);
            using var stream = new MemoryStream(bytesIn, false);
            using var packed = new DeflateStream(stream, CompressionMode.Decompress);
            using var reader = new BinaryReader(packed);
            if (reader.ReadUInt32() != 0x32465041)
                throw new InvalidDataException("Unknown arena footprint " + source.name);
            width = reader.ReadInt32();
            spacing = reader.ReadSingle();
            safe = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            if (width < 2 || width > 2048 || !(spacing > 0f))
                throw new InvalidDataException("Invalid arena footprint " + source.name);
            map = new short[width * width];
            var bytes = reader.ReadBytes(map.Length * 2);
            if (bytes.Length != map.Length * 2) throw new EndOfStreamException(source.name);
            // The file stores 2D deltas. Integrate each row, then add the preceding row.
            Buffer.BlockCopy(bytes, 0, map, 0, bytes.Length);
            for (int z = 0; z < width; z++)
            {
                int prefix = 0;
                for (int x = 0; x < width; x++)
                {
                    int i = z * width + x;
                    prefix += map[i];
                    map[i] = (short)(prefix + (z > 0 ? map[i - width] : 0));
                }
            }
        }

        float Sample(Vector2 p, out Vector2 gradient)
        {
            float x = Mathf.Clamp(p.x / spacing + (width - 1) * .5f, 0, width - 1);
            float z = Mathf.Clamp(p.y / spacing + (width - 1) * .5f, 0, width - 1);
            int ix = Mathf.Min((int)x, width - 2), iz = Mathf.Min((int)z, width - 2);
            int i = iz * width + ix;
            x -= ix;
            z -= iz;
            float a = map[i], b = map[i + 1], c = map[i + width], d = map[i + width + 1];
            gradient = new Vector2(Mathf.Lerp(b - a, d - c, z), Mathf.Lerp(c - a, d - b, x));
            return .01f * Mathf.Lerp(Mathf.Lerp(a, b, x), Mathf.Lerp(c, d, x), z);
        }

        internal float Clearance(Vector2 p) => Sample(p, out _);
        internal bool Contains(Vector2 p, float inset) => Clearance(p) >= inset;

        internal Vector2 Clamp(Vector2 p, float inset)
        {
            float depth = Sample(p, out Vector2 slope);
            if (depth >= inset) return p;
            // Curved shores can turn between samples. Re-evaluate after each projection.
            for (int i = 0; i < 7; i++)
            {
                Vector2 next = p + slope.normalized * (inset - depth + .012f);
                float candidate = Sample(next, out var direction);
                if (candidate >= inset) return next;
                if (candidate <= depth + .001f)
                {
                    // At the medial axis a bilinear gradient can vanish or point across
                    // a channel. Choose the closest uphill neighbour, then resume.
                    next = p;
                    for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        var q = p + new Vector2(dx, dz) * spacing;
                        float s = Sample(q, out _);
                        if (s <= depth) continue;
                        depth = s;
                        next = q;
                    }
                    if (next == p) break;
                    if (depth >= inset) return next;
                    candidate = Sample(next, out direction);
                }
                depth = candidate;
                slope = direction;
                p = next;
            }
            // A body wider than a local spur needs a wider piece of shore.
            // Search outwards before falling back to the verified entry clearing.
            for (float r = spacing; r <= 16f; r *= 1.6f)
                for (int i = 0; i < 16; i++)
                {
                    float a = i * (Mathf.PI / 8f);
                    var q = p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                    if (Contains(q, inset)) return q;
                }
            return safe;
        }
    }
}
