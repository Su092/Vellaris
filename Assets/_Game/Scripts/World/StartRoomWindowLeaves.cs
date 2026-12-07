using UnityEngine;

namespace S.World
{
    public sealed class StartRoomWindowLeaves : MonoBehaviour
    {
        [SerializeField] MeshFilter[] fronds;
        [SerializeField] bool hangingVines;
        // Center of the clear lower pane, in cabinet-local coordinates.
        [SerializeField] Vector3 passage;
        GameObject leaf;
        MeshFilter surface;
        MeshRenderer leafRenderer;
        Vector3 takeoff;
        Quaternion restRotation;
        Vector3 meshCenter;
        float meshScale;
        int emission;
        float age;
        const float FlightTime = 4.1f;

        void Awake()
        {
            leaf = new GameObject(hangingVines ? "Falling vine leaf" : "Drifting fern leaf");
            leaf.transform.SetParent(transform, false);
            surface = leaf.AddComponent<MeshFilter>();
            leafRenderer = leaf.AddComponent<MeshRenderer>();
            leafRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            age = hangingVines ? .35f * FlightTime : 0f;
        }

        void Start()
        {
            BeginFlight();
        }

        void BeginFlight()
        {
            var frond = fronds[emission];
            var mesh = frond.sharedMesh;
            var bounds = mesh.bounds;
            surface.sharedMesh = mesh;
            leafRenderer.sharedMaterials = frond.GetComponent<MeshRenderer>().sharedMaterials;
            meshCenter = bounds.center;
            takeoff = transform.InverseTransformPoint(frond.transform.TransformPoint(bounds.center));
            restRotation = Quaternion.Inverse(transform.rotation) * frond.transform.rotation;
            meshScale = (hangingVines ? .115f : .09f) / Mathf.Max(.001f, bounds.size.magnitude);
        }

        void LateUpdate()
        {
            age += Time.deltaTime;
            if (age >= FlightTime)
            {
                emission = (emission + 1) % fronds.Length;
                age %= FlightTime;
                BeginFlight();
            }
            float t = age / FlightTime;
            float flutter = Mathf.Sin(t * 5f * Mathf.PI + emission) * Mathf.Sin(t * Mathf.PI);
            Vector3 center = hangingVines ? FallingVinePath(t, flutter) : FernPath(t, flutter);
            Quaternion turn = Quaternion.Euler(28f * flutter, 145f * t, 80f * t + 23f * flutter) * restRotation;
            float visible = Mathf.SmoothStep(0f, 1f, t / .09f)
                * Mathf.SmoothStep(0f, 1f, (1f - t) / .16f);
            float size = meshScale * visible;
            leaf.transform.SetLocalPositionAndRotation(center - turn * (meshCenter * size), turn);
            leaf.transform.localScale = Vector3.one * size;
        }

        Vector3 FallingVinePath(float t, float flutter)
        {
            // Flutter on the room side until the leaf has cleared the crossbar.
            float outward = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.48f, 1f, t));
            return takeoff + new Vector3(1.1f * outward - .09f * Mathf.Sin(Mathf.PI * t),
                -1.28f * t + .032f * flutter, .12f * flutter);
        }

        Vector3 FernPath(float t, float flutter)
        {
            // Dip beside the fern, catch the updraft before the sill, then
            // drift down outside. The crossing stays below the horizontal bar.
            float lift = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.12f, .55f, t));
            Vector3 center = Vector3.Lerp(takeoff, passage, lift);
            center.x = Mathf.Lerp(takeoff.x, passage.x + 1.45f, t * t);
            center.y += -.085f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / .25f))
                - .36f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.76f, 1f, t)) + .045f * flutter;
            center.z += .08f * flutter;
            return center;
        }
    }
}
