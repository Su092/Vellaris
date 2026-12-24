using UnityEditor;
using UnityEngine;
using S.EditorTools.Balance;

namespace S.EditorTools
{
    public static class LanceMeshBuilder
    {
        const string Dir = "Assets/_Game/Resources/SpecialAmmo/";
        [MenuItem("Tools/Qingci/Rebuild Lance Mesh")]
        public static void Build()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Game/Res/Model/Projectiles/Battle_Model_Qingci_B12.fbx");
            var source = prefab.GetComponentInChildren<MeshFilter>();
            // Runtime flex uses a private copy of this small, readable mesh. Keep the FBX untouched.
            var authored = source.sharedMesh;
            var mesh = new Mesh { name = "Battle_Model_Lance" };
            // The authored tip faces -X. Put it one sweep radius in front of the pivot.
            var rotation = Quaternion.Euler(0, 90f, 0);
            var p = authored.vertices;
            var n = authored.normals;
            float tip = authored.bounds.min.x;
            for (int i = 0; i < p.Length; i++)
            {
                p[i] = rotation * p[i] + Vector3.forward * (tip + .18f);
                n[i] = rotation * n[i];
            }
            mesh.vertices = p;
            mesh.normals = n;
            mesh.uv = authored.uv;
            mesh.uv2 = authored.uv2;
            mesh.colors32 = authored.colors32;
            mesh.triangles = authored.triangles;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            Save(mesh, Dir + mesh.name + ".asset");
            // Reference the actual FBX material, including its texture atlas, instead of copying its colours.
            var node = new GameObject("Battle_Prefab_Lance");
            try
            {
                var asset = AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "Battle_Model_Lance.asset");
                node.AddComponent<MeshFilter>().sharedMesh = asset;
                var material = source.GetComponent<MeshRenderer>().sharedMaterial;
                node.AddComponent<MeshRenderer>().sharedMaterial = material;
                PrefabUtility.SaveAsPrefabAsset(node, Dir + "Battle_Prefab_Lance.prefab");
                Debug.Log($"B12 original {material.name}, shader={material.shader.name}, readable={asset.isReadable}");
                if (!asset.isReadable) throw new System.InvalidOperationException("Lance mesh must be readable");
            }
            finally { Object.DestroyImmediate(node); }
            AssetDatabase.SaveAssets();
        }
        public static void Prepare()
        {
            Build();
            BalanceCatalogBuilder.ValidateAndBuild();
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
    }
}
