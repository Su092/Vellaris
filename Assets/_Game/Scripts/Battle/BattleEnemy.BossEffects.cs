using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static S.Battle.BossMotion;

namespace S.Battle
{
    public sealed partial class BattleEnemy
    {
        void DrawBoss()
        {
            var fx = bossFx;
            var s = bossState;
            var dir = s.direction;
            float t = s.age;
            var p = session.GroundBelow(transform.position);
            fx.Begin(session);
            switch (s.action)
            {
                case BossAction.Landing:
                    fx.Disc(p,1.44f*Clamp01(.14f+t),.58f*(1-InverseLerp(LandAt,1.22f,t)));
                    fx.Impact(p,t-LandAt);
                    break;
                case BossAction.Rise:
                    fx.Disc(p,1.68f*SmoothStep(0,1,InverseLerp(0,.76f,t)),.94f*(1-InverseLerp(2.2f,3.51f,t)));
                    fx.Surface(p,t);
                    break;
                case BossAction.Charge:
                    if (t < Windup)
                    {
                        float lane = Min(ChargeRange,WallDistance(dir,ChargeRange)) + radius + .84f;
                        fx.Lane(p,dir,lane,ChargeHalfWidth,t/Windup,t>=Lock);
                    }
                    else if (t < RunEnd+.32f) fx.Dust(p,dir,t-Windup,s.runDistance);
                    break;
                case BossAction.Crash:
                    fx.Burst(p+dir*radius,t,1.38f);
                    break;
                case BossAction.Stomp:
                    if(t<StepOne) fx.Warning(p,4.3f,t/StepOne);
                    else if(t<StepTwo) fx.Warning(p,WaveRange,(t-StepOne)/(StepTwo-StepOne));
                    fx.Wave(p,t-StepOne,4.3f);
                    fx.Wave(p,t-StepTwo,WaveRange);
                    break;
                case BossAction.Strikes:
                    if (t<FangOne) fx.Lane(p,dir,2.85f,.98f,t/FangOne,t>=.54f);
                    else if(t>.87f && t<FangTwo) fx.Lane(p,dir,3.08f,.98f,InverseLerp(.87f,FangTwo,t),t>=1.13f);
                    else if(t>1.5f && t<FangThree) fx.Lane(p,dir,3.65f,.98f,InverseLerp(1.5f,FangThree,t),t>=2.12f);
                    fx.Burst(p+dir*2.4f,t-FangOne,.59f);
                    fx.Burst(p+dir*2.68f,t-FangTwo,.59f);
                    fx.Burst(p+dir*3.21f,t-FangThree,.81f);
                    break;
                case BossAction.Rain:
                    if (t<1.32f) break;
                    for(int i=0; i<7; i++)
                    {
                        float hit = RainHit(i);
                        Vector3 target = RainPoint(i);
                        if (t>=hit)
                        {
                            fx.Disc(target,PoolRadius,.83f);
                            fx.Burst(target,t-hit,PoolRadius);
                        }
                        else if(t>=1.32f)
                        {
                            fx.Warning(target,PoolRadius,InverseLerp(1.32f,hit,t));
                            if (t>=Spit)
                            {
                                float u = InverseLerp(Spit,hit,t);
                                var point = Vector3.Lerp(s.launch,target,u) + Vector3.up*(u*(1-u)*15);
                                fx.Drop(point,.19f);
                            }
                        }
                    }
                    break;
            }
            fx.Draw();
        }

        // One dynamic mesh per pooled boss. Geometry is built in world space so
        // a locked warning and a moving player never rotate a launched ink drop.
        sealed class BossEffects
        {
            readonly Mesh mesh;
            readonly MeshRenderer renderer;
            readonly Material material;
            readonly List<Vector3> points = new List<Vector3>(4000);
            readonly List<Color> colors = new List<Color>(4000);
            readonly List<int> indices = new List<int>(5400);
            static readonly Color ink = new Color32(55,23,48,255), coral = new Color32(255,72,51,255),
                peach = new Color32(255,204,118,255);
            BattleSession game;
            Transform frame;

            internal BossEffects(Transform parent)
            {
                var obj = new GameObject("Boss telegraphs");
                frame = obj.transform;
                frame.SetParent(parent,false);
                mesh = new Mesh {name="Boss telegraphs"};
                mesh.MarkDynamic();
                obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = obj.AddComponent<MeshRenderer>();
                material = new Material(Resources.Load<Shader>("Battle_Shader_BossInk"));
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            public void Dispose()
            {
                Object.Destroy(mesh);
                Object.Destroy(material);
            }
            public void Clear() => renderer.enabled = false;
            public void Begin(BattleSession owner)
            {
                game=owner;
                points.Clear();
                indices.Clear();
                colors.Clear();
            }

            public void Draw()
            {
                mesh.Clear();
                renderer.enabled = points.Count>0;
                if (!renderer.enabled) return;
                mesh.SetVertices(points);
                mesh.SetColors(colors);
                mesh.SetTriangles(indices,0);
            }

            Vector3 Floor(Vector3 at) => game.GroundBelow(at+Vector3.up*.85f)+Vector3.up*.065f;
            static Vector3 Rad(float a) => new Vector3(Cos(a),0,Sin(a));

            void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color color,float alpha)
            {
                color.a=Clamp01(alpha);
                int n=points.Count;
                points.Add(frame.InverseTransformPoint(a));
                points.Add(frame.InverseTransformPoint(b));
                points.Add(frame.InverseTransformPoint(c));
                points.Add(frame.InverseTransformPoint(d));
                colors.Add(color); colors.Add(color); colors.Add(color); colors.Add(color);
                indices.Add(n); indices.Add(n+1); indices.Add(n+2);
                indices.Add(n); indices.Add(n+2); indices.Add(n+3);
            }

            void Ring(Vector3 centre,float r,float width,Color color,float alpha)
            {
                if (r<.01f || alpha<=0) return;
                float inner=Max(0,r-width);
                int count=r>2?48:24;
                Vector3 a=default,b=default;
                Vector3 mid=centre+Vector3.up*.068f;
                // Small impact circles share a local tangent instead of casting
                // one terrain ray per vertex (seven simultaneous landing sites).
                RaycastHit surface = default;
                bool flat = r <= 1.1f && game.ground.Raycast(
                    new Ray(centre + Vector3.up*1.5f,Vector3.down),out surface,4f);
                Vector3 normal = flat ? surface.normal : Vector3.up;
                for(int i=0;i<=count;i++)
                {
                    var dir=Rad(i*PI*2/count);
                    if (flat) dir.y = -Vector3.Dot(dir,normal)/Max(.6f,normal.y);
                    var u=flat ? mid+dir*r : Floor(centre+dir*r);
                    var v=inner==0?mid:u-dir*(r-inner);
                    if(i>0) Quad(a,b,v,u,color,alpha);
                    a=u; b=v;
                }
            }

            public void Lane(Vector3 p,Vector3 dir,float length,float width,float progress,bool locked)
            {
                var right=Vector3.Cross(Vector3.up,dir);
                Color edge=locked?peach:coral;
                int steps=CeilToInt(length);
                Vector3 a=default,b=default;
                for(int i=0;i<=steps;i++)
                {
                    var c=p+dir*(length*i/steps);
                    var l=Floor(c-right*width);
                    var r=Floor(c+right*width);
                    if(i>0)
                    {
                        Quad(a,b,r,l,coral,.17f+progress*.21f);
                        Quad(a,l,l+right*.1f,a+right*.1f,edge,.96f);
                        Quad(b,r,r-right*.1f,b-right*.1f,edge,.96f);
                    }
                    if(i==steps) Quad(l,r,r-dir*.1f,l-dir*.1f,edge,1);
                    a=l; b=r;
                }
                var front=Floor(p+dir*(length*progress));
                Quad(front-right*width,front+right*width,front+right*width-dir*.115f,front-right*width-dir*.115f,peach,1);
            }

            public void Warning(Vector3 p,float r,float u)
            {
                Ring(p,r,r,coral,.12f+.21f*u);
                Ring(p,r,.09f,coral,1);
                Ring(p,r*Clamp01(u),.068f,peach,.98f);
            }
            public void Wave(Vector3 p,float elapsed,float radius)
            {
                if(elapsed<0 || elapsed>WaveTime) return;
                float r=radius*elapsed/WaveTime;
                Ring(p,r+.32f,.64f,ink,.88f);
                Ring(p,r+.32f,.10f,peach,1);
                Ring(p,r,.09f,coral,1);
            }
            public void Disc(Vector3 p,float r,float alpha)
            {
                Ring(p,r,r,ink,alpha);
                Ring(p,r,.071f,coral,alpha);
            }

            public void Drop(Vector3 p,float r)
            {
                var x=game.eyes.transform.right*r;
                var y=game.eyes.transform.up*r;
                Vector3 prev=x;
                for(int i=1;i<=9;i++)
                {
                    float a=2*PI*i/9;
                    Vector3 next=Cos(a)*x+Sin(a)*y*1.29f;
                    Quad(p,p+prev,p+next,p,ink,1);
                    prev=next;
                }
                Quad(p,p+x*.56f,p+x*.48f+y*.5f,p+y*.66f,coral,1);
            }

            public void Surface(Vector3 p,float t)
            {
                float ripple = InverseLerp(.57f,1.47f,t);
                if (ripple>0 && ripple<1)
                    Ring(p,.53f+1.09f*ripple,.041f,peach,.68f*Sin(PI*ripple));
                Burst(p,t-BreachAt,2.23f);
            }

            // Two expanding layers of dust and a faster, ballistic spray of grit.
            // Camera-facing fans have a translucent centre and a feathered edge.
            public void Impact(Vector3 p,float elapsed)
            {
                if (elapsed<0 || elapsed>1.24f) return;
                float wave = Clamp01(elapsed/.34f);
                if (wave<1) Ring(p,.84f+2.25f*wave*(2-wave),.17f*(1-wave),peach,.8f*(1-wave));
                var x=game.eyes.transform.right;
                var y=game.eyes.transform.up;
                for(int i=0;i<28;i++)
                {
                    float seed = .5f+.5f*Sin(13.7f*i);
                    bool outer = i<16;
                    float u = (elapsed-(outer?0:.06f)-.042f*seed)/(.85f+.28f*seed);
                    if (u<=0 || u>=1) continue;
                    var ray = Rad(i*2.4f);
                    float spread = 1-Pow(1-u,4);
                    float radius = .65f+spread*((outer?1.86f:1.04f)+.78f*seed);
                    var at = p+ray*radius+Vector3.up*(.065f+u*(.4f+.41f*seed));
                    float size = (.27f+.58f*spread)*(.72f+.52f*seed);
                    float opacity = (.88f-.19f*seed)*(1-SmoothStep(0,1,u));
                    var tint = Color.Lerp(new Color(.49f,.275f,.21f),new Color(.97f,.77f,.57f),.33f+.55f*seed);
                    Puff(at,x*size,y*size*(.49f+.38f*seed),tint,opacity);
                    Puff(at+x*(.39f*size)+y*(.3f*size),x*size*.55f,y*size*.53f,tint,opacity*.69f);
                }
                for(int i=0;i<22;i++)
                {
                    float seed = .5f+.5f*Cos(i*15.6f);
                    float u = elapsed/(.32f+.36f*seed);
                    if (u>=1) continue;
                    var at = p+Rad(i*2.4f)*(.72f+u*(1.35f+1.44f*seed))
                        +Vector3.up*(.075f+u*(1-u)*(1.6f+3.36f*seed));
                    float r = .066f*(1-u);
                    Quad(at-x*r,at+y*r*1.7f,at+x*r,at-y*r,ink,1-u*u);
                }
            }

            void Puff(Vector3 p,Vector3 x,Vector3 y,Color tint,float opacity)
            {
                int centre=points.Count;
                points.Add(frame.InverseTransformPoint(p));
                tint.a=opacity;
                colors.Add(tint);
                tint.a=0;
                const int sides=10;
                for(int j=0;j<sides;j++)
                {
                    float a=j*2*PI/sides;
                    points.Add(frame.InverseTransformPoint(p+x*Cos(a)+y*Sin(a)));
                    colors.Add(tint);
                    indices.Add(centre);
                    indices.Add(centre+1+j);
                    indices.Add(centre+1+(j+1)%sides);
                }
            }

            public void Burst(Vector3 p,float elapsed,float extent)
            {
                if(elapsed<0 || elapsed>.55f) return;
                float u=elapsed/.55f;
                Ring(p,extent*u*(2-u),.14f*(1-u),coral,1-u);
                for(int i=0;i<13;i++)
                {
                    Vector3 point=p+Rad(i*2.4f)*(extent*(.28f+.74f*u))+
                        Vector3.up*(u*(1-u)*(2.4f+Sin(i*11)));
                    Drop(point,.072f*(1-u));
                }
            }
            public void Dust(Vector3 p,Vector3 dir,float elapsed,float distance)
            {
                // Reconstruct each print from the distance swept by the motor.
                // Earlier puffs stay on the ground as the next foot comes forward.
                var side=Vector3.Cross(Vector3.up,dir);
                var x=game.eyes.transform.right;
                var y=game.eyes.transform.up;
                for(int step=0;step<BoundsPerRun;step++)
                for(int leg=0;leg<4;leg++)
                {
                    bool front=leg<2, left=(leg&1)==0;
                    float phase=step+.235f+(left?0:LeadDelay)+(front?0:1-HindLead);
                    float u=(elapsed-phase*(RunEnd-Windup)/BoundsPerRun)/.32f;
                    if (u<0 || u>=1) continue;
                    float along=phase*ChargeRange/BoundsPerRun-distance+(front?.55f:-.57f);
                    var print=Floor(p+dir*along+side*((left?-1:1)*(front?.68f:.43f)));
                    float r=.115f+.34f*u;
                    var centre=print-dir*(.42f*u)+Vector3.up*(.29f*u);
                    float opacity=.76f*(1-u*u);
                    Puff(centre,x*r,y*r*.8f,new Color(.61f,.33f,.26f),opacity);
                    Puff(centre-dir*(.6f*r)+y*(.36f*r),x*r*.69f,y*r*.56f,
                        new Color(.9f,.68f,.53f),opacity*.76f);
                }
            }
        }
    }
}
