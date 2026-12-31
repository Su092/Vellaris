using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace S.Battle
{
    internal sealed partial class EnemyFlowField
    {
        // Only the static masks and slope costs are baked. Player routes are live.
        // Bump when changing cell semantics. Unknown profiles use incremental sampling.
        const int CacheVersion = 2;
        readonly Dictionary<Profile, bool[]> masks = new();
        internal bool HasCache => masks.Count > 0;
        string CachePath => "Navigation/" + ground.gameObject.scene.name;

        // PhysX does not define overlap ordering. Include each obstacle once,
        // independently of the order returned by the scene query.
        int Signature()
        {
            int Hash(Vector3 v) => unchecked((Mathf.RoundToInt(v.x * 1000) * 397 ^
                Mathf.RoundToInt(v.y * 1000)) * 397 ^ Mathf.RoundToInt(v.z * 1000));
            int ColliderKey(Collider collider)
            {
                var b = collider.bounds;
                var tr = collider.transform;
                int key = unchecked((Hash(b.center) * 31 + Hash(b.extents)) * 31 + Hash(tr.forward));
                key = unchecked(key * 31 + Hash(tr.up));
                if (collider is MeshCollider mc && mc.sharedMesh)
                {
                    var mesh = mc.sharedMesh;
                    key = unchecked((key * 31 + mesh.vertexCount) * 31 + (int)mesh.GetIndexCount(0));
                    foreach (char c in mesh.name) key = unchecked(key * 31 + c);
                }
                return key;
            }

            int sum = unchecked(ColliderKey(ground) * 31 + (boundary?.Signature ?? 0));
            foreach (var c in scenery)
                if (IsScenery(c)) sum = unchecked(sum + ColliderKey(c));
            return sum;
        }

        void ReadCache()
        {
            var asset = Resources.Load<TextAsset>(CachePath);
            if (!asset) return;
            try
            {
                using var stream = new MemoryStream(asset.bytes, false);
                using var packed = new DeflateStream(stream, CompressionMode.Decompress);
                using var reader = new BinaryReader(packed);
                if (reader.ReadInt32() != CacheVersion || reader.ReadInt32() != width ||
                    reader.ReadSingle() != Cell || reader.ReadInt32() != Signature()) return;
                int count = reader.ReadByte();
                var buffer = new byte[slope.Length];
                for (int i = 0; i < count; i++)
                {
                    var body = new Profile(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    var open = new bool[slope.Length];
                    ReadAll(packed, buffer);
                    Buffer.BlockCopy(buffer, 0, open, 0, open.Length);
                    masks.Add(body, open);
                }
                ReadAll(packed, slope);
                foreach (var cost in slope)
                    if (cost > Window.MaxSlopeCost) throw new InvalidDataException("Slope out of range");
            }
            catch (Exception err) when (err is IOException || err is InvalidDataException || err is ArgumentException)
            {
                masks.Clear();
                Array.Clear(slope, 0, slope.Length);
                Debug.LogWarning($"Invalid navigation cache {CachePath}, resampling. {err.Message}");
            }
        }

        static void ReadAll(Stream stream, byte[] data)
        {
            int read = 0;
            while (read < data.Length)
            {
                int n = stream.Read(data, read, data.Length - read);
                if (n == 0) throw new EndOfStreamException();
                read += n;
            }
        }

#if UNITY_EDITOR
        internal void BakeCache()
        {
            For(Profile.Passage);
            string path = "Assets/_Game/Resources/" + CachePath + ".bytes";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using var stream = new MemoryStream();
            using (var packed = new DeflateStream(stream, System.IO.Compression.CompressionLevel.Optimal, true))
            using (var writer = new BinaryWriter(packed))
            {
                writer.Write(CacheVersion);
                writer.Write(width);
                writer.Write(Cell);
                writer.Write(Signature());
                writer.Write(checked((byte)layers.Count));
                var buffer = new byte[slope.Length];
                foreach (var layer in layers)
                {
                    layer.Bake(long.MaxValue);
                    writer.Write(layer.body.radius);
                    writer.Write(layer.body.low);
                    writer.Write(layer.body.high);
                    Buffer.BlockCopy(layer.open, 0, buffer, 0, buffer.Length);
                    writer.Write(buffer);
                }
                writer.Write(slope);
            }
            File.WriteAllBytes(path, stream.ToArray());
        }
#endif
    }
}
