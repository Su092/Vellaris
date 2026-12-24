using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace S.EditorTools
{
    // Preserve authored UVs and tag each connected wing at import time.
    public static class ButterflyMeshBuilder
    {
        const string Output = "Assets/_Game/Resources/SpecialAmmo/";

        [MenuItem("Tools/Qingci/Rebuild Butterfly Meshes")]
        public static void Build()
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(Output + "Battle_Shader_Butterfly.shader");
            for (int i = 1; i <= 2; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                    $"Assets/_Game/Res/Model/Projectiles/Battle_Model_Qingci_B11_{i}.fbx");
                var filter = prefab.GetComponentInChildren<MeshFilter>();
                var mesh = Object.Instantiate(filter.sharedMesh);
                mesh.name = i == 1 ? "Battle_Model_ButterflyFold" : "Battle_Model_ButterflyOpen";
                TagWings(mesh, i == 1);
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.8f);
                Save(mesh, Output + mesh.name + ".asset");
                if (i == 1)
                {
                    var mat = new Material(shader) { name = "Battle_Material_Butterfly" };
                    mat.mainTexture = filter.GetComponent<MeshRenderer>().sharedMaterial.mainTexture;
                    Save(mat, Output + mat.name + ".mat");
                }
            }
            AssetDatabase.SaveAssets();
        }

        static void Save(Object value, string path)
        {
            var old = AssetDatabase.LoadMainAssetAtPath(path);
            if (!old) AssetDatabase.CreateAsset(value, path);
            else
            {
                EditorUtility.CopySerialized(value, old);
                EditorUtility.SetDirty(old);
                Object.DestroyImmediate(value);
            }
        }

        static void TagWings(Mesh mesh, bool folded)
        {
            var v = mesh.vertices;
            var parent = new int[v.Length];
            var weld = new Dictionary<Vector3Int, int>();
            int Root(int j)
            {
                while (parent[j] != j) j = parent[j] = parent[parent[j]];
                return j;
            }
            for (int i = 0; i < v.Length; i++)
            {
                var key = Vector3Int.RoundToInt(v[i] * 10000f);
                if (!weld.TryGetValue(key, out int j)) weld[key] = j = i;
                parent[i] = j;
            }
            var tri = mesh.triangles;
            for (int i = 0; i < tri.Length; i += 3)
            {
                int r = Root(tri[i]);
                parent[Root(tri[i + 1])] = r;
                parent[Root(tri[i + 2])] = r;
            }
            var groups = new Dictionary<int, Bounds>();
            for (int i = 0; i < v.Length; i++)
            {
                int root = Root(i);
                if (!groups.TryGetValue(root, out var b)) b = new Bounds(v[i], Vector3.zero);
                b.Encapsulate(v[i]);
                groups[root] = b;
            }
            if (groups.Count != (folded ? 5 : 3)) throw new System.InvalidOperationException(mesh.name + " unexpected islands " + groups.Count);
            var tags = new Color32[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var b = groups[Root(i)];
                tags[i] = new Color32((byte)(b.size.x > .6f ? 255 : 0),
                    (byte)((folded ? b.center.z : b.center.x) > 0f ? 255 : 0),
                    (byte)(b.center.y > 0 ? 255 : 0), 255);
            }
            mesh.colors32 = tags;
        }
    }
}
