using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    // Session-owned so a pooled projectile can be fired again while its previous wake fades.
    internal sealed class TwinLeafEffects
    {
        static readonly int State = Shader.PropertyToID("_LeafState");
        readonly Material ink;
        readonly Mesh quad;
        readonly List<Wake> flying = new List<Wake>();
        readonly Stack<Wake> spare = new Stack<Wake>();
        readonly List<Burst> hits = new List<Burst>();
        readonly Stack<Burst> idle = new Stack<Burst>();

        internal TwinLeafEffects(Mesh quad, Shader shader)
        {
            this.quad = quad;
            ink = new Material(shader) { name = "双旋叶釉彩" };
        }

        internal sealed class Wake
        {
            const int Capacity = 48;
            const float Duration = .12f;
            readonly Vector3[] points = new Vector3[Capacity];
            readonly float[] times = new float[Capacity];
            readonly LineRenderer line;
            readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
            int count, index;
            float now, end;
            bool finished;
            Vector3 root;
            const float FlexCyclesPerSecond = 3f;
            static readonly Quaternion FlightFrame = Quaternion.LookRotation(Vector3.forward, Vector3.left);
            static readonly int Flex = Shader.PropertyToID("_LeafFlex");
            readonly MaterialPropertyBlock flex = new MaterialPropertyBlock();
            Renderer blade;
            Vector3 tip;
            float flexPhase, flexRate;

            internal Wake(Material material)
            {
                line = new GameObject("双旋叶尾迹").AddComponent<LineRenderer>();
                line.sharedMaterial = material;
                line.useWorldSpace = true;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.numCornerVertices = 0;
                line.numCapVertices = 2;
                line.textureMode = LineTextureMode.Stretch;
                line.widthCurve = new AnimationCurve(
                    new Keyframe(0f, 0f, .9f, .9f),
                    new Keyframe(.35f, .49f, 1.55f, 1.55f),
                    new Keyframe(.76f, 1f, 0f, 0f),
                    new Keyframe(1f, .63f, -1.6f, -1.6f));
            }

            internal void Reset(Vector3 start, int leaf)
            {
                index = leaf;
                root = leaf == 0 ? new Vector3(.97f,-.30f,.04f) : new Vector3(.93f,-.21f,.04f);
                // Outermost -X vertex of each imported leaf, in mesh space.
                tip = leaf == 0 ? new Vector3(-1.05540f, .44576f, -.00538f)
                                : new Vector3(-1.01308f, .35406f, -.00615f);
                count = 0;
                now = 0f;
                finished = false;
                line.positionCount = 0;
                line.enabled = false;
                line.gameObject.SetActive(true);
                Sample(start);
            }

            internal void Bind(Renderer surface, Quaternion orbit, int variant)
            {
                blade = surface;
                flexPhase = variant * 40f;
                flexRate = FlexCyclesPerSecond * (1f + .12f * variant);
                // Allow for the tip's lateral sweep without changing the shot's collision radius.
                blade.localBounds = new Bounds(Vector3.zero, new Vector3(2.15f, 1.60f, 1.60f));
                Pose(0f, orbit);
            }

            internal void Pose(float age, Quaternion orbit)
            {
                // Keep the original flex timing without spinning the tips outward.
                float sign = index == 0 ? 1f : -1f;
                float phase = (flexPhase + sign * age * flexRate * 360f + (index == 0 ? -24f : 82f)) * Mathf.Deg2Rad;
                float onset = Mathf.SmoothStep(0f, 1f, age * 18f);
                float twist = -sign * (.59f + .31f * Mathf.Cos(phase));
                float tipBend = .16f * Mathf.Sin(phase - sign * .8f);
                float tipSweep = -.13f * sign * Mathf.Cos(phase - sign * .5f);
                float cup = .115f * Mathf.Sin(phase);
                var state = new Vector4(twist, tipBend, tipSweep, cup) * onset;
                // Match LeafFlex in the plane perpendicular to the mesh's long axis (-X).
                float w = Mathf.SmoothStep(0f, 1f, (.74f - tip.x) / 1.80f);
                float s = Mathf.Sin(state.x * w), c = Mathf.Cos(state.x * w);
                var tipCurve = new Vector3(0f, c * tip.y - s * tip.z + w * state.y,
                    s * tip.y + c * tip.z + w * (state.z + (1f - w) * 4f * state.w));
                // Map -X to orbital +Z (flight) and the curved side to orbital -X (inward).
                var meshFrame = Quaternion.LookRotation(Vector3.left, tipCurve);
                blade.transform.rotation = orbit * FlightFrame * Quaternion.Inverse(meshFrame);
                flex.SetVector(Flex, state);
                blade.SetPropertyBlock(flex);
            }

            internal void SampleRoot(Transform model) => Sample(model.TransformPoint(root));

            internal void Sample(Vector3 point)
            {
                if (count == Capacity) DropOldest();
                points[count] = point;
                times[count++] = now;
            }

            void DropOldest()
            {
                count--;
                System.Array.Copy(points, 1, points, 0, count);
                System.Array.Copy(times, 1, times, 0, count);
            }

            internal void Finish()
            {
                // Return the projectile independently of its still-fading line.
                blade.SetPropertyBlock(null);
                blade.ResetLocalBounds();
                blade = null;
                finished = true;
                end = now;
            }

            internal bool Tick(float dt)
            {
                float fade = finished ? Mathf.SmoothStep(1f, 0f, (now - end) / Duration) : 1f;
                float cutoff = now - Duration;
                while (count > 1 && times[1] <= cutoff + .000001f) DropOldest();
                if (finished && (count < 2 || fade <= .001f))
                {
                    line.positionCount = 0;
                    line.gameObject.SetActive(false);
                    return false;
                }
                line.enabled = count > 1;
                if (count > 1)
                {
                    // Quadratic spans share a tangent at each midpoint. Keep the final point
                    // exactly on the moving stem, smoothing only the history behind it.
                    Vector3 tail = Vector3.Lerp(points[0], points[1], Mathf.InverseLerp(times[0], times[1], cutoff));
                    const int steps = 4;
                    line.positionCount = 2 + (count - 2) * steps;
                    int cursor = 0;
                    line.SetPosition(cursor++, tail);
                    for (int i = 1; i < count - 1; i++)
                    {
                        Vector3 control = points[i];
                        Vector3 join = (control + points[i+1]) * .5f;
                        for (int j = 1; j <= steps; j++)
                        {
                            float t = j / (float)steps;
                            float s = 1f - t;
                            line.SetPosition(cursor++, s*s*tail + 2f*s*t*control + t*t*join);
                        }
                        tail = join;
                    }
                    line.SetPosition(cursor, points[count-1]);
                    float grow = Mathf.SmoothStep(.45f, 1f, now / .065f);
                    line.widthMultiplier = .087f * grow * Mathf.Sqrt(fade);
                    block.SetVector(State, new Vector4(index, 0, fade, now));
                    line.SetPropertyBlock(block);
                }
                now += dt;
                return true;
            }

            internal void Dispose() { if (line) Object.Destroy(line.gameObject); }
        }

        sealed class Burst
        {
            internal readonly MeshRenderer Face;
            internal readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
            internal int Index;
            internal bool Combined;
            internal float Age;

            internal Burst(Mesh mesh, Material material)
            {
                var go = new GameObject("双旋叶溅釉");
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                Face = go.AddComponent<MeshRenderer>();
                Face.sharedMaterial = material;
                Face.shadowCastingMode = ShadowCastingMode.Off;
                Face.receiveShadows = false;
                Face.localBounds = new Bounds(Vector3.zero, Vector3.one * 1.5f);
            }
        }

        internal Wake Begin(Vector3 point, int index)
        {
            var wake = spare.Count > 0 ? spare.Pop() : new Wake(ink);
            wake.Reset(point, index);
            flying.Add(wake);
            return wake;
        }

        internal void Impact(Vector3 point, int index, bool combined)
        {
            var hit = idle.Count > 0 ? idle.Pop() : new Burst(quad, ink);
            hit.Index = index;
            hit.Combined = combined;
            hit.Age = 0;
            hit.Face.transform.position = point;
            hit.Face.transform.localScale = Vector3.one * (combined ? 1.08f : .55f);
            hit.Face.gameObject.SetActive(true);
            hits.Add(hit);
        }

        internal void Tick(float dt)
        {
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                if (flying[i].Tick(dt)) continue;
                spare.Push(flying[i]);
                flying.RemoveAt(i);
            }
            for (int i = hits.Count - 1; i >= 0; i--)
            {
                var hit = hits[i];
                float t = hit.Age / (hit.Combined ? .13f : .15f);
                if (t >= 1f)
                {
                    hit.Face.gameObject.SetActive(false);
                    idle.Push(hit);
                    hits.RemoveAt(i);
                    continue;
                }
                hit.Block.SetVector(State, new Vector4(hit.Index, hit.Combined ? 2 : 1, 1, t));
                hit.Face.SetPropertyBlock(hit.Block);
                hit.Age += dt;
            }
        }

        internal void Dispose()
        {
            foreach (var w in flying) w.Dispose();
            foreach (var w in spare) w.Dispose();
            foreach (var h in hits) if (h.Face) Object.Destroy(h.Face.gameObject);
            foreach (var h in idle) if (h.Face) Object.Destroy(h.Face.gameObject);
            Object.Destroy(ink);
        }
    }
}
