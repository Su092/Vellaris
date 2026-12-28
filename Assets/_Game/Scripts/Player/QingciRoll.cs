using System.Collections.Generic;
using S.Core;
using S.Battle;
using UnityEngine;

namespace S.Player
{
    // A render-only shell. The controller, eye and gameplay transforms never roll.
    internal sealed class QingciRoll
    {
        internal const float UnfoldAt = .845f;
        const float WobbleFrequency = .30f;
        readonly float radius, capsuleRadius;
        readonly MeshCollider groundMesh;
        readonly Collider[] nearby = new Collider[8];
        float clearance;
        readonly Transform model, squash, shell;
        readonly SkinnedMeshRenderer skin;
        readonly MeshRenderer ball;
        readonly Mesh mesh;
        readonly Vector3[] profile;
        readonly Vector3 feet, baseScale;
        Renderer[] accessories;
        Quaternion spin;
        float previousTime, wobbleTravel, phase;
        bool altered, concealed;
        public float AccessoryScale { get; private set; } = 1f;
        public bool Concealed => concealed;
        public bool Altered => altered;

        public QingciRoll(CharacterController controller, Transform model, SkinnedMeshRenderer skin, Vector3 feet, MeshCollider terrain)
        {
            var player = controller.transform;
            capsuleRadius = controller.radius;
            radius = .43f * capsuleRadius / .34f;
            groundMesh = terrain;
            clearance = radius * 1.22f;
            this.model = model;
            this.skin = skin;
            this.feet = feet;
            baseScale = model.localScale;
            squash = new GameObject("Qingci roll squash").transform;
            squash.SetParent(player, false);
            shell = new GameObject("Qingci curled up").transform;
            shell.SetParent(squash, false);
            shell.gameObject.layer = skin.gameObject.layer;
            mesh = CreateShell(out profile);
            shell.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            ball = shell.gameObject.AddComponent<MeshRenderer>();
            ball.sharedMaterial = skin.sharedMaterial;
            ball.enabled = false;
        }

        public void BindAccessories(GameObject instance)
        {
            accessories = instance.GetComponentsInChildren<Renderer>(true);
            SetConcealed(concealed);
        }

        void SetConcealed(bool value)
        {
            concealed = value;
            foreach (var r in accessories)
                if (r) r.forceRenderingOff = value;
        }

        public void Restore()
        {
            if (!altered) return;
            model.localScale = baseScale;
            model.localPosition = feet;
            altered = false;
        }

        static float Ease(float a, float b, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        // Sample after the normal pose and its attachment transforms are resolved.
        public void Show(float remaining, Vector3 velocity, float dt, bool fullBody, float softness, float spinMultiplier)
        {
            bool rolling = remaining > 0f;
            if (rolling && previousTime < remaining)
            {
                var face = Vector3.ProjectOnPlane(velocity, Vector3.up);
                spin = face.sqrMagnitude > .001f ? Quaternion.LookRotation(face) : squash.parent.rotation;
                wobbleTravel = 0f;
                phase = Mathf.Repeat(phase + 2.39996f, 2f * Mathf.PI);
            }
            previousTime = remaining;
            float t = 1f - Mathf.Clamp01(remaining / PlayerDef.SprintTime);
            float fold = Ease(.012f, .14f, t) * (1f - Ease(UnfoldAt, .995f, t));
            if (rolling)
            {
                velocity.y = 0f;
                var axis = Vector3.Cross(Vector3.up, velocity);
                if (axis.sqrMagnitude > .0001f)
                {
                    float distance = axis.magnitude * dt;
                    // Slow only the oscillations. Base spin still uses the full distance.
                    wobbleTravel += distance * WobbleFrequency;
                    float rhythm = 1f + .072f * Mathf.Sin(wobbleTravel * 4.7f + phase)
                        + .035f * Mathf.Sin(wobbleTravel * 8.9f - phase);
                    float degrees = distance * Mathf.Rad2Deg * spinMultiplier * rhythm / radius;
                    spin = Quaternion.AngleAxis(degrees, axis) * spin;
                }
            }

            // Shrink attachments into the hand before the limbs disappear.
            float tuck = Ease(0f, .10f, t) * (1f - Ease(.89f, 1f, t));
            AccessoryScale = fullBody ? 1f - .95f * tuck : 1f;
            bool hide = fullBody && tuck >= .985f;
            if (hide != concealed) SetConcealed(hide);
            skin.forceRenderingOff = fullBody && fold >= .95f;
            ball.enabled = fullBody && fold > .005f;
            if (!fullBody)
            {
                // The camera refreshes the first-person hands offset each tick.
                // Lower the hands, never pitch or roll the camera.
                if (rolling) model.localPosition += new Vector3(.025f, -.145f, 0f) * fold;
                return;
            }
            if (!rolling) return;

            // Fold and unfold around the soles. No vertical lift or landing impulse.
            float y = 1f - .085f * softness * fold;
            float w = 1f / Mathf.Sqrt(y);
            model.localScale = Vector3.Scale(baseScale, new Vector3(w, y, w)) * (1f - .69f * fold);
            model.localPosition = feet;
            altered = true;

            if (!ball.enabled) return;
            // Deformation follows the same slower phase as the spin variation,
            // so pausing or pressing against a wall holds the current pose.
            float angle = wobbleTravel * spinMultiplier / radius;
            float flex = .024f * Mathf.Sin(angle * 2f + phase)
                + .009f * Mathf.Sin(angle * 3f - phase * .6f);
            float shape = 1f + fold * (.052f + softness * flex);
            float size = radius * Mathf.Sqrt(fold);
            float height = size * shape;
            float expansion = size / Mathf.Sqrt(shape);
            float breadth = expansion * (.993f + .007f * Mathf.Sin(angle + phase));
            float depth = expansion * .993f;
            var planar = Vector3.ProjectOnPlane(velocity, Vector3.up);
            if (planar.sqrMagnitude > .001f) squash.rotation = Quaternion.LookRotation(planar);
            shell.rotation = spin;

            // Align the actual lowest point of the turning shell, not the
            // nominal radius. The collision capsule and camera are untouched.
            var down = Quaternion.Inverse(spin) * Vector3.down;
            float support = 0f;
            for (int i = 0; i < profile.Length; i++)
                support = Mathf.Max(support, Vector3.Dot(down, profile[i]));
            var center = squash.parent.TransformPoint(feet + Vector3.up * (height * support));
            float reach = Mathf.Max(breadth, depth) * 1.1f;
            int count = Physics.OverlapSphereNonAlloc(center, reach + .025f, nearby,
                BattleSession.MapMask, QueryTriggerInteraction.Ignore);
            float limit = radius * 1.36f;
            for (int i = 0; i < count; ++i)
                if (nearby[i] != groundMesh)
                {
                    limit = capsuleRadius * .95f;
                    break;
                }
            clearance = Mathf.Min(limit, Mathf.MoveTowards(clearance, limit, dt * 1.4f));
            float fit = Mathf.Min(1f, clearance / reach);
            squash.localScale = new Vector3(breadth * fit, height, depth * fit);
            squash.localPosition = feet + Vector3.up * height;
            shell.localPosition = Vector3.up * (support - 1f);
        }

        public void Dispose()
        {
            if (mesh) Object.Destroy(mesh);
            if (squash) Object.Destroy(squash.gameObject);
        }

        // The rolling shell uses only the porcelain swatch of the character atlas.
        static Mesh CreateShell(out Vector3[] profile)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            Vector2 ivory = new Vector2(.01953f,.9414f);
            // The axle runs across the shoulders. Round the ends of the broad
            // back and tuck the two sides in along curved, shallow seams.
            Vector3 Surface(float latitude, float a)
            {
                float x = Mathf.Sin(latitude);
                float r = Mathf.Max(0f, Mathf.Cos(latitude));
                float seam = (Mathf.Abs(x) - .62f - .078f * Mathf.Cos(a + .46f)) / .105f;
                float fold = .029f * Mathf.Exp(-seam * seam);
                // Keep the tread round so the contact point does not introduce
                // a second bounce at full rotation speed.
                r *= 1f + .075f * x * x - fold;
                return new Vector3(x, r * Mathf.Cos(a), r * Mathf.Sin(a));
            }
            const int rings = 48, segments = 56;
            for (int row = 0; row <= rings; ++row)
            {
                float latitude = Mathf.PI * (row / (float)rings - .5f);
                for (int j = 0; j < segments; ++j)
                {
                    float a = j * (2f * Mathf.PI / segments);
                    int p = vertices.Count;
                    vertices.Add(Surface(latitude, a));
                    const float h = .001f;
                    var across = Surface(latitude + h, a) - Surface(latitude - h, a);
                    var around = Surface(latitude, a + h) - Surface(latitude, a - h);
                    var normal = Vector3.Cross(around, across) * 1000000f;
                    normals.Add(row == 0 ? Vector3.left : row == rings ? Vector3.right : normal.normalized);
                    uv.Add(ivory);
                    if (row == rings) continue;
                    int q = j + 1 < segments ? p + 1 : p + 1 - segments;
                    if (row != 0) { triangles.Add(p); triangles.Add(q); triangles.Add(p + segments); }
                    if (row != rings - 1) { triangles.Add(q); triangles.Add(q + segments); triangles.Add(p + segments); }
                }
            }
            var result = new Mesh { name = "Qingci | Curled" };
            result.SetVertices(vertices);
            result.SetNormals(normals);
            result.SetUVs(0,uv);
            result.SetTriangles(triangles,0);
            profile = vertices.ToArray();
            result.UploadMeshData(true);
            return result;
        }
    }
}
