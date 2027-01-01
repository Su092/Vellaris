using S.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    // A single world-space ribbon, owned by the pooled projectile. Sample the actual path,
    // including homing turns and rebounds. The shader moves pigment inside that ribbon.
    internal sealed class ProjectileWake
    {
        static readonly int Flow = Shader.PropertyToID("_WakeFlow");
        readonly LineRenderer line;
        readonly MaterialPropertyBlock state = new MaterialPropertyBlock();
        readonly Vector3[] path = new Vector3[32];
        float width, reach, root, frequency, bend, phase, age, tint, elapsed, stride;
        int count;
        bool active;

        internal ProjectileWake(Transform parent, Material material)
        {
            var obj = new GameObject("Dew wake");
            obj.transform.SetParent(parent, false);
            line = obj.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.textureMode = LineTextureMode.Stretch;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = material;
            line.enabled = false;
            line.positionCount = 0;
        }

        internal static bool UsesRibbon(in Shot shot, bool searching)
        {
            if (shot.Kind == Part.Fireworks) return true;
            if (shot.Fragment && !searching) return false;
            return shot.Kind is Part.DewCore or Part.Magnet or Part.Gravity or Part.SeedCore
                or Part.Butterfly or Part.RamCore or Part.PufferCore or Part.MushroomCore;
        }

        internal void Begin(Vector3 start, in Shot shot, bool seeking, float shellRadius = 0)
        {
            path[0] = start;
            count = 1;
            active = true;
            age = elapsed = stride = 0;
            line.enabled = false;
            phase = .13f * shot.VisualVariant + .38197f * shot.ChildIndex;
            float r = shot.Radius;
            root = r * 1.66f;
            width = .052f;
            reach = 1.32f;
            frequency = 4.2f;
            bend = .68f;
            tint = 0f;
            switch (shot.Kind)
            {
                case Part.Fireworks:
                    root = 1.9f*r; width = .067f; reach = 2.45f; frequency = 5.4f; bend = .46f; tint = 1f;
                    break;
                case Part.Gravity:
                    root = 1.18f*r; width = .075f; reach = 1.12f; frequency = 4.8f; bend = .83f; tint = -1f;
                    break;
                case Part.Magnet:
                    root = .52f*r; width = .045f; reach = 1.52f; frequency = 7.2f; bend = .88f;
                    tint = shot.Positive ? .55f : -1f;
                    break;
                case Part.SeedCore:
                    root = .25f*r; width = .029f; reach = .74f+.13f*(shot.ChildIndex%4);
                    frequency = 6.6f; bend = .40f; tint = .26f;
                    break;
                case Part.GrenadeCore:
                    root = shellRadius*.74f; width = shellRadius*.39f; reach = shellRadius*7.2f;
                    frequency = 3.7f; bend = .92f;
                    break;
                case Part.Butterfly:
                    root = .36f*r; width = seeking ? .035f : .062f; reach = seeking ? .65f : 1.06f;
                    frequency = 5.3f; bend = 1f; tint = .37f;
                    break;
                case Part.RamCore:
                    width = .075f; reach = 1.58f; frequency = 3.6f; bend = .27f; tint = .72f;
                    break;
                case Part.PufferCore:
                    width = .067f; reach = 1.24f; frequency = 5.6f; bend = .98f;
                    break;
                case Part.MushroomCore:
                    width = .062f; reach = 1.43f; frequency = 4.5f; bend = .65f; tint = 1f;
                    break;
            }
            width *= (1f + .10f * shot.VisualVariant) * Mathf.Clamp(shot.Area, .75f, 1.6f);
            frequency *= 1f + .06f * shot.VisualVariant;
        }

        internal void Follow(Vector3 point, float dt, float fade = 1f, bool spreading = false)
        {
            if (!active) return;
            age += dt;
            elapsed += dt;
            float distance = Vector3.Distance(point, path[0]);
            if (distance < .0001f)
            {
                if (elapsed > .065f) line.enabled = false;
                return;
            }
            float speed = distance / Mathf.Max(elapsed,.0001f);
            float target = Mathf.Clamp(speed / 23f, .62f, 1.12f);
            stride = stride == 0f ? target : Mathf.Lerp(stride, target, elapsed * 20f);
            elapsed = 0f;
            // Give slow firework petals the same ribbon history at high frame rates.
            // The tip still follows the mesh every frame. Tracking uses full-rate samples.
            const float samplesPerSecond = 40f;
            if (!spreading || count < 2 || (int)(age * samplesPerSecond) != (int)((age - dt) * samplesPerSecond))
            {
                count = Mathf.Min(path.Length, count + 1);
                for (int i = count-1; i > 0; i--) path[i] = path[i-1];
            }
            path[0] = point;

            // Keep the untrimmed samples so the tail can extend again on the next beat.
            float beat = age * frequency + phase;
            float pulse = Mathf.Sin(beat * (2f * Mathf.PI));
            float length = reach * (1.09f + .21f*pulse) * stride;
            float travelled = 0;
            int cursor = 0;
            line.positionCount = count;
            for (int i = 1; i < count; i++)
            {
                var delta = path[i] - path[i-1];
                float segment = delta.magnitude;
                if (segment < .00001f) continue;
                float end = travelled + segment;
                if (end > root)
                {
                    if (cursor == 0)
                        line.SetPosition(cursor++, path[i-1] + delta * Mathf.Clamp01((root-travelled)/segment));
                    float span = root + length - travelled;
                    line.SetPosition(cursor++, path[i-1] + delta * Mathf.Min(1f, span/segment));
                    if (span <= segment) break;
                }
                travelled = end;
            }
            line.positionCount = cursor;
            line.enabled = cursor >= 2 && fade > .001f;
            if (!line.enabled) return;
            float opening = Mathf.SmoothStep(.44f,1f,age/.051f);
            line.widthMultiplier = width * 4.1f * opening * fade;
            state.SetVector(Flow, new Vector4(beat, bend, tint, 1f));
            line.SetPropertyBlock(state);
        }

        internal void End()
        {
            active = false;
            count = 0;
            line.enabled = false;
            line.positionCount = 0;
        }
    }
}
