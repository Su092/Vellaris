using S.Core;
using UnityEngine;
using UnityEngine.Pool;

namespace S.Battle
{
    public sealed class InstrumentProjectile : MonoBehaviour
    {
        HornWave horn;
        MeshRenderer surface;
        MeshFilter mesh;
        BattleSession session;

        internal static ObjectPool<InstrumentProjectile> CreatePool(Material material)
        {
            InstrumentProjectile Create()
            {
                var go = new GameObject("Instrument projectile", typeof(MeshFilter), typeof(MeshRenderer));
                var surface = go.GetComponent<MeshRenderer>();
                surface.sharedMaterial = material;
                var projectile = go.AddComponent<InstrumentProjectile>();
                projectile.surface = surface;
                projectile.mesh = go.GetComponent<MeshFilter>();
                return projectile;
            }
            return new ObjectPool<InstrumentProjectile>(Create, p => p.gameObject.SetActive(true),
                p => p.gameObject.SetActive(false), p => Destroy(p.gameObject));
        }

        internal void Launch(BattleSession owner, InstrumentRound ammo, Shot fired, Vector3 start, Vector3 direction)
        {
            session = owner;
            mesh.sharedMesh = ammo.flight;
            transform.SetPositionAndRotation(start, Quaternion.LookRotation(direction));
            var hornRound = ammo as HornRound;
            surface.sharedMaterial = hornRound && hornRound.flightMaterial ? hornRound.flightMaterial : owner.white;
            surface.SetPropertyBlock(null);
            horn ??= new HornWave();
            horn.Begin(owner, ammo, fired, surface);
        }

        internal static void Burst(BattleSession game, InstrumentRound round, Shot shot, Vector3 point, Vector3 outward)
        {
            game.InstrumentImpacts.Get().Play(game, round, point, outward, shot.Area);
        }

        void Update()
        {
            if (!session) { Destroy(gameObject); return; }
            if (session.Playing && horn.Advance(Time.deltaTime)) session.InstrumentShots.Release(this);
        }

        void OnDestroy() => horn?.Dispose();
    }
}
