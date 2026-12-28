using UnityEngine;
using S.Core;
using static UnityEngine.Mathf;

namespace S.Battle
{
    internal sealed partial class CoreBrush
    {
        internal void Gravity(Vector3 center, Vector3 floor, float size, float extent, float age, float sincePulse, float collapse)
        {
            if (size < .01f || extent < .04f) return;
            Add(new Pose { shape = Shape.Well, p = center, axis = floor, radius = size, value = extent,
                age = age + collapse * .48f, phase = sincePulse });
        }

        void DrawWell(Pose s)
        {
            float t = s.age, extent = s.value;
            float kick = Pow(1 - Clamp01(s.phase / .32f), 2);
            float alive = SmoothStep(0f, 1f, extent / 3.2f);
            for (int j = 0; j < 6; j++)
            {
                float q = Repeat(t * (.71f + .053f * (j % 3)) + j * .397f, 1);
                float start = j * 2.4f + .35f * t;
                float fade = SmoothStep(0, 1, q / .23f) * SmoothStep(0, 1, (1-q) / .08f) * alive;
                float w = (.022f + .032f*q + .020f*kick) * fade;
                var color = j % 3 == 0 ? mint : j % 3 == 1 ? paper : cream;
                var a = Trace(s.axis, extent, t, start, j, q - (.096f + .111f*q));
                var b = Trace(s.axis, extent, t, start, j, q - (.096f + .111f*q) * .5f);
                var c = Trace(s.axis, extent, t, start, j, q);
                var control = 2*b - (a+c)*.5f;
                Stroke(a, control, c, w*1.4f, Fade(plum, .52f*fade));
                Stroke(a, control, c, w, Fade(color, .95f*fade));
                Point(c, w*.67f, Fade(color, fade));
            }
            float pulse = Clamp01(s.phase / .41f);
            if (pulse < 1f)
            {
                float r = (.33f + .47f * (1 - pulse*pulse)) * extent;
                for (int j = 0; j < 2; j++)
                {
                    float a = t*.88f + j*PI + pulse*.83f;
                    var center = s.axis + Vector3.up*.23f;
                    Stroke(center + Flat(a)*r, center + Flat(a+.78f)*(r*1.17f),
                        center + Flat(a+1.76f)*(.66f*r), alive*.073f*Sin(pulse*PI), j == 0 ? cream : mint);
                }
            }
            Lens(s.p, s.radius, t, kick, false);
        }

        static Vector3 Trace(Vector3 floor, float extent, float t, float angle, int index, float q)
        {
            float distance = extent * Clamp(.9f - .29f*q - .53f*q*q, .04f, .94f);
            return floor + Flat(angle + q*(.39f + q*1.61f))*distance
                + Vector3.up*(.18f + .53f*Clamp01(q) + .12f*Sin(index + t*3 + q));
        }

        void Lens(Vector3 p, float r, float t, float kick, bool bullet)
        {
            float tilt = .18f + .085f*Sin(t*1.83f);
            var x = Polar(tilt);
            var y = Polar(tilt + PI/2);
            int n = bullet ? 22 : steps*3;
            for (int side = -1; side <= 1; side += 2)
            {
                float phase = Repeat(t*.78f + (side == 1 ? .5f : 0), 1);
                for (int layer = 0; layer < 4; layer++)
                {
                    float width = layer == 0 ? .14f + kick*.023f : layer == 1 ? .084f : layer == 2 ? .038f : .070f*Sin(PI*phase);
                    float spread = layer == 0 ? 0 : layer == 1 ? .031f : layer == 2 ? .14f : .01f;
                    Color color = layer == 0 ? Fade(ink,.91f) : layer == 1 ? cream : layer == 2 ? mint : paper;
                    int count = layer < 2 ? n : layer == 2 ? n/2 : 8;
                    for (int i = 0; i <= count; i++)
                    {
                        float u = (float)i/count;
                        float v = layer == 2 ? .04f+u*.54f : layer == 3 ? phase*(.77f+.22f*u) : u;
                        if (layer >= 2 && side < 0) v = 1-v;
                        float dx = (2*v-1)*(2.18f+.15f*Sin(t*2.8f+side));
                        float high = Exp(-Pow(Abs(dx)/.94f,3.1f));
                        float curve = side == 1 ? 1.04f*high : (bullet ? .24f : Lerp(-.12f,.25f,Clamp01(1.8f*near.y)))*high-.06f;
                        float height = side*(curve+spread+kick*.11f*high)+.063f*Sin(2*dx+2*t);
                        var center = p + r*(x*dx + y*height + near*(side == 1 ? -.17f : 1.04f));
                        Pair(center, y*(r*width*Sin(PI*u)), color, i);
                    }
                }
            }
            if (bullet) return;
            Arc(p, r*1.025f, r*.047f, tilt+3.59f, 1.93f, Fade(paper,.83f));
            for (int j = 0; j < 3; j++)
                Arc(p, r*(1.20f+.085f*Sin(2*t+j)), r*.029f, (t*.41f+j*.327f)*2*PI, .64f, Fade(j%2 == 0 ? cream : mint,.85f));
        }

        internal void Marker(Vector3 p, bool ivory, float age, float size, bool linked)
        {
            Add(new Pose { shape = linked ? Shape.Pole : Shape.Fish, p = p, positive = ivory,
                age = age, radius = size, phase = -1f });
        }

        internal void Fish(Vector3 center, Vector3 offset, float fraction, bool ivory)
        {
            Add(new Pose { shape = Shape.Fish, p = center, axis = offset, positive = ivory, phase = fraction });
        }

        internal void Drop(Vector3 p, float radius, float phase, float fall)
        {
            Add(new Pose { shape = Shape.Drop, p = p, radius = radius, phase = phase, value = fall });
        }

        internal void Contact(Vector3 p, float t, bool burst)
        {
            Add(new Pose { shape = Shape.TwinContact, p = p, phase = t, positive = burst });
        }

        void DrawPole(Pose s)
        {
            float a = (s.positive ? 0 : PI) + s.age*4.4f;
            Arc(s.p, s.radius*1.34f, s.radius*.096f, a, 3.35f, s.positive ? paper : ink);
            Arc(s.p, s.radius*1.50f, s.radius*.07f, a+1.77f, 1.74f, s.positive ? red : mint);
        }

        void DrawFish(Pose s)
        {
            bool pair = s.phase >= 0;
            float q = Clamp01(s.phase);
            float weight = pair ? SmoothStep(0,1,q/.15f)*SmoothStep(0,1,(1-q)/.2f) : .6f*s.radius;
            float a = pair ? Atan2(Vector3.Dot(s.axis,up), Vector3.Dot(s.axis,right)) : -s.age*2.12f+(s.positive ? 0 : PI);
            float scale = pair ? 1-.86f*Pow(q,4) : .67f*s.radius;
            float angle = a-.09f, span = 1.79f+.85f*q;
            var p = s.p - near*.056f;
            Arc(p, .241f*scale, weight*.033f, angle, span, s.positive ? paper : ink, .487f*scale);
            Arc(p, .284f*scale, weight*.011f, angle, span, s.positive ? red : mint, .53f*scale);
            Point(p + Polar(angle + span*1.08f)*(.52f*scale), .015f*weight, s.positive ? cream : ink);
        }

        void DrawDrop(Pose s)
        {
            float u = Clamp01(s.phase);
            for (int j = -1; j <= 1; j += 2)
            {
                Color color = j == 1 ? paper : ink;
                Arc(s.p, s.radius*1.14f, .046f*Sin(PI*Sqrt(u)), (j == 1 ? 0 : PI)-6*u, 2.48f, color, s.radius*(1.81f-.67f*u));
                var foot = s.p + right*(j*.13f);
                var tail = s.p + right*(j*.12f) + up*(.76f*s.value*s.value);
                Stroke(tail, (foot+tail)*.5f, foot, .048f*s.value, color);
            }
        }

        void DrawContact(Pose s)
        {
            float t = Clamp01(s.phase), outward = 1-Pow(1-t,3);
            float scale = s.positive ? .68f : .30f, w = scale*(1-t*t)*.78f;
            var p = s.p + near*.04f;
            for (int j = 0; j < (s.positive ? 8 : 4); j++)
            {
                float a = j*(s.positive ? PI/4 : PI/2)+.65f+.24f*outward;
                float size = j%2 == 0 ? scale : .78f*scale;
                float start = size*(.17f+.97f*outward);
                Arc(p, start, w*.068f, a, .32f, Fade(j%2 == 0 ? ink : paper,1-t*t), start+size*.48f*(1-t));
            }
            for (int j = 0; j < 2; j++)
                Arc(p,scale*(.38f+.54f*outward),w*.045f,PI*j+outward*1.9f,1.77f,Fade(j == 0 ? paper : ink,1-t*t));
        }
    }
}
