using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    internal sealed class ButterflyEffects
    {
        sealed class Bloom
        {
            internal MeshRenderer surface;
            internal float age, size;
        }

        static readonly int Wing = Shader.PropertyToID("_Wing");
        readonly List<Bloom> blooms = new List<Bloom>();
        readonly MaterialPropertyBlock pose = new MaterialPropertyBlock();
        readonly Transform root;
        readonly Mesh fold, open;
        readonly Material glaze;

        internal ButterflyEffects(Transform parent, Mesh closed, Mesh spread, Material material)
        {
            root = parent;
            fold = closed;
            open = spread;
            glaze = material;
        }

        internal void Bind(MeshFilter model, Renderer surface, bool child)
        {
            model.sharedMesh = child ? open : fold;
            surface.sharedMaterial = glaze;
            surface.transform.localScale *= child ? 1.38f : 1.16f;
        }

        void Apply(Renderer surface, float angle, float spread, float alpha, float bank)
        {
            pose.SetVector(Wing, new Vector4(angle, spread, alpha, bank));
            surface.SetPropertyBlock(pose);
        }

        internal void Fly(Renderer surface, bool child, int index, float time, float left, int variant)
        {
            float phase = variant * .85f + time * (1f + .09f * variant) * (child ? 35f + index * .8f : 43f) + index * 2.4f;
            float beat = (1f + variant * .19f) * Mathf.Sin(phase + .26f * Mathf.Sin(phase));
            float bank = Mathf.Sin(time * 11f + variant * .65f + index * 2.4f) * (child ? .29f : .14f);
            float angle = child ? .32f + .79f * beat : .1f + .13f * beat;
            float growth = Mathf.SmoothStep(0f, 1f, (time - ButterflyFlight.RiseTime) / .12f);
            if (child) angle = Mathf.Lerp(.96f, angle, growth);
            Apply(surface, angle, child ? 1f + growth : 0f, child ? Mathf.SmoothStep(0f, 1f, left / .15f) : 1f, bank);
        }

        internal void BloomAt(Vector3 point, Vector3 direction, float radius)
        {
            Bloom item = null;
            foreach (var b in blooms)
                if (!b.surface.enabled) { item = b; break; }
            if (item == null)
            {
                var go = new GameObject("Conch bloom");
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = open;
                var surface = go.AddComponent<MeshRenderer>();
                surface.sharedMaterial = glaze;
                surface.shadowCastingMode = ShadowCastingMode.Off;
                surface.receiveShadows = false;
                item = new Bloom { surface = surface };
                blooms.Add(item);
            }
            item.age = 0f;
            item.size = radius * 2.4f;
            item.surface.transform.SetPositionAndRotation(point, Quaternion.LookRotation(direction));
            item.surface.enabled = true;
            Spread(item);
        }

        void Spread(Bloom b)
        {
            float t = Mathf.Clamp01(b.age / .1f);
            float ease = (1f - t) * (1f - t);
            b.surface.transform.localScale = Vector3.one * (b.size * (1f - .46f * ease));
            Apply(b.surface, 0f, 1f, (1f - t) * .82f, 0f);
        }

        internal void Tick(float dt)
        {
            foreach (var b in blooms)
            {
                if (!b.surface.enabled) continue;
                b.age += dt;
                if (b.age >= .1f) b.surface.enabled = false;
                else Spread(b);
            }
        }

        internal void Dispose()
        {
            foreach (var b in blooms)
                if (b.surface) Object.Destroy(b.surface.gameObject);
            blooms.Clear();
        }
    }
}
