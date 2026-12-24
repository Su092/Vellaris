using UnityEngine;

namespace S.Battle
{
    public sealed class WaterDropRound : InstrumentRound
    {
        [SerializeField] Mesh[] sprayVariants, stainVariants;
        [SerializeField] Mesh fanSpray, streakStain;

        internal void Splash(BattleSession session, RaycastHit hit, Vector3 incoming, float radius, Material pigment, float sizeMultiplier = 1f, bool dew = false)
        {
            var tangent = Vector3.ProjectOnPlane(incoming.normalized, hit.normal);
            float bias = Mathf.SmoothStep(0f, 1f, tangent.magnitude);
            bool enemy = hit.collider.gameObject.layer == BattleSession.EnemyLayer;
            // Keep the burst near the hit point even on grazing hits against a moving enemy.
            if (dew && enemy) bias *= .35f;
            var spray = PickMesh(sprayVariants, fanSpray, bias);
            var stain = enemy ? null : PickMesh(stainVariants, streakStain, bias);
            float extent = Mathf.Clamp(radius * 4.4f, .29f, .78f) * sizeMultiplier;
            session.ImpactSplashes.Get().Burst(session, hit.point, hit.normal, tangent, bias, extent, pigment, spray, stain, dew: dew);
        }

        static Mesh PickMesh(Mesh[] radial, Mesh directional, float bias)
        {
            if (directional && Random.value < bias / (radial.Length + 1f)) return directional;
            return radial[Random.Range(0, radial.Length)];
        }
    }
}
