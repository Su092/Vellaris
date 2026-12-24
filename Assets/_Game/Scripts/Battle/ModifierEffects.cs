using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    // World-space strokes share the ammunition palette. Their lifetime follows battle time.
    internal sealed class ModifierEffects : MonoBehaviour
    {
        static readonly Color Pearl = new Color32(255, 239, 201, 255);
        static readonly Color Apricot = new Color32(243, 162, 111, 255);
        static readonly Color Jade = new Color32(135, 202, 182, 255);
        static readonly Color Spore = new Color32(178, 150, 189, 255);
        static readonly Color Ice = new Color32(158, 209, 245, 255);
        readonly List<Stroke> active = new List<Stroke>();
        readonly Stack<LineRenderer> idle = new Stack<LineRenderer>();
        Material porcelain;
        ParticleSystem flecks;
        int sequence;

        struct Stroke
        {
            public LineRenderer Line;
            public float Age, Life, Width;
            public bool Expand;
        }

        internal void Bind(SpecialAmmoPresentation art)
        {
            porcelain = art.EnergyStroke;
            var obj = new GameObject("釉彩碎屑");
            obj.transform.SetParent(transform, false);
            flecks = obj.AddComponent<ParticleSystem>();
            flecks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = flecks.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 768;
            main.startSize3D = true;
            var emission = flecks.emission;
            emission.enabled = false;
            var shape = flecks.shape;
            shape.enabled = false;
            var fade = flecks.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] {new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1)},
                new[] {new GradientAlphaKey(1, 0), new GradientAlphaKey(.9f, .45f), new GradientAlphaKey(0, 1)});
            fade.color = gradient;
            var renderer = obj.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = art.ParticleBrush;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            // A single billboard per dab keeps the silhouettes legible at combat distance.
            flecks.Play();
        }

        LineRenderer Begin(Vector3 origin, int points, float width, float life, bool expand = false)
        {
            if (active.Count >= 96) return null;
            LineRenderer line;
            if (idle.Count == 0)
            {
                line = new GameObject("瓷釉笔线").AddComponent<LineRenderer>();
                line.transform.SetParent(transform, false);
                line.useWorldSpace = false;
                line.sharedMaterial = porcelain;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.numCornerVertices = 1;
            }
            else line = idle.Pop();
            line.transform.SetPositionAndRotation(origin, Quaternion.identity);
            line.transform.localScale = Vector3.one * (expand ? .16f : 1);
            line.positionCount = points;
            line.widthMultiplier = width;
            line.startColor = line.endColor = Color.white;
            line.enabled = true;
            active.Add(new Stroke { Line = line, Life = life, Width = width, Expand = expand });
            return line;
        }

        void LateUpdate()
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var s = active[i];
                s.Age += Time.deltaTime;
                float t = Mathf.Clamp01(s.Age / s.Life);
                if (t >= 1)
                {
                    s.Line.enabled = false;
                    idle.Push(s.Line);
                    active.RemoveAt(i);
                    continue;
                }
                if (s.Expand) s.Line.transform.localScale = Vector3.one * Mathf.Lerp(.16f, 1, 1 - (1-t)*(1-t));
                s.Line.widthMultiplier = s.Width * (1-.7f*t);
                s.Line.startColor = s.Line.endColor = new Color(1, 1, 1, 1-t*t);
                active[i] = s;
            }
        }

        static Vector3 Radial(float angle) => new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));

        void Bolt(Vector3 from, Vector3 to, float width, float life, int steps)
        {
            var line = Begin(from, steps+1, width, life);
            if (!line) return;
            Vector3 delta = to-from;
            Vector3 side = Vector3.Cross(delta.normalized, Vector3.forward);
            if (side.sqrMagnitude < .1f) side = Vector3.Cross(delta.normalized, Vector3.up);
            float amplitude = Mathf.Min(.24f, delta.magnitude*.19f);
            for (int i=0; i<=steps; i++)
            {
                float t = (float)i/steps;
                float bend = Mathf.Sin(Mathf.PI*t) * (i%2==0 ? 1 : -.8f);
                line.SetPosition(i, delta*t + side.normalized*(amplitude*bend));
            }
        }

        internal void Lightning(Vector3 from, Vector3 to, float bodyRadius)
        {
            Bolt(from,to,.075f,.18f,8);
            float r = Mathf.Clamp(bodyRadius,.32f,.76f);
            for (int i=0; i<4; i++)
            {
                Vector3 edge = Radial(i*1.57f+.3f)*r;
                Vector3 crest = to+edge*.45f+Vector3.up*(r*1.35f);
                Vector3 end = to+edge*1.3f+Vector3.up*(r*.12f);
                Bolt(crest,end,.055f,.21f+i*.012f,4);
            }
            Dab(to,Vector3.up*.12f,Pearl,.18f,.2f,0);
        }

        internal void Ring(Vector3 point, Vector3 normal, float radius, float life)
        {
            Quaternion plane = Quaternion.FromToRotation(Vector3.up, normal.sqrMagnitude>.001f ? normal.normalized : Vector3.up);
            for (int arc=0; arc<5; arc++)
            {
                var line = Begin(point, 9, Mathf.Clamp(radius*.032f,.023f,.075f), life, true);
                if (!line) break;
                for (int j=0; j<9; j++)
                    line.SetPosition(j,plane * Radial((arc+j*.098f)*Mathf.PI*2/5)*radius);
            }
        }

        // Local four-way glint for the single-target fourth hit.
        internal void FocusBurst(Vector3 point, Vector3 direction)
        {
            Vector3 axis = direction.sqrMagnitude > .001f ? direction.normalized : transform.forward;
            var plane = Quaternion.FromToRotation(Vector3.up, axis);
            Vector3 center = point - axis * .045f;
            Dab(center, Vector3.zero, Pearl, .105f, .095f, 0f, 4.2f);
            Dab(center, Vector3.zero, Pearl, .095f, .085f, 90f, 3.6f);
            for (int i = 0; i < 4; i++)
            {
                float angle = i * Mathf.PI * .5f + .32f;
                Vector3 ray = plane * Radial(angle);
                var stroke = Begin(center, 6, .038f, .18f, true);
                if (stroke)
                {
                    for (int j = 0; j < 6; j++)
                        stroke.SetPosition(j, plane * Radial(angle + (j - 2.5f) * .145f) * .48f);
                }
                Dab(center + ray * .09f, ray * 2.8f - axis * .25f,
                    i % 2 == 0 ? Pearl : Jade, .064f, .19f, 25f + i * 90f, 2.1f);
            }
        }

        // Presentation has its own random stream. Skip the previous two silhouettes so
        // adjacent pulses and a pair of pierced targets don't repeat the same flash.
        readonly System.Random laserRandom = new System.Random();
        int lastLaserStyle = -1, previousLaserStyle = -1;

        internal void LaserHit(SpecialAmmoPresentation art, Vector3 point, Vector3 normal, float charge, float radius)
        {
            int choices = lastLaserStyle < 0 ? 4 : previousLaserStyle < 0 ? 3 : 2;
            int style = laserRandom.Next(choices);
            int low = Mathf.Min(lastLaserStyle, previousLaserStyle);
            int high = Mathf.Max(lastLaserStyle, previousLaserStyle);
            if (low >= 0 && style >= low) style++;
            if (high >= 0 && style >= high) style++;
            previousLaserStyle = lastLaserStyle;
            lastLaserStyle = style;

            float turn = (float)laserRandom.NextDouble() * 360f;
            float scale = .90f + .20f * (float)laserRandom.NextDouble();
            float spin = laserRandom.Next(2) == 0 ? -1f : 1f;
            var plane = SpecialAmmoPresentation.OnSurface(normal);
            var center = point + normal * .032f;
            float size = (.053f + .022f * charge) * scale;
            float crest = style == 0 ? 1f : style == 1 ? .60f : style == 2 ? .48f : .67f;
            float span = Mathf.Max(.27f, radius * (3.8f + charge)) * scale;
            art.Play("LaserActorContact", point + normal * .018f, plane * Quaternion.AngleAxis(turn, Vector3.up),
                span * crest, .115f, .70f, 1.14f, spin: Vector3.up * (spin * 265f));

            if (style == 0) // Crossed glints
            {
                Dab(center, normal * .22f, Pearl, size, .085f, turn, 4.3f);
                Dab(center, normal * .22f, Ice, size * .88f, .10f, turn + 90f, 3.4f);
            }
            else if (style == 1) // Two curled arcs
            {
                for (int i = 0; i < 2; i++)
                {
                    var arc = Begin(center, 8, size * .55f, .135f, true);
                    if (!arc) break;
                    for (int j = 0; j < 8; j++)
                    {
                        float a = turn * Mathf.Deg2Rad + i * Mathf.PI + spin * j * .24f;
                        // Curl the tips away from the surface so the profile reads side-on.
                        Vector3 edge = plane * Radial(a) * (2.1f + .12f * j);
                        arc.SetPosition(j, (edge + normal * (.042f * j * j)) * size);
                    }
                }
                Dab(center, normal * .18f, Ice, size * 1.45f, .095f, turn, 1f);
            }
            else // Three broad petals or a fan of five small porcelain sparks
            {
                bool petals = style == 2;
                int count = petals ? 3 : 5;
                for (int i = 0; i < count; i++)
                {
                    float a = turn * Mathf.Deg2Rad + (petals ? i * 2.0944f : (i - 2) * .54f);
                    var ray = plane * Radial(a);
                    float speed = size * (petals ? 17f : (i % 2 == 0 ? 27f : 16f));
                    float lift = petals ? .22f + i * .60f : .35f + (2 - Mathf.Abs(i - 2)) * .83f;
                    Dab(center + ray * size, ray * speed + normal * lift,
                        i % 2 == 0 ? Pearl : Ice, size * (petals ? .92f : .56f),
                        petals ? .125f : .135f, a * Mathf.Rad2Deg, petals ? 1.95f : 2.75f);
                }
            }
        }

        internal void LaserWall(Vector3 point, Vector3 normal, float charge)
        {
            Vector3 center = point + normal * .032f;
            var plane = Quaternion.FromToRotation(Vector3.up, normal);
            float phase = Time.time * 4.6f;
            for (int i = 0; i < 4; i++)
            {
                var ray = plane * Radial(phase + i * 1.57f);
                Dab(center + ray * .085f, ray * (1.95f + charge * .62f + (i % 2) * .74f) + normal * .50f,
                    i % 2 == 0 ? Pearl : Jade, .063f + charge * .015f, .165f, i * 90f + phase * Mathf.Rad2Deg, 1.95f);
            }
        }

        internal void Blast(Vector3 point, Vector3 normal, float radius)
        {
            Ring(point+normal*.04f,normal,radius,.31f);
            var plane = Quaternion.FromToRotation(Vector3.up,normal.sqrMagnitude>.001f ? normal.normalized : Vector3.up);
            for (int i=0; i<12; i++)
            {
                var direction = plane*(Radial(i*2.40f)+Vector3.up*(.15f+(i%3)*.16f));
                Dab(point+direction*.06f,direction*radius*2f,i%3==0 ? Pearl : Apricot,.14f,.34f,i*31);
            }
        }

        void Dab(Vector3 point, Vector3 speed, Color color, float size, float life, float angle, float aspect=1.65f)
        {
            var p = new ParticleSystem.EmitParams { position=point, velocity=speed, startColor=color,
                startSize3D=new Vector3(size,size*aspect,size), rotation=angle, startLifetime=life };
            flecks.Emit(p,1);
        }

        internal void StatusDabs(Bounds body, bool spores, int layers)
        {
            int count = spores ? Mathf.Clamp(3+layers,4,11) : 8;
            float phase = (++sequence%101)*2.40f;
            for (int i=0; i<count; i++)
            {
                var side = Radial(phase+i*2.40f);
                var point = body.center + Vector3.Scale(body.extents,side)*.97f
                    + Vector3.up*(body.extents.y*((i%4)*.34f-.45f));
                var drift = side*(spores ? .18f : .24f) + Vector3.up*(spores ? .34f : .83f);
                Color ink = spores ? (i%3==0 ? Spore : Jade) : (i%3==0 ? Pearl : Apricot);
                Dab(point,drift,ink,spores ? .1f+(i%3)*.03f : .09f,spores ? .84f : .46f,
                    spores ? i*31 : side.x*23,spores ? 1.05f : 2.1f);
            }
        }

        internal void IceChips(Bounds body)
        {
            for (int i=0; i<10; i++)
            {
                var side = Radial(i*2.40f);
                var point = body.center+Vector3.Scale(side,body.extents);
                Dab(point,side*.8f+Vector3.up*(.2f+i%3*.22f),i%3==0 ? Pearl : Ice,.11f,.39f,i*36,2f);
            }
        }
    }
}
