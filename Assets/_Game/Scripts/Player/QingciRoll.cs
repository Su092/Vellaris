using System.Collections.Generic;
using S.Core;
using S.Battle;
using UnityEngine;

namespace S.Player
{
    // A render-only shell. The controller, eye and gameplay transforms never roll.
    internal sealed class QingciRoll
    {
        readonly float radius, capsuleRadius;
        readonly MeshCollider groundMesh;
        readonly Collider[] nearby = new Collider[8];
        float clearance;
        readonly Transform model, squash, shell;
        readonly SkinnedMeshRenderer skin;
        readonly MeshRenderer ball;
        readonly Mesh mesh;
        readonly Vector3 feet, baseScale;
        Renderer[] accessories;
        Quaternion spin;
        float previousTime, travel, phase;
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
            clearance = radius * 1.1f;
            this.model = model;
            this.skin = skin;
            this.feet = feet;
            baseScale = model.localScale;
            squash = new GameObject("Qingci roll squash").transform;
            squash.SetParent(player, false);
            shell = new GameObject("Qingci curled up").transform;
            shell.SetParent(squash, false);
            shell.gameObject.layer = skin.gameObject.layer;
            mesh = CreateShell();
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
                spin = squash.parent.rotation;
                travel = 0f;
                phase = Mathf.Repeat(phase + 2.39996f, 2f * Mathf.PI);
            }
            previousTime = remaining;
            float t = 1f - Mathf.Clamp01(remaining / PlayerDef.SprintTime);
            float fold = Ease(.012f, .14f, t) * (1f - Ease(.845f, .995f, t));
            if (rolling)
            {
                velocity.y = 0f;
                var axis = Vector3.Cross(Vector3.up, velocity);
                if (axis.sqrMagnitude > .0001f)
                {
                    float distance = axis.magnitude * dt;
                    travel += distance;
                    float rhythm = 1f + .072f * Mathf.Sin(travel * 4.7f + phase)
                        + .035f * Mathf.Sin(travel * 8.9f - phase);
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
            // Vary the profile with distance, keeping the bottom tangent to the
            // controller's ground plane throughout both transitions.
            float flex = .022f * Mathf.Sin(travel * 5.3f + phase)
                + .013f * Mathf.Sin(travel * 9.7f - phase * .6f);
            float shape = 1f - softness * (.055f + flex);
            float size = radius * Mathf.Sqrt(fold);
            float height = size * shape;
            float wide = size / Mathf.Sqrt(shape);
            // Keep the shell inside the capsule near a wall. Expand gradually on leaving it.
            var center = squash.parent.TransformPoint(feet + Vector3.up * height);
            int count = Physics.OverlapSphereNonAlloc(center, wide + .025f, nearby,
                BattleSession.MapMask, QueryTriggerInteraction.Ignore);
            float limit = radius * 1.1f;
            for (int i = 0; i < count; ++i)
                if (nearby[i] != groundMesh)
                {
                    limit = capsuleRadius * .95f;
                    break;
                }
            clearance = Mathf.Min(limit, Mathf.MoveTowards(clearance, limit, dt * 1.4f));
            wide = Mathf.Min(wide, clearance);
            squash.localScale = new Vector3(wide, height, wide);
            squash.localPosition = feet + Vector3.up * height;
            shell.rotation = spin;
        }

        public void Dispose()
        {
            if (mesh) Object.Destroy(mesh);
            if (squash) Object.Destroy(squash.gameObject);
        }

        // One shared-material draw. Sample solid porcelain and eye colours from
        // the same atlas as Qingci. Only the two eyes rotate with the plain shell.
        static Mesh CreateShell()
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            Vector2 ivory = new Vector2(.01953f,.9414f), jade = new Vector2(.04297f,.26953f);
            void Ellipsoid(Vector3 center, Vector3 radii, Vector2 colour, int rings)
            {
                int start = vertices.Count, slices = rings * 2;
                for (int row = 0; row <= rings; row++)
                {
                    float latitude = Mathf.PI * (row / (float)rings - .5f);
                    for (int j = 0; j < slices; ++j)
                    {
                        float a = 2f * Mathf.PI * j / slices;
                        var n = new Vector3(Mathf.Cos(latitude)*Mathf.Sin(a), Mathf.Sin(latitude), Mathf.Cos(latitude)*Mathf.Cos(a));
                        vertices.Add(center + Vector3.Scale(n,radii));
                        normals.Add(new Vector3(n.x/radii.x,n.y/radii.y,n.z/radii.z).normalized);
                        uv.Add(colour);
                        if (row == rings) continue;
                        int p = start + row*slices + j, q = start + row*slices + (j+1)%slices;
                        triangles.Add(p); triangles.Add(q); triangles.Add(p+slices);
                        triangles.Add(q); triangles.Add(q+slices); triangles.Add(p+slices);
                    }
                }
            }
            Ellipsoid(Vector3.zero, Vector3.one, ivory, 28);
            for (int side = -1; side <= 1; side += 2)
            {
                Ellipsoid(new Vector3(.154f*side,.055f,.981f),new Vector3(.066f,.155f,.035f),jade,10);
            }
            var result = new Mesh { name = "Qingci | Curled" };
            result.SetVertices(vertices);
            result.SetNormals(normals);
            result.SetUVs(0,uv);
            result.SetTriangles(triangles,0);
            result.UploadMeshData(true);
            return result;
        }
    }
}
