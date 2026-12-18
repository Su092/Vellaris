using System;
using System.IO;
using S.Battle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace S.EditorTools
{
    internal static partial class QingciWeaponMotionCheck
    {
        [MenuItem("Tools/青瓷/校验武器程序动画")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("请退出播放模式后校验。");
            var scene = EditorSceneManager.NewPreviewScene();
            try { Verify(scene); }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
            VerifyLocalTools();
            Debug.Log("QCM MOTION PASS");
        }

        static partial void VerifyLocalTools();

        static void CheckFlex(BattleHeldWeapon instance, QingciWeaponMotion motion, Mesh mesh, Vector3 origin)
        {
            var mount = new GameObject("Moving grip");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(mount, instance.gameObject.scene);
            instance.transform.SetParent(mount.transform, false);
            try
            {
                motion.Preview(0, 0, origin);
                const float dt = 1f / 60f;
                for (int i = 0; i < 9; i++)
                {
                    mount.transform.position = Vector3.right * (.032f * i);
                    motion.Tick(dt, -1, false, 0, false);
                }
                var moving = mesh.vertices;
                var port = instance.Muzzle.localPosition;
                // Sample the very same clip time without travel to isolate the secondary motion.
                motion.ResetFlex();
                motion.Tick(0, -1, false, 0, false);
                var baseline = mesh.vertices;
                float peak = 0, shaft = 0, arch = 0, flower = 0;
                for (int i = 0; i < moving.Length; i++)
                {
                    var p = baseline[i];
                    float delta = (moving[i] - p).magnitude;
                    peak = Mathf.Max(peak, delta);
                    if (p.y < .25f) shaft = Mathf.Max(shaft, delta);
                    if (p.y > .6f) arch = Mathf.Max(arch, delta);
                    if (p.y < .54f && p.y > .43f && p.z > .06f) flower = Mathf.Max(flower, delta);
                }
                if (!float.IsFinite(peak) || peak < .0004f || peak > .095f)
                    throw new InvalidDataException($"{instance.name} invalid secondary motion {peak}");
                if (instance.Frame != S.Core.Part.LilyBellStaffFrame) return;
                float lip = Vector3.Distance(port, instance.Muzzle.localPosition);
                if (shaft > .00001f || arch < .005f || flower < .005f || lip < .005f)
                    throw new InvalidDataException("Lily bell lost stem, grip or muzzle binding");
                Debug.Log($"LILY FLEX shaft={shaft:F5} arch={arch:F5} flower={flower:F5} muzzle={lip:F5}");
            }
            finally
            {
                instance.transform.SetParent(null, false);
                Object.DestroyImmediate(mount);
            }
        }

        static void Verify(UnityEngine.SceneManagement.Scene scene)
        {
            var frames = new System.Collections.Generic.HashSet<S.Core.Part>();
            foreach (var path in Directory.GetFiles("Assets/_Game/Res/Model/Prefabs","Battle_Prefab_*.prefab"))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!prefab || !prefab.TryGetComponent<BattleHeldWeapon>(out var template)) continue;
                if (!frames.Add(template.Frame)) throw new InvalidDataException("Duplicate weapon " + path);
                var instance = (BattleHeldWeapon)Object.Instantiate(template, scene);
                try
                {
                    var filter = instance.GetComponentInChildren<MeshFilter>();
                    var original = filter.sharedMesh;
                    var materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
                    bool conch = template.Frame == S.Core.Part.ButterflyConchFrame;
                    if (materials.Length != original.subMeshCount || (conch && materials.Length != 2))
                        throw new InvalidDataException(path + " material slots");
                    foreach (var material in materials)
                        if (!material) throw new InvalidDataException(path + " missing material");
                    var data = (TextAsset)new SerializedObject(instance).FindProperty("motionData").objectReferenceValue;
                    if (!data || data.name != template.name.Replace("Battle_Prefab_", "Battle_Motion_")) throw new InvalidDataException(path);
                    using var motion = new QingciWeaponMotion(instance, data);
                    var mesh = filter.sharedMesh;
                    if (mesh.subMeshCount != original.subMeshCount || mesh == original || !mesh.isReadable || mesh.vertexCount < original.vertexCount)
                        throw new InvalidDataException(path);
                    for (int slot = 0; slot < original.subMeshCount; slot++)
                        if (mesh.GetIndexCount(slot) < original.GetIndexCount(slot))
                            throw new InvalidDataException(path + " incomplete submesh");
                    var rest = mesh.vertices;
                    var origin = instance.Muzzle.localPosition;
                    for (int clip = 1; clip <= 4; clip++)
                    {
                        float largest = 0;
                        for (int step = 0; step <= 60; step++)
                        {
                            motion.Preview(clip, step / 60f, origin);
                            float travel = Vector3.Distance(origin, instance.Muzzle.localPosition);
                            if (!float.IsFinite(travel) || travel > (conch ? .072f : .06f))
                                throw new InvalidDataException($"{path} muzzle {clip}/{step} {travel}");
                            var p = mesh.vertices;
                            for (int j = 0; j < p.Length; j++)
                            {
                                if (!float.IsFinite(p[j].sqrMagnitude) || !mesh.bounds.Contains(p[j]))
                                    throw new InvalidDataException($"{path} pose {clip}/{step} at {p[j]}");
                                largest = Mathf.Max(largest, (p[j]-rest[j]).sqrMagnitude);
                            }
                        }
                        if (largest < 1e-7f) throw new InvalidDataException($"{path} inactive curve {clip}");
                    }
                    CheckFlex(instance, motion, mesh, origin);
                    for (int i = 0; i < 360; i++)
                    {
                        if (i < 60 && i % 5 == 0) motion.Fire(false, true);
                        if (i == 174) motion.Fire(false, false);
                        if (i == 258) motion.Fire(true, false);
                        motion.Tick(1/60f, i >= 120 && i < 174 ? (i - 120) / 54f : -1,
                            i >= 180 && i < 258, Mathf.Clamp01((i-180)/60f), i >= 258 && i < 330);
                        instance.AlignGrip();
                        if (!float.IsFinite(instance.MuzzlePosition.sqrMagnitude)) throw new Exception(path);
                    }
                    Debug.Log($"QCM {template.name} {mesh.vertexCount} vertices, 4 curves, 360 runtime steps");
                }
                finally { Object.DestroyImmediate(instance.gameObject); }
            }
            if (frames.Count != 12) throw new Exception($"Expected 12 procedural weapons, found {frames.Count}");
        }
    }
}
