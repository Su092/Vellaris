using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace S.EditorTools
{
    // Only the impact pieces are baked. The falling fruit uses the authored mesh and material.
    public static class MeteorMeshBuilder
    {
        const string Dir = "Assets/_Game/Resources/SpecialAmmo/";
        struct Corner
        {
            public Vector3 p, n;
            public Vector2 uv;
            public Corner(Vector3 p, Vector3 n, Vector2 uv) { this.p = p; this.n = n; this.uv = uv; }
        }

        static List<Corner> Clip(List<Corner> src, Vector3 normal)
        {
            var result = new List<Corner>();
            if (src.Count == 0) return result;
            var a = src[src.Count - 1];
            foreach (var b in src)
            {
                float x = Vector3.Dot(normal, a.p), y = Vector3.Dot(normal, b.p);
                if ((x < 0f) != (y < 0f))
                {
                    float t = x / (x - y);
                    result.Add(new Corner(Vector3.Lerp(a.p, b.p, t), Vector3.Lerp(a.n, b.n, t).normalized,
                        Vector2.Lerp(a.uv, b.uv, t)));
                }
                if (y >= 0f) result.Add(b);
                a = b;
            }
            return result;
        }

        static void Cap(List<Corner> faces, Vector3 inward, Vector2 uv)
        {
            var edge = new List<Vector3>();
            Vector3 centre = Vector3.zero;
            foreach (var v in faces)
            {
                if (Mathf.Abs(Vector3.Dot(inward, v.p)) > .00001f || edge.Exists(p => (p-v.p).sqrMagnitude < 1e-10f)) continue;
                edge.Add(v.p);
                centre += v.p;
            }
            centre /= edge.Count;
            var across = Vector3.Cross(Vector3.up, inward);
            float Angle(Vector3 v) => Mathf.Atan2(v.y - centre.y, Vector3.Dot(v - centre, across));
            edge.Sort((a,b) => Angle(a).CompareTo(Angle(b)));
            for (int i = 0; i < edge.Count; i++)
            {
                faces.Add(new Corner(centre, -inward, uv));
                faces.Add(new Corner(edge[(i + 1) % edge.Count], -inward, uv));
                faces.Add(new Corner(edge[i], -inward, uv));
            }
        }

        static Mesh Bake(string label, List<Corner> faces)
        {
            string path = Dir + "Battle_Model_Meteor" + label + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh) { mesh = new Mesh { name = "Meteor" + label }; AssetDatabase.CreateAsset(mesh, path); }
            mesh.Clear();
            mesh.SetVertices(faces.ConvertAll(c => c.p));
            mesh.SetNormals(faces.ConvertAll(c => c.n));
            mesh.SetUVs(0, faces.ConvertAll(c => c.uv));
            var index = new int[faces.Count];
            for (int i = 0; i < index.Length; i++) index[i] = i;
            mesh.SetTriangles(index, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        [MenuItem("Tools/Qingci/Rebuild Meteor Pieces")]
        public static void Build()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Game/Res/Model/Projectiles/Battle_Model_Qingci_B13.fbx").GetComponentInChildren<MeshFilter>();
            var mat = source.GetComponent<MeshRenderer>().sharedMaterial;
            var mesh = source.sharedMesh;
            var p = mesh.vertices;
            var n = mesh.normals;
            var uv = mesh.uv;
            var t = mesh.triangles;
            // Weld by position for island detection only, preserving the original UV seams.
            var ids = new int[p.Length];
            int Root(int i) { while (ids[i] != i) i = ids[i]; return i; }
            int bottom = 0;
            for (int i = 0; i < p.Length; i++)
            {
                ids[i] = i;
                if (p[i].y < p[bottom].y) bottom = i;
                for (int j = 0; j < i; j++)
                    if ((p[i]-p[j]).sqrMagnitude < 1e-8f) ids[Root(i)] = Root(j);
            }
            for (int i = 0; i < t.Length; i++) ids[Root(t[i])] = Root(t[i-i%3]);
            var root = new GameObject("Battle_Prefab_Meteor");
            void Assign(GameObject node, Mesh part)
            {
                node.AddComponent<MeshFilter>().sharedMesh = part;
                node.AddComponent<MeshRenderer>().sharedMaterial = mat;
            }
            try
            {
                Assign(root, mesh);
                for (int k = 0; k < 5; k++)
                {
                    var faces = new List<Corner>();
                    var left = Quaternion.Euler(0, 120*k-30, 0) * Vector3.forward;
                    var right = Quaternion.Euler(0, 120*k+30, 0) * Vector3.forward;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        bool fruit = Root(t[i]) == Root(bottom);
                        if (fruit != (k < 3) || (!fruit && (p[t[i]].x < 0f ? 3 : 4) != k)) continue;
                        var polygon = new List<Corner>();
                        for (int j = i; j < i+3; j++)
                            polygon.Add(new Corner(p[t[j]], n[t[j]], uv[t[j]]));
                        if (fruit) polygon = Clip(Clip(polygon, left), right);
                        for (int j = 2; j < polygon.Count; j++)
                        {
                            faces.Add(polygon[0]); faces.Add(polygon[j-1]); faces.Add(polygon[j]);
                        }
                    }
                    if (faces.Count == 0) throw new System.InvalidOperationException("Missing meteor part");
                    if (k < 3) { Cap(faces, left, uv[bottom]); Cap(faces, right, uv[bottom]); }
                    string label = k < 3 ? "Slice"+k : k == 3 ? "LeafL" : "LeafR";
                    var child = new GameObject(label);
                    child.transform.SetParent(root.transform, false);
                    Assign(child, Bake(label, faces));
                    Debug.Log($"B13 {label} {faces.Count/3} faces");
                }
                PrefabUtility.SaveAsPrefabAsset(root, Dir+"Battle_Prefab_Meteor.prefab");
                AssetDatabase.SaveAssets();
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
