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
