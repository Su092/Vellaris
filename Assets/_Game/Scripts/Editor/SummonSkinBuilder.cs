using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace S.EditorTools
{
    // Bake joint weights in the editor. The four imported meshes stay read-only in the player.
    public static class SummonSkinBuilder
    {
        const string Models = "Assets/_Game/Res/Model/Summons/";
        const string Prefab = "Assets/_Game/Resources/SpecialAmmo/Battle_Prefab_Summons.prefab";

        [MenuItem("Tools/Animation/Bind Summon Skins")]
        public static void Run()
        {
            var root = new GameObject("Battle_Prefab_Summons");
            try
            {
                foreach (var name in new[] { "Ram", "PufferRest", "PufferInflated", "Mushroom" })
                    Bind(root.transform, name);
                if (!PrefabUtility.SaveAsPrefabAsset(root, Prefab)) throw new InvalidOperationException(Prefab);
                AssetDatabase.SaveAssets();
                Debug.Log("SUMMON SKIN PASS");
            }
            finally { Object.DestroyImmediate(root); }
        }

        static float Ramp(float a, float b, float x) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));

        static BoneWeight Weights(string name, Vector3 p)
        {
            // Bone zero follows the whole body. Smooth transitions on the continuous mesh
            // keep coincident vertices together, including the UV seams on the cap and horns.
            int index = 1;
            float w;
            if (name == "Ram")
            {
                bool rear = p.z < -.10f;
                float foot = Ramp(-.066f, -.181f, p.y) * Ramp(.003f, .061f, Mathf.Abs(p.x))
                    * (rear ? Ramp(-.22f, -.36f, p.z) : Ramp(-.062f, .045f, p.z));
                if (foot > 0)
                {
                    index = (rear ? 4 : 2) + (p.x < 0 ? 0 : 1);
                    w = foot;
                }
                else w = Ramp(-.105f, .075f, p.z) * Ramp(-.066f, .065f, p.y);
            }
            else if (name == "Mushroom")
            {
                w = Ramp(-.105f, -.028f, p.y);
                if (p.y < -.105f)
                {
                    index = p.x < 0 ? 2 : 3;
                    w = Ramp(-.105f, -.165f, p.y) * Ramp(.003f, .028f, Mathf.Abs(p.x));
                }
            }
            else
            {
                bool large = name == "PufferInflated";
                w = large ? Ramp(-.306f, -.461f, p.z) : Ramp(-.095f, -.226f, p.z);
            }
            return w >= .5f
                ? new BoneWeight { boneIndex0 = index, weight0 = w, boneIndex1 = 0, weight1 = 1 - w }
                : new BoneWeight { boneIndex0 = 0, weight0 = 1 - w, boneIndex1 = index, weight1 = w };
        }

        static void Bind(Transform root, string name)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Models + "Battle_Model_" + name + ".fbx");
            var filter = source.GetComponentInChildren<MeshFilter>();
            if (!filter || filter.transform.localToWorldMatrix != Matrix4x4.identity)
                throw new InvalidOperationException("Check summon bind coordinates " + name);
            var model = new GameObject(name).transform;
            model.SetParent(root, false);
            Transform Joint(string label, float x, float y, float z)
            {
                var bone = new GameObject(label).transform;
                bone.SetParent(model, false);
                bone.localPosition = new Vector3(x, y, z);
                return bone;
            }
            var core = Joint("Core", 0, 0, 0);
            Transform[] bones = name switch
            {
                "Ram" => new[] { core, Joint("Head", 0, .022f, .044f),
                    Joint("Fore.L", -.084f, -.073f, .072f), Joint("Fore.R", .084f, -.073f, .072f),
                    Joint("Rear.L", -.09f, -.075f, -.303f), Joint("Rear.R", .09f, -.075f, -.303f) },
                "Mushroom" => new[] { core, Joint("Cap", 0, -.05f, 0),
                    Joint("Foot.L", -.036f, -.112f, 0), Joint("Foot.R", .036f, -.112f, 0) },
                _ => new[] { core, Joint("Tail", 0, .02f, name == "PufferRest" ? -.155f : -.365f) }
            };
            var mesh = Object.Instantiate(filter.sharedMesh);
            mesh.name = "Battle_Skin_" + name;
            mesh.bindposes = bones.Select(b => b.worldToLocalMatrix * model.localToWorldMatrix).ToArray();
            mesh.boneWeights = mesh.vertices.Select(p => Weights(name, p)).ToArray();
            if (name == "PufferInflated")
            {
                // Retract only the tips beyond the round body's surface. Keep the
                // tail and the original fully inflated shape (weight zero) intact.
                var delta = mesh.vertices;
                for (int i = 0; i < delta.Length; ++i)
                {
                    var p = delta[i];
                    float amount = Ramp(-.347f, -.302f, p.z);
                    delta[i] = amount * (Vector3.ClampMagnitude(p, .331f) - p);
                }
                mesh.AddBlendShapeFrame("Retract", 100, delta, null, null);
            }
            var path = Models + mesh.name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing)
            {
                EditorUtility.CopySerialized(mesh, existing);
                Object.DestroyImmediate(mesh);
                mesh = existing;
                EditorUtility.SetDirty(mesh);
            }
            else AssetDatabase.CreateAsset(mesh, path);
            var skin = model.gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = mesh;
            skin.sharedMaterials = filter.GetComponent<MeshRenderer>().sharedMaterials;
            skin.bones = bones;
            skin.rootBone = model;
            var bounds = mesh.bounds;
            bounds.Expand(.42f);
            skin.localBounds = bounds;
            skin.quality = SkinQuality.Bone2;
            var check = new Mesh();
            skin.BakeMesh(check);
            var points = filter.sharedMesh.vertices;
            var baked = check.vertices;
            float error = 0f;
            for (int i = 0; i < points.Length; ++i) error = Mathf.Max(error, (points[i] - baked[i]).magnitude);
            Object.DestroyImmediate(check);
            if (error > .00001f || points.Length != baked.Length) throw new InvalidOperationException("Bind pose " + name);
            Debug.Log($"SUMMON BIND {name} vertices={points.Length} bindError={error} material={skin.sharedMaterial.name}");
        }
    }
}
