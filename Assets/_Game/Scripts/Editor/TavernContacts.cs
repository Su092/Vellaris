using System.IO;
using UnityEditor;
using UnityEngine;

namespace S.World.Editor
{
    // Ground and mezzanine contacts share one linear map. No extra camera or runtime depth pass.
    public static class TavernContacts
    {
        public const string Path = "Assets/_Game/Res/Texture/Tavern/Shared/Tavern_Texture_Contacts.png";
        const int W = 2048, H = 1024;
        const float Density = W / 48f;

        [MenuItem("Tools/Tavern/Rebuild floor contacts")]
        public static void Bake()
        {
            var root = GameObject.Find("Tavern_Prefab_Interior");
            if (!root) throw new System.InvalidOperationException("Open StartRoom_Scene_Interior before baking.");
            var renderers = root.GetComponentsInChildren<MeshRenderer>();
            var residents = GameObject.Find("Tavern residents");
            var footprints = residents ? residents.GetComponentsInChildren<CapsuleCollider>() : System.Array.Empty<CapsuleCollider>();
            var pixels = new Color32[W * H];
            for (int floor = 0; floor < 2; floor++)
            {
                float y = floor * 4.4f;
                var map = new float[W * H];
                foreach (var r in renderers)
                {
                    if (!r.enabled || r.bounds.max.y < y + .045f || r.bounds.min.y > y + .98f) continue;
                    var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                    var verts = mesh.vertices;
                    var matrix = r.localToWorldMatrix;
                    for (int i = 0; i < verts.Length; i++)
                    {
                        var p = matrix.MultiplyPoint3x4(verts[i]);
                        verts[i] = new Vector3((p.x + 28) * Density - .5f, (p.z + 12) * Density - .5f, p.y - y);
                    }
                    var indices = mesh.triangles;
                    for (int i = 0; i < indices.Length; i += 3)
                        Project(map, verts[indices[i]], verts[indices[i+1]], verts[indices[i+2]]);
                }
                // Only the two plinths are stationary. Actors receive live floor contacts.
                foreach (var capsule in footprints)
                {
                    if (capsule.TryGetComponent<Animator>(out _)) continue;
                    var p = capsule.bounds.center;
                    if (Mathf.Abs(capsule.bounds.min.y - y) > .04f) continue;
                    float cx = (p.x + 28) * Density - .5f, cy = (p.z + 12) * Density - .5f;
                    float radius = capsule.bounds.extents.x * Density;
                    for (int row = Mathf.Max(0, Mathf.CeilToInt(cy - radius)); row <= Mathf.Min(H - 1, cy + radius); row++)
                    for (int col = Mathf.Max(0, Mathf.CeilToInt(cx - radius)); col <= Mathf.Min(W - 1, cx + radius); col++)
                    {
                        float dx = col - cx, dy = row - cy;
                        if (dx * dx + dy * dy <= radius * radius) map[row * W + col] = 1f;
                    }
                }
                var broad = (float[])map.Clone();
                var scratch = new float[map.Length];
                for (int i = 0; i < 3; i++)
                {
                    Blur(map, scratch, 3);
                    Blur(broad, scratch, 12);
                }
                for (int i = 0; i < pixels.Length; i++)
                {
                    byte value = (byte)(255 * Mathf.Clamp01(.91f * map[i] + .78f * broad[i]));
                    if (floor == 0) pixels[i] = new Color32(value, 0, 0, 0);
                    else pixels[i].g = value;
                }
            }
            // Bake the two rows of wall lights into BA. Fade through walls, even where
            // meshes span many lights and Unity forward rendering cannot select every lamp.
            foreach (var r in renderers)
            {
                if (!r.name.StartsWith("Sconce")) continue;
                var p = r.bounds.center;
                bool upper = p.y > 4;
                int cx = Mathf.FloorToInt((p.x + 28) * Density);
                int cy = Mathf.FloorToInt((p.z + 12) * Density);
                int radius = Mathf.CeilToInt(2.9f * Density);
                for (int y = Mathf.Max(0, cy-radius); y <= Mathf.Min(H-1, cy+radius); y++)
                for (int x = Mathf.Max(0, cx-radius); x <= Mathf.Min(W-1, cx+radius); x++)
                {
                    var delta = new Vector3((x+.5f)/Density-28-p.x, 0, (y+.5f)/Density-12-p.z);
                    float spread = Mathf.Max(0, 1 - delta.sqrMagnitude / 8.41f);
                    float gain = Mathf.SmoothStep(0, 1, (Vector3.Dot(delta, r.transform.right) + .94f) * 2);
                    byte intensity = (byte)(255 * gain * spread * spread / (1 + 1.45f * delta.sqrMagnitude));
                    ref var pixel = ref pixels[y*W+x];
                    if (upper) pixel.a = System.Math.Max(pixel.a, intensity);
                    else pixel.b = System.Math.Max(pixel.b, intensity);
                }
            }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(Path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(Path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(Path);
            importer.sRGBTexture = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }

        static void Project(float[] map, Vector3 a, Vector3 b, Vector3 c)
        {
            var min = Vector3.Min(a, Vector3.Min(b,c));
            var max = Vector3.Max(a, Vector3.Max(b,c));
            if (max.z < .035f || min.z > .98f) return;
            var u = b - a;
            var v = c - a;
            float det = u.x * v.y - u.y * v.x;
            if (Mathf.Abs(det) < .0001f) return;
            int right = Mathf.Min(W - 1, Mathf.FloorToInt(max.x));
            int top = Mathf.Min(H - 1, Mathf.FloorToInt(max.y));
            for (int y = Mathf.Max(0, Mathf.CeilToInt(min.y)); y <= top; y++)
            for (int x = Mathf.Max(0, Mathf.CeilToInt(min.x)); x <= right; x++)
            {
                float s = ((x-a.x) * v.y - (y-a.y) * v.x) / det;
                float t = ((y-a.y) * u.x - (x-a.x) * u.y) / det;
                if (s < 0 || t < 0 || s+t > 1) continue;
                float h = a.z + u.z * s + v.z * t;
                if (h < -.01f || h > .98f) continue;
                int k = y*W+x;
                map[k] = Mathf.Max(map[k], 1f / (1 + h * 3.6f));
            }
        }

        static void Blur(float[] map, float[] tmp, int radius)
        {
            float scale = 1f / (2 * radius + 1);
            for (int y = 0; y < H; y++)
            {
                float sum = 0;
                for (int x = -radius; x < W; x++)
                {
                    if (x + radius < W) sum += map[y*W+x+radius];
                    if (x > radius) sum -= map[y*W+x-radius-1];
                    if (x >= 0) tmp[y*W+x] = sum * scale;
                }
            }
            for (int x = 0; x < W; x++)
            {
                float sum = 0;
                for (int y = -radius; y < H; y++)
                {
                    if (y + radius < H) sum += tmp[(y+radius)*W+x];
                    if (y > radius) sum -= tmp[(y-radius-1)*W+x];
                    if (y >= 0) map[y*W+x] = sum * scale;
                }
            }
        }
    }
}