using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.Rendering;

namespace S.Battle
{
    public sealed class BattleImpactSplash : MonoBehaviour
    {
        const float CrownTime = .065f;
        const float SprayTime = .18f;
        const float SettleTime = .35f;
        const float Lifetime = .54f;

        SkinnedMeshRenderer droplets, stain;
        BattleSession session;
        float age, size, directionBias, durationScale;
        Vector3 spreadScale;

        static SkinnedMeshRenderer AddSurface(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var renderer = go.AddComponent<SkinnedMeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var block = new MaterialPropertyBlock();
            block.SetFloat("_SplashEffect", 1f);
            renderer.SetPropertyBlock(block);
            return renderer;
        }

        internal static ObjectPool<BattleImpactSplash> CreatePool()
        {
            BattleImpactSplash Create()
            {
                var go = new GameObject("Ink impact");
                var effect = go.AddComponent<BattleImpactSplash>();
                effect.droplets = AddSurface(go.transform, "Airborne droplets");
                effect.stain = AddSurface(go.transform, "Contact stain");
                return effect;
            }
            return new ObjectPool<BattleImpactSplash>(Create, s => s.gameObject.SetActive(true),
                s => s.gameObject.SetActive(false), s => Destroy(s.gameObject), maxSize: 48);
        }

        static void Bind(SkinnedMeshRenderer surface, Mesh mesh, Material pigment)
        {
            surface.sharedMesh = mesh;
            surface.localBounds = mesh.bounds;
            surface.sharedMaterial = pigment;
        }

        internal void Burst(BattleSession owner, Vector3 point, Vector3 normal, Vector3 tangent,
            float bias, float extent, Material pigment, Mesh sprayMesh, Mesh stainMesh, float duration = 1f)
        {
            session = owner;
            age = 0f;
            size = extent;
            durationScale = duration;
            directionBias = bias;
            spreadScale = new Vector3(1f - .42f * bias, 1f - .38f * bias, 1f + .52f * bias);
            var rotation = tangent.sqrMagnitude > .000001f
                ? Quaternion.LookRotation(tangent, normal)
                : Quaternion.FromToRotation(Vector3.up, normal);
            // Keep the parent aligned with the surface tangent. Only the pattern rotates within it.
            float yawRange = Mathf.Lerp(180f, 10f, bias);
            droplets.transform.localRotation = Quaternion.Euler(0f, Random.Range(-yawRange, yawRange), 0f);
            transform.SetPositionAndRotation(point + normal * .006f, rotation);
            droplets.enabled = true;
            Bind(droplets, sprayMesh, pigment);
            stain.enabled = stainMesh != null;
            if (stain.enabled)
            {
                Bind(stain, stainMesh, pigment);
                stain.transform.localRotation = Quaternion.Euler(0f, Random.Range(-yawRange, yawRange), 0f);
            }
            SetPose();
        }

        void Update()
        {
            if (!session) { Destroy(gameObject); return; }
            age += session.EffectDeltaTime / durationScale;
            if (age >= (stain.enabled ? Lifetime : SettleTime)) { session.ImpactSplashes.Release(this); return; }
            SetPose();
        }

        void SetPose()
        {
            float open = Mathf.SmoothStep(0f, 1f, age / CrownTime);
            float scatter = Mathf.SmoothStep(0f, 1f, (age - CrownTime) / (SprayTime - CrownTime));
            float fall = Mathf.SmoothStep(0f, 1f, (age - SprayTime) / (SettleTime - SprayTime));
            droplets.enabled = age < SettleTime;
            if (droplets.enabled)
            {
                float travel = .32f * open + .70f * scatter + .18f * fall;
                droplets.transform.localPosition = Vector3.forward * (travel * directionBias);
                ApplyPose(droplets, open, scatter, fall);
            }
            if (stain.enabled)
            {
                stain.transform.localPosition = Vector3.forward * ((.18f * open + .16f * scatter) * directionBias);
                ApplyPose(stain, open, scatter, fall);
            }
            float shrink = Mathf.SmoothStep(1f, 0f, (age - SettleTime) / (Lifetime - SettleTime));
            transform.localScale = spreadScale * (size * shrink);
        }

        static void ApplyPose(SkinnedMeshRenderer renderer, float open, float scatter, float fall)
        {
            // All variant meshes share the same ordered crown, spray and terminal poses.
            renderer.SetBlendShapeWeight(0, (open - scatter) * 100f);
            renderer.SetBlendShapeWeight(1, (scatter - fall) * 100f);
            renderer.SetBlendShapeWeight(2, fall * 100f);
        }
    }
}
