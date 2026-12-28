using UnityEngine;
using UnityEngine.Pool;

namespace S.Battle
{
    public sealed class InstrumentImpact : MonoBehaviour
    {
        MeshFilter mesh;
        MeshRenderer halo, flashRenderer;
        bool hornEcho;
        MaterialPropertyBlock echoProperties;
        MaterialPropertyBlock haloProperties;
        internal enum TwinEvent { Direct = 1, Link, Resonance }
        static Mesh twinQuad;
        static readonly int TwinHit = Shader.PropertyToID("_TwinHit");
        MaterialPropertyBlock twinProperties;
        Vector4 twinState;
        bool twin;
        BattleEnemy receiver;
        int receiverGeneration;
        Transform contactAnchor;
        Vector3 localPoint;
        Quaternion localRotation;
        static readonly int FocusHit = Shader.PropertyToID("_FocusHit");
        static readonly int WallBreak = Shader.PropertyToID("_WallBreak");
        static readonly int Phase = Shader.PropertyToID("_Phase");
        BattleSession session;
        float elapsed, duration, extent;

        internal static ObjectPool<InstrumentImpact> CreatePool(Material material)
        {
            InstrumentImpact Create()
            {
                var go = new GameObject("Instrument impact");
                var flash = new GameObject("Impact mesh", typeof(MeshFilter), typeof(MeshRenderer));
                flash.transform.SetParent(go.transform, false);
                flash.GetComponent<MeshRenderer>().sharedMaterial = material;
                var fx = go.AddComponent<InstrumentImpact>();
                fx.flashRenderer = flash.GetComponent<MeshRenderer>();
                fx.mesh = flash.GetComponent<MeshFilter>();
                return fx;
            }
            return new ObjectPool<InstrumentImpact>(Create, fx => fx.gameObject.SetActive(true),
                fx => fx.gameObject.SetActive(false), fx => Destroy(fx.gameObject));
        }

        internal void PlayHornBreak(BattleSession owner, InstrumentRound horn, Vector3 point, Vector3 normal, float radius)
        {
            var state = Random.state;
            Play(owner, horn, point, normal, radius / Mathf.Max(.001f, horn.impactSize));
            Random.state = state;
            if (!hornEcho) return;
            duration = .18f;
            echoProperties.SetFloat(WallBreak, 1f);
            flashRenderer.SetPropertyBlock(echoProperties);
        }

        internal void PlayTwin(BattleSession owner, TwinEvent kind, Vector3 point, Vector3 normal,
            BattleEnemy follow, Transform anchor, bool ivory, bool otherIvory)
        {
            session = owner;
            elapsed = 0;
            twin = true;
            hornEcho = false;
            if (halo) halo.enabled = false;
            if (!twinQuad) twinQuad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            mesh.sharedMesh = twinQuad;
            mesh.transform.localScale = Vector3.one;
            flashRenderer.sharedMaterial = owner.AmmoArt.TwinImpact;
            duration = kind == TwinEvent.Resonance ? .31f : kind == TwinEvent.Link ? .19f : .21f;
            extent = kind == TwinEvent.Resonance ? 1.46f : kind == TwinEvent.Link ? .81f : .68f;
            if (twinProperties == null) twinProperties = new MaterialPropertyBlock();
            twinState = new Vector4(0f, ivory ? 1f : 0f, otherIvory ? 1f : 0f, (float)kind);
            twinProperties.SetVector(TwinHit, twinState);
            flashRenderer.SetPropertyBlock(twinProperties);

            // Surface splashes lie flat. Enemy contacts face the viewer and track the sampled bone.
            receiver = follow && follow.Hp > 0f ? follow : null;
            float turn = 17f * Mathf.Sin(Time.time * 9f + point.x * 3f + point.z);
            localRotation = Quaternion.AngleAxis(turn, Vector3.forward);
            var facing = follow ? owner.eyes.transform.rotation : Quaternion.FromToRotation(Vector3.forward, normal);
            var offset = follow ? (owner.eyes.transform.position - point).normalized * .046f : normal * .026f;
            // Centre the burst on the descending orb where its lower edge touches the crown.
            if (kind == TwinEvent.Resonance) offset += Vector3.up * .16f;
            transform.SetPositionAndRotation(point + offset, facing * localRotation);
            transform.localScale = Vector3.one * extent;
            session.AmmoArt.Brush.Contact(transform.position, 0f, kind == TwinEvent.Resonance);
            if (receiver)
            {
                receiverGeneration = receiver.SpawnVersion;
                contactAnchor = anchor ? anchor : receiver.transform;
                localPoint = contactAnchor.InverseTransformPoint(transform.position);
            }
        }

        internal void Play(BattleSession owner, InstrumentRound round, Vector3 point, Vector3 normal, float scale, BattleEnemy follow = null)
        {
            twin = false;
            session = owner;
            elapsed = 0;
            mesh.sharedMesh = round.impact;
            extent = round.impactSize * scale;
            var horn = round as HornRound;
            hornEcho = horn && horn.contactMaterial;
            flashRenderer.sharedMaterial = hornEcho ? horn.contactMaterial : owner.white;
            if (hornEcho)
            {
                if (echoProperties == null) echoProperties = new MaterialPropertyBlock();
                echoProperties.SetFloat(WallBreak, 0f);
                echoProperties.SetFloat(Phase, 0f);
            }
            flashRenderer.SetPropertyBlock(hornEcho ? echoProperties : null);
            var focus = round as FocusRound;
            bool resonance = focus && focus.impactHaloMaterial;
            if (resonance) extent *= .68f;
            if (resonance)
            {
                if (!halo)
                {
                    var wave = new GameObject("Resonance rings", typeof(MeshFilter), typeof(MeshRenderer));
                    wave.transform.SetParent(transform, false);
                    wave.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    wave.transform.localScale = Vector3.one * 4.4f;
                    wave.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                    halo = wave.GetComponent<MeshRenderer>();
                    halo.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    haloProperties = new MaterialPropertyBlock();
                }
                halo.sharedMaterial = focus.impactHaloMaterial;
                haloProperties.Clear();
                haloProperties.SetFloat(FocusHit, 1f);
                haloProperties.SetFloat(Phase, 0f);
                halo.SetPropertyBlock(haloProperties);
            }
            if (halo) halo.enabled = resonance;
            duration = hornEcho ? .32f : resonance ? .15f : .19f;
            transform.SetPositionAndRotation(point + normal * .012f, Quaternion.FromToRotation(Vector3.up, normal)
                * Quaternion.Euler(0, Random.Range(0, 360), 0));
            receiver = (resonance || hornEcho) && follow && follow.Hp > 0f ? follow : null;
            if (receiver)
            {
                receiverGeneration = receiver.SpawnVersion;
                contactAnchor = receiver.transform;
                localPoint = contactAnchor.InverseTransformPoint(transform.position);
                localRotation = Quaternion.Inverse(contactAnchor.rotation) * transform.rotation;
            }
            transform.localScale = Vector3.one * extent;
            mesh.transform.localScale = Vector3.one * (hornEcho ? 1f : .12f);
        }

        void Update()
        {
            if (!session) { Destroy(gameObject); return; }
            if (receiver)
            {
                if (receiver.gameObject.activeInHierarchy && receiver.SpawnVersion == receiverGeneration && receiver.Hp > 0f)
                    transform.SetPositionAndRotation(contactAnchor.TransformPoint(localPoint),
                        (twin ? session.eyes.transform.rotation : contactAnchor.rotation) * localRotation);
                else receiver = null;
            }
            elapsed += session.EffectDeltaTime;
            float t = elapsed / duration;
            if (t >= 1) { session.InstrumentImpacts.Release(this); return; }
            if (twin)
            {
                session.AmmoArt.Brush.Contact(transform.position, t, twinState.w == (float)TwinEvent.Resonance);
                twinState.x = t;
                twinProperties.SetVector(TwinHit, twinState);
                flashRenderer.SetPropertyBlock(twinProperties);
                return;
            }
            float radius = Mathf.Lerp(.12f, 1, Mathf.Sin(Mathf.PI * Mathf.Sqrt(t)));
            if (hornEcho)
            {
                echoProperties.SetFloat(Phase, t);
                flashRenderer.SetPropertyBlock(echoProperties);
            }
            else mesh.transform.localScale = Vector3.one * radius;
            if (halo && halo.enabled)
            {
                haloProperties.SetFloat(Phase, t);
                halo.SetPropertyBlock(haloProperties);
            }
        }
    }
}
