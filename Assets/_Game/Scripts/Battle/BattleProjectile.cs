using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Pool;
using S.Core;

namespace S.Battle
{
    public sealed class BattleProjectile : MonoBehaviour
    {
        BattleSession session;
        Shot shot;
        bool friendly;
        float remaining, lifetime;
        Vector3 velocity;
        readonly PartFlight flight = new PartFlight();
        WaterDropRound payload;
        public static void Launch(BattleSession session, Vector3 start, Vector3 direction, Shot shot, bool friendly, WaterDropRound payload = null)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.Shot);
#endif
            var pool = friendly ? session.FriendlyShots : session.EnemyShots;
            var p = pool.Get();
            p.transform.SetPositionAndRotation(start, Quaternion.LookRotation(direction));
            p.transform.localScale = Vector3.one * (shot.Radius * 2f);
            p.session = session;
            p.shot = shot;
            p.payload = payload ? payload : session.WaterDrop;
            p.friendly = friendly;
            p.velocity = direction*shot.Speed + Vector3.up*3f;
            var filter = p.GetComponent<MeshFilter>();
            var surface = p.GetComponent<Renderer>();
            if (friendly && session.AmmoArt.TryFlight(shot, out var model, out var pigment))
            {
                filter.sharedMesh = model;
                surface.sharedMaterial = pigment;
            }
            else
            {
                // A special projectile can be followed by an ordinary water drop from the same pool.
                filter.sharedMesh = p.payload.flight;
                surface.sharedMaterial = friendly && !(shot.Kind == Part.Magnet && !shot.Positive)
                    ? session.white : session.black;
            }
            p.flight.Reset();
            p.remaining = shot.Range;
            p.lifetime = shot.Range/shot.Speed;
        }

        internal static ObjectPool<T> CreatePool<T>(string name, Material material, Mesh mesh = null) where T : Component
        {
            T Create()
            {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
                using var trace = new BattleFrameTrace.Span(FrameTask.OrbCreate);
#endif
                GameObject go;
                MeshRenderer renderer;
                if (mesh)
                {
                    go = new GameObject(name);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    renderer = go.AddComponent<MeshRenderer>();
                }
                else
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    go.name = name;
                    var collider = go.GetComponent<Collider>();
                    collider.enabled = false;
                    Destroy(collider);
                    renderer = go.GetComponent<MeshRenderer>();
                }
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                return go.AddComponent<T>();
            }
            return new ObjectPool<T>(Create, item => item.gameObject.SetActive(true),
                item => item.gameObject.SetActive(false), item => Destroy(item.gameObject), maxSize: 64);
        }

        internal void Retire() => (friendly ? session.FriendlyShots : session.EnemyShots).Release(this);

        void Update()
        {
            if (!session.Playing) return;
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new S.Battle.BattleFrameTrace.Span(S.Battle.FrameTask.ProjectileStep);
#endif
            float dt = Mathf.Min(lifetime,Time.deltaTime);
            Vector3 step = flight.Step(session,shot,transform.position,transform.forward,shot.Speed,dt);
            if (shot.Kind == Part.Palu && shot.Trajectory == default)
            {
                step = velocity*dt + .5f*Physics.gravity*dt*dt;
                velocity += Physics.gravity*dt;
            }
            float travel = Mathf.Min(remaining,step.magnitude);
            if (travel > 0)
            {
                Vector3 dir = step.sqrMagnitude > 1e-10f ? step.normalized : transform.forward;
                transform.rotation = Quaternion.LookRotation(dir);
                int mask = BattleSession.MapMask | (1 << (friendly ? BattleSession.EnemyLayer : BattleSession.PlayerLayer));
                if (shot.Kind == Part.Palu) mask = BattleSession.MapMask;
                if (flight.Sweep(transform.position,shot.Radius,dir,travel,mask,shot.Pierce,Contact))
                { Retire(); return; }
                transform.position += dir*travel;
            }
            remaining -= travel;
            lifetime -= dt;
            if (remaining <= 0 || lifetime <= 0) Retire();
        }

        void Contact(RaycastHit hit,Vector3 dir)
        {
            if (!friendly || (shot.Kind != Part.Gravity && (shot.Kind != Part.Palu || hit.normal.y <= .45f)))
                payload.Splash(session,hit,dir,shot.Radius,friendly && !(shot.Kind == Part.Magnet && !shot.Positive)
                    ? session.white : session.black);
            if (friendly)
            {
                hit.collider.TryGetComponent<BattleEnemy>(out var enemy);
                session.Contact(shot,enemy,hit.point,hit.normal,dir,shot.Damage);
            }
            else if (hit.collider.gameObject.layer == BattleSession.PlayerLayer) session.DamagePlayer(shot.Damage);
        }
    }
}
