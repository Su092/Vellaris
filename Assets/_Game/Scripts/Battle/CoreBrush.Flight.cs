using UnityEngine;
using static UnityEngine.Mathf;

namespace S.Battle
{
    internal sealed partial class CoreBrush
    {
        internal void GravityShot(Vector3 p, float radius, float age)
        {
            Add(new Pose { shape = Shape.GravityShot, p = p, radius = radius, age = age });
        }

        internal void Bubble(Vector3 p, float radius, float age, float press)
        {
            Add(new Pose { shape = Shape.Bubble, p = p, radius = radius, age = age, phase = press });
        }

        void DrawBubble(Pose s)
        {
            float r = s.radius*(1-.36f*s.phase);
            var p = s.p + near*(r*.59f);
            float a = 1.82f + .21f*Sin(s.age*4);
            Arc(p, .80f*r, .058f*r, a, 1.05f, paper);
            Arc(p, .80f*r, .035f*r, a+PI, 1.24f, aqua);
            Point(p+Polar(a-.19f)*(.77f*r), .083f*r, paper, true, s.age*2);
            for (int j = 0; j < 3; j++)
            {
                float u = Repeat(s.age*.92f+j*.33f,1);
                float size = (.084f+.055f*j)*r*Sin(PI*u);
                var at = s.p+near*r+right*(r*.5f*Sin(3*u+2*j))+up*((u-.5f)*1.3f*r);
                Arc(at,size,size*.22f,.31f,5.5f,Fade(j == 0 ? mint : paper,.85f));
            }
        }

        internal void MeteorFront(Vector3 center, float size, float speed, float distance)
        {
            Add(new Pose { shape = Shape.MeteorFront, p = center, radius = size, phase = distance,
                age = Mathf.InverseLerp(12f, 56f, speed), value = size });
        }

        void DrawFront(Pose s)
        {
            // Project gravity into the picture plane. At a steep overhead angle the front is hidden.
            var down = Vector3.ProjectOnPlane(Vector3.down, near);
            float visible = SmoothStep(0, 1, down.magnitude * 1.8f);
            if (visible < .01f) return;
            down.Normalize();
            var across = Vector3.Cross(near, down);
            float r = s.radius, speed = s.age, beat = s.phase;
            float force = visible * SmoothStep(0, 1, beat/.84f) * (.35f+.65f*speed);
            var pivot = s.p + near*(.28f*r);
            // One compressed leading edge. Its apex stays below the fruit and above the impact plane.
            for (int layer = 0; layer < 2; layer++)
            {
                int n = 36;
                for (int i = 0; i <= n; i++)
                {
                    float u = (float)i/n;
                    float x = 2*u-1;
                    float a = x*1.72f;
                    float w = .88f+.095f*speed + layer*.054f;
                    float y = (.988f+.05f*layer)*Cos(a) - .19f*speed*x*x;
                    var at = pivot + r*(down*y + across*(w*Sin(a)));
                    var normal = down*Cos(a)+across*Sin(a);
                    float thickness = (layer == 0 ? .067f : .022f)*force*(.93f+.07f*Sin(beat*3.4f));
                    Color pigment = layer == 0 ? Color.Lerp(paper,lemon,Abs(x)) : mint;
                    Pair(at, normal*(r*thickness*Sin(PI*u)), Fade(pigment,visible), i);
                }
            }
            // The swept edges travel up the sides by distance fallen, not by screen time.
            for (int j = -1; j <= 1; j += 2)
            for (int i = 0; i < 2; i++)
            {
                float t = Repeat(beat*.19f + (j == 1 ? .24f : 0f) + i*.5f, 1);
                float lift = t*t*(.8f+1.08f*speed);
                var axis = across*j;
                var heel = pivot + r*(axis*(.68f+.51f*t) + down*(.81f-lift));
                var peak = pivot + r*(axis*(1.07f+.27f*t) - down*(.28f+lift+.72f*speed));
                var control = pivot + r*(axis*(1.14f+.17f*t) + down*(.31f-lift));
                float fade = Sin(PI*t);
                Stroke(peak,control,heel,r*.039f*force*fade,Fade(i == 0 ? cream : lemon,fade));
            }
        }

        internal void Burst(Vector3 p, float radius, float phase)
        {
            if (phase < 1) Add(new Pose { shape = Shape.Burst, p = p, value = radius, phase = phase });
        }

        void DrawBurst(Pose s)
        {
            float t = s.phase;
            for (int i = 0; i < 7; i++)
            {
                var axis = Flat(i*PI*2/7+.24f);
                float extent = s.value*(.64f+.2f*(i%2));
                var at = s.p + axis*(extent*t*(2-t)) + up*(extent*t*(1-t)*1.19f);
                Stroke(at-axis*(extent*.19f),at+up*(.08f*extent),at,.026f*extent*(1-t),i%2 == 0 ? cream : lemon);
            }
        }
    }
}
