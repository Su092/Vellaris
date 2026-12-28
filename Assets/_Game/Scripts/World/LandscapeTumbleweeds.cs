using System;
using System.Collections.Generic;
using S.Battle;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.World
{
    // Only the canyon grove owns a wind field. Motion never consumes the battle RNG.
    [DefaultExecutionOrder(-150), DisallowMultipleComponent]
    public sealed class LandscapeTumbleweeds : MonoBehaviour
    {
        [SerializeField] BattleSession battle;
        [SerializeField] Mesh[] rollingMeshes;
        [SerializeField] Mesh pair, big, little;
        [SerializeField] Material contactShadow;
        [SerializeField] Vector2 turnInterval = new Vector2(12,22);
        [SerializeField] Vector2 speedRange = new Vector2(.62f,1.4f);

        sealed class Weed
        {
            public Transform root;
            public Vector3 centre, offset, extents;
            public Quaternion rotation;
            public float heading, target, nextTurn, speed, phase, avoidUntil;
        }

        readonly List<Weed> weeds = new List<Weed>();
        readonly HashSet<MeshFilter> moving = new HashSet<MeshFilter>();
        readonly RaycastHit[] hits = new RaycastHit[12];
        readonly System.Random random = new System.Random();
        MeshCollider terrain;
        LandscapePlayArea area;
        Mesh shadows;
        Vector3[] vertices;
        float clock;
        internal bool IsRolling(MeshFilter filter) => moving.Contains(filter);

        float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

        void Awake()
        {
            terrain = battle.ground;
            area = terrain.GetComponent<LandscapePlayArea>();
            foreach (var filter in GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == pair)
                {
                    // The two original centres are baked into the two source meshes.
                    var second = new GameObject("Wind - smaller ball",typeof(MeshFilter),typeof(MeshRenderer));
                    second.transform.SetParent(transform,false);
                    second.transform.SetPositionAndRotation(filter.transform.position,filter.transform.rotation);
                    second.transform.localScale = filter.transform.localScale;
                    second.GetComponent<MeshRenderer>().sharedMaterial = filter.GetComponent<MeshRenderer>().sharedMaterial;
                    var child = second.GetComponent<MeshFilter>();
                    child.sharedMesh = little;
                    filter.sharedMesh = big;
                    Add(child);
                    Add(filter);
                }
                else if (Array.IndexOf(rollingMeshes,filter.sharedMesh) >= 0) Add(filter);
            }

            vertices = new Vector3[weeds.Count*4];
            var uv = new Vector2[vertices.Length];
            var indices = new int[weeds.Count*6];
            for (int i=0; i<weeds.Count; i++)
            {
                int j=i*4, k=i*6;
                uv[j]=Vector2.zero; uv[j+1]=Vector2.right;
                uv[j+2]=Vector2.one; uv[j+3]=Vector2.up;
                indices[k]=j; indices[k+1]=j+1; indices[k+2]=j+2;
                indices[k+3]=j; indices[k+4]=j+2; indices[k+5]=j+3;
            }
            shadows = new Mesh { name="Moving tumbleweed shadows" };
            shadows.MarkDynamic();
            shadows.vertices=vertices;
            shadows.uv=uv;
            shadows.triangles=indices;
        }

        void Add(MeshFilter f)
        {
            moving.Add(f);
            var t=f.transform;
            var b=f.sharedMesh.bounds;
            var centre=t.TransformPoint(b.center);
            float angle=Range(0,360);
            var inward=area.Centre-new Vector2(centre.x,centre.z);
            if (inward.magnitude>area.Radius-7)
                angle=Mathf.Atan2(inward.x,inward.y)*Mathf.Rad2Deg;
            weeds.Add(new Weed {
                root=t, centre=centre, offset=Vector3.Scale(b.center,t.lossyScale),
                extents=Vector3.Scale(b.extents,t.lossyScale), rotation=t.rotation,
                heading=angle, target=angle, nextTurn=Range(turnInterval.x,turnInterval.y),
                speed=Range(speedRange.x,speedRange.y), phase=Range(0,6.28f)
            });
        }

        void LateUpdate()
        {
            float dt = battle.Playing ? Mathf.Min(Time.deltaTime,.1f) : 0;
            clock += dt;
            for (int i=0; i<weeds.Count; i++) Roll(weeds[i],i*4,dt);
            shadows.SetVertices(vertices);
            var settings=new RenderParams(contactShadow) {
                shadowCastingMode=ShadowCastingMode.Off, receiveShadows=false,
                layer=gameObject.layer, lightProbeUsage=LightProbeUsage.Off
            };
            Graphics.RenderMesh(settings,shadows,0,Matrix4x4.identity);
        }

        void Roll(Weed w,int index,float dt)
        {
            if (clock >= w.nextTurn)
            {
                w.target += Range(24,64)*(random.Next(2)==0 ? -1 : 1);
                w.nextTurn = clock + Range(turnInterval.x,turnInterval.y);
            }

            var p=w.centre;
            var fromCentre=new Vector2(p.x,p.z)-area.Centre;
            float radius=(w.extents.x+w.extents.y+w.extents.z)/3;
            bool avoiding=clock<w.avoidUntil;
            w.heading=Mathf.MoveTowardsAngle(w.heading,w.target,dt*(avoiding?92:16));
            Vector3 heading=Quaternion.Euler(0,w.heading,0)*Vector3.forward;
            float speed=w.speed*(1+.19f*Mathf.Sin(.66f*clock+w.phase));
            bool blocked=false;
            Vector3 normal=Vector3.zero;
            var probe = new Vector2(p.x + heading.x, p.z + heading.z);
            if (!area.Contains(probe, radius))
            {
                var inside = area.ClampPosition(probe, radius + .1f) - probe;
                normal = new Vector3(inside.x, 0f, inside.y).normalized;
                blocked = true;
            }
            else if (fromCentre.magnitude>area.Radius-radius-1 && Vector2.Dot(fromCentre,new Vector2(heading.x,heading.z))>0)
            {
                normal=new Vector3(-fromCentre.x,0,-fromCentre.y).normalized;
                blocked=true;
            }
            else
            {
                int n=Physics.SphereCastNonAlloc(p,radius*.68f,heading,hits,1.25f,
                    BattleSession.MapMask,QueryTriggerInteraction.Ignore);
                float nearest=float.MaxValue;
                for(int i=0;i<n;i++)
                {
                    var hit=hits[i];
                    if (hit.collider==terrain || hit.distance>=nearest || hit.normal.y>.8f) continue;
                    nearest=hit.distance;
                    normal=hit.normal;
                    blocked=true;
                }
                if (blocked) speed *= Mathf.SmoothStep(0,1,Mathf.InverseLerp(.19f,1.22f,nearest));
            }
            if (blocked && !avoiding)
            {
                normal.y=0;
                normal=normal.sqrMagnitude>.01f?normal.normalized:-heading;
                var away=Vector3.Reflect(heading,normal)+normal*.65f;
                w.target=Mathf.Atan2(away.x,away.z)*Mathf.Rad2Deg;
                w.avoidUntil=clock+2.3f;
                w.nextTurn=clock+Range(turnInterval.x,turnInterval.y);
            }

            var next=p+heading*(dt*speed);
            var limited = area.ClampPosition(new Vector2(next.x, next.z), radius);
            next.x = limited.x;
            next.z = limited.y;
            if(!terrain.Raycast(new Ray(next+Vector3.up*6f,Vector3.down),out var floor,14f))return;
            var travel=Vector3.ProjectOnPlane(heading,floor.normal).normalized;
            var axis=Vector3.Cross(floor.normal,travel);
            w.rotation=Quaternion.AngleAxis(dt*speed/radius*Mathf.Rad2Deg,axis)*w.rotation;
            // Support the rotating ellipsoid on the slope, not the original bottom pivot.
            float lift=Vector3.Scale(Quaternion.Inverse(w.rotation)*floor.normal,w.extents).magnitude;
            w.centre=floor.point+Vector3.up*(lift*.94f/Mathf.Max(.65f,floor.normal.y));
            w.root.SetPositionAndRotation(w.centre-w.rotation*w.offset,w.rotation);

            // One cheap batch of soft footprints instead of rebuilding the static shadow atlas.
            var along=Vector3.ProjectOnPlane(new Vector3(.55f,0,.4f),floor.normal).normalized;
            var right=Vector3.Cross(floor.normal,along)*radius*1.1f;
            var centre=floor.point+floor.normal*.026f+along*(radius*.53f);
            along*=radius*1.45f;
            vertices[index]=centre-right-along;
            vertices[index+1]=centre+right-along;
            vertices[index+2]=centre+right+along;
            vertices[index+3]=centre-right+along;
        }

        void OnDestroy()
        {
            if (shadows) Destroy(shadows);
        }
    }
}
