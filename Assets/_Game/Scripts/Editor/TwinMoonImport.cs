using System;
using UnityEditor;
using UnityEngine;
using S.Battle;

// Build the travelling waves once, in the asset's bind pose, so all instances
// can share the same skinned mesh. Never touch the death-burst renderer.
sealed class TwinMoonImport : AssetPostprocessor
{
    const string Model = "Assets/_Game/Res/Model/Enemies/Battle_Model_TwinMoon.fbx";
    public override uint GetVersion() => 2;

    void OnPostprocessModel(GameObject root)
    {
        if (assetPath != Model) return;
        var skin = root.transform.Find("Body").GetComponent<SkinnedMeshRenderer>();
        var mesh = skin.sharedMesh;
        var bones = skin.bones;
        int upper = Array.FindIndex(bones, b => b.name == "Upper");
        int lower = Array.FindIndex(bones, b => b.name == "Lower");
        int core = Array.FindIndex(bones, b => b.name == "Core");
        if (upper < 0 || lower < 0 || core < 0)
            throw new InvalidOperationException("TwinMoon requires Upper, Lower and Core");

        var toRoot = root.transform.worldToLocalMatrix * skin.transform.localToWorldMatrix;
        var toLocal = toRoot.inverse;
        var points = mesh.vertices;
        var normals = mesh.normals;
        var weights = mesh.boneWeights;
        for (int i = 0; i < points.Length; ++i)
        {
            // Each wisp is a detached island. Some of its inner edge has a
            // stronger Core influence than Upper, which pins it during a turn.
            var w = weights[i];
            int bone = w.boneIndex0;
            if (bone == core && w.weight1 > 0f) bone = w.boneIndex1;
            weights[i] = new BoneWeight { boneIndex0 = bone, weight0 = 1f };
        }
        mesh.boneWeights = weights;

        var offsets = new Vector3[points.Length];
        var normalOffsets = new Vector3[points.Length];
        for (int k = 0; k < MoonFlow.Channels.Length; ++k)
        {
            for (int i = 0; i < points.Length; ++i)
            {
                int bone = weights[i].boneIndex0;
                int side = bone == upper ? 1 : bone == lower ? -1 : 0;
                Vector3 Delta(Vector3 v) => toLocal.MultiplyVector(
                    Offset(toRoot.MultiplyPoint3x4(v), side, k));

                offsets[i] = Delta(points[i]);
                normalOffsets[i] = Vector3.zero;
                if (offsets[i].sqrMagnitude < 1e-14f) continue;
                // Differentiate along the original tangent plane. This keeps
                // split normals and UV seams intact as a crest rolls past.
                var n = normals[i];
                var t = Vector3.Cross(n, Mathf.Abs(n.y) > .9f ? Vector3.right : Vector3.up).normalized;
                var b = Vector3.Cross(n, t);
                float h = .001f / toRoot.MultiplyVector(t).magnitude;
                Vector3 Slope(Vector3 dir) => dir + (Delta(points[i] + dir * h) - Delta(points[i] - dir * h)) / (2 * h);
                normalOffsets[i] = Vector3.Cross(Slope(t), Slope(b)).normalized - n;
            }
            mesh.AddBlendShapeFrame(MoonFlow.Channels[k], 100f, offsets, normalOffsets, null);
        }
        var bounds = skin.localBounds;
        bounds.Expand(.4f);
        skin.localBounds = bounds;
    }

    static Vector3 Offset(Vector3 p, int side, int channel)
    {
        float phase = (channel & 1) * (.5f * Mathf.PI);
        if (side == 0)
        {
            // Fade in below the cheek. The narrow end lags the neck by
            // slightly over half a cycle, curling back on itself in depth.
            if (channel < 4 || p.y >= .415f) return Vector3.zero;
            float u = Mathf.InverseLerp(.415f, .142f, p.y);
            float bend = u * u * (2f - u);
            if (channel == 7) return new Vector3(.017f, -.058f, .01f) * bend;
            if (channel == 6) return new Vector3(.022f, .035f, -.128f) * bend;
            float a = phase - 3.85f * u;
            return bend * new Vector3(.108f * Mathf.Sin(a), .021f * Mathf.Cos(a), .063f * Mathf.Cos(a));
        }
        if (channel >= 4 && channel != 7) return Vector3.zero;

        var radial = new Vector3(p.x, p.y - .477f, 0f);
        float angle = Mathf.Atan2(side * radial.y, side * radial.x);
        float arc = side > 0 ? (angle + .995f) / 3.19f : (angle + .22f) / 1.96f;
        float end = Mathf.Pow(Mathf.Abs(2f * arc - 1f), 2f);
        float rim = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.27f, .53f, radial.magnitude));
        var outwards = radial.normalized;
        // Keep the inner curl clear of the face even at the trough of the wave.
        if (channel == 7)
            return outwards * (.016f + (1f - rim) * (side > 0 ? .043f : .02f) + .037f * end);
        var along = new Vector3(-outwards.y, outwards.x, 0f);
        // Broad rolls carry the silhouette, a finer ripple runs over the
        // outside edge. Phase depends on arc length, never on vertex order.
        float a1 = phase + angle * 3.1f + side * 1.26f;
        if (channel < 2)
            return outwards * ((.023f + .029f * rim + .030f * end) * Mathf.Sin(a1))
                + along * ((.018f + .046f * end) * Mathf.Cos(a1))
                + Vector3.forward * ((.04f + .038f * end) * Mathf.Sin(a1 + 1.2f));
        float a2 = phase + angle * 6.1f - side * .72f;
        return (outwards * Mathf.Sin(a2) + Vector3.forward * Mathf.Cos(a2))
            * (.007f + .014f * rim + .012f * end);
    }
}
