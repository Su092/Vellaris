using S.Battle;
using S.Player;
using UnityEngine;

namespace S.World
{
    // Scene-local presentation. RG stores compression and remaining lifetime in world XZ.
    [DisallowMultipleComponent, RequireComponent(typeof(LandscapePlayArea),typeof(MeshCollider))]
    public sealed class LandscapeSnow : MonoBehaviour
    {
        [SerializeField] LandscapeWalkTest walker;
        [SerializeField] Shader stampShader;
        [SerializeField] Material powder;
        [SerializeField, Range(3,4)] float refillSeconds = 3.5f;
        const int Size = 2048, Capacity = 256;
        static readonly int Cover = Shader.PropertyToID("_SnowCover");
        static readonly int Map = Shader.PropertyToID("_SnowMap");
        readonly Vector3[] corners = new Vector3[Capacity * 4];
        readonly Vector4[] marks = new Vector4[Capacity * 4];
        MaterialPropertyBlock block;
        RenderTexture activeMask, spare;
        MeshRenderer surface;
        MeshCollider terrain;
        Material brush;
        Mesh batch;
        ParticleSystem puffs;
        CharacterController capsule;
        BattleSession session;
        Vector2 bias;
        float iceLevel;
        float scale, elapsed, refillCarry, sincePrint, stride, airborne;
        bool wasGrounded, left, sampled;
        Vector3 previous;
        int count, flakes;
        uint seed = 17423;

        void OnEnable()
        {
            block = new MaterialPropertyBlock();
            terrain = GetComponent<MeshCollider>();
            surface = GetComponent<MeshRenderer>();
            // Use the same shoreline as the snow shader. Other snow materials have no lake.
            var material = surface.sharedMaterial;
            iceLevel = material && material.HasProperty("_IceLevel")
                ? material.GetFloat("_IceLevel") : float.NegativeInfinity;
            var area = GetComponent<LandscapePlayArea>();
            scale = .5f / (area.Radius + 4f);
            bias = Vector2.one * .5f - area.Centre * scale;
            capsule = walker.GetComponent<CharacterController>();
            session = walker.GetComponent<BattleSession>();
            brush = new Material(stampShader) { hideFlags = HideFlags.DontSave };
            batch = new Mesh { name = "Snow contact quads", hideFlags = HideFlags.DontSave };
            batch.MarkDynamic();
            activeMask = NewMask();
            spare = NewMask();
            Bind();
            var go = new GameObject("Snow powder",typeof(ParticleSystem));
            go.transform.SetParent(transform, false);
            puffs = go.GetComponent<ParticleSystem>();
            puffs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = puffs.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = .74f;
            main.maxParticles = 420;
            main.loop = true;
            var emission = puffs.emission;
            emission.enabled = false;
            var shape = puffs.shape;
            shape.enabled = false;
            var fade = puffs.sizeOverLifetime;
            fade.enabled = true;
            fade.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0,1,1,0));
            puffs.GetComponent<ParticleSystemRenderer>().sharedMaterial = powder;
            puffs.randomSeed = 17423;
            puffs.Play();
            sampled = false;
            elapsed = refillCarry = stride = airborne = count = flakes = 0;
            sincePrint = refillSeconds * 2;
        }

        static RenderTexture NewMask()
        {
            var rt = new RenderTexture(Size, Size, 0, RenderTextureFormat.RG16, RenderTextureReadWrite.Linear)
            {
                name = "Snow compression", wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave
            };
            rt.Create();
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(false,true,Color.clear);
            RenderTexture.active = old;
            return rt;
        }

        void Bind()
        {
            // Preserve the arena boundary and the projected scenery shadows.
            surface.GetPropertyBlock(block);
            block.SetTexture(Cover,activeMask);
            block.SetVector(Map,new Vector4(bias.x,bias.y,scale,1f/Size));
            surface.SetPropertyBlock(block);
        }

        void OnDisable()
        {
            if (surface)
            {
                surface.GetPropertyBlock(block);
                block.SetTexture(Cover, Texture2D.blackTexture);
                block.SetVector(Map, Vector4.zero);
                surface.SetPropertyBlock(block);
            }
            if (puffs) Destroy(puffs.gameObject);
            Destroy(activeMask);
            Destroy(spare);
            Destroy(batch);
            Destroy(brush);
        }

        float Next()
        {
            // Never advance the random stream for drops, weapons or enemy spawns.
            seed = unchecked(1664525u * seed + 1013904223u);
            return (seed >> 8) / 16777216f;
        }

        void Spray(Vector3 at, int amount, float speed)
        {
            if (at.y < iceLevel) return;
            for (int j = 0; j < amount && flakes < 96; j++, flakes++)
            {
                float a = Next() * 6.283185f;
                var d = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                puffs.Emit(new ParticleSystem.EmitParams
                {
                    position = at + d*.08f + Vector3.up*.055f,
                    velocity = (d*(.28f+Next()) + Vector3.up*(.55f+Next())) * speed,
                    startLifetime = .14f + .22f*Next(),
                    startSize = .034f + Next()*.09f,
                    startColor = new Color32(255,255,255,195)
                },1);
            }
        }

        void Print(Vector3 p, Vector2 axis, float width, float length, float depth, float halfSweep = 0f)
        {
            if (p.y < iceLevel || count >= Capacity) return;
            Vector2 c = new Vector2(p.x,p.z)*scale + bias;
            Vector2 f = axis*((length+halfSweep)*scale), s = new Vector2(axis.y,-axis.x)*(width*scale);
            int k = (count++)*4;
            corners[k]=c-s-f; corners[k+1]=c+s-f; corners[k+2]=c+s+f; corners[k+3]=c-s+f;
            // Sweep the brush between frame positions, keeping the two end caps round.
            float span = halfSweep / length;
            float end = 1f + span;
            marks[k]=new Vector4(-1,-end,depth,span); marks[k+1]=new Vector4(1,-end,depth,span);
            marks[k+2]=new Vector4(1,end,depth,span); marks[k+3]=new Vector4(-1,end,depth,span);
        }

        internal void Impact(Vector3 at, float radius, bool blast = false)
        {
            if (!isActiveAndEnabled || !terrain) return;
            float reach = blast ? Mathf.Clamp(radius, .5f, 3f) : .16f;
            if (!terrain.Raycast(new Ray(at+Vector3.up*reach, Vector3.down),out var hit,reach*2f)) return;
            if (hit.point.y < iceLevel) return;
            float r = Mathf.Clamp(radius,.25f,3f);
            Print(hit.point,Vector2.up,r,r,1f);
            if (blast && r > .62f)
            {
                // Disturb the edge in small lobes where the blast throws loose snow.
                for (int i = 0; i < 9; i++)
                {
                    float a = (i + Next() * .48f) * .69813f;
                    var axis = new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                    var edge = hit.point + new Vector3(axis.x,0,axis.y) * (.8f*r);
                    Print(edge,axis,r*.135f,r*(.23f+.24f*Next()),.38f+.3f*Next());
                }
            }
            Spray(hit.point,blast ? 25 : 7,blast ? 2.3f : 1.34f);
        }

        internal void TrackEnemy(Vector3 p, float radius, ref Vector3 last)
        {
            if (!isActiveAndEnabled || count >= Capacity - 24 || (p-walker.transform.position).sqrMagnitude > 42*42) return;
            Vector2 delta = new Vector2(p.x-last.x,p.z-last.z);
            float step = Mathf.Clamp(radius*1.2f,.46f,1.2f);
            if (delta.sqrMagnitude < step*step) return;
            last = p;
            if (delta.sqrMagnitude > 9f) return;
            float w = Mathf.Clamp(radius*.67f,.16f,.72f);
            Print(p,delta.normalized,w,w*1.34f,.69f);
        }

        void TrackWalker(float dt)
        {
            Vector3 p = walker.transform.position;
            bool down = capsule.isGrounded && terrain.Raycast(new Ray(p+Vector3.up*.28f,Vector3.down),out _,.54f);
            var travel = p - previous;
            previous = p;
            if (!sampled || travel.sqrMagnitude > 16f)
            {
                sampled = true;
                wasGrounded = down;
                stride = airborne = 0;
                return;
            }
            if (!down)
            {
                if (wasGrounded && travel.y > .025f) Impact(p-travel,.31f);
                airborne += dt;
                wasGrounded = false;
                stride = 0;
                return;
            }
            if (!wasGrounded && airborne > .14f)
            {
                Print(p,Vector2.up,.55f,.49f,1);
                Spray(p,18,1.86f);
            }
            wasGrounded = true;
            airborne = 0;
            Vector2 v = new Vector2(travel.x,travel.z);
            float d = v.magnitude;
            if (d < .0001f) return;
            v /= d;
            if (walker.SprintRemaining > 0)
            {
                Print(p-travel*.5f,v,.34f,.34f,1,d*.5f);
                Spray(p,4,1.49f);
                stride = .4f;
                return;
            }
            stride += d;
            while (stride >= .54f)
            {
                stride -= .54f;
                left = !left;
                var foot = p - travel*(stride/d) + new Vector3(v.y,0,-v.x)*(left ? .112f : -.112f);
                Print(foot,v,.155f,.235f,.98f);
                Spray(foot,3,.86f);
            }
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0 || !session.Playing) return;
            TrackWalker(dt);
            flakes = 0;
            elapsed += dt;
            sincePrint += dt;
            if (elapsed >= .125f)
            {
                if (sincePrint <= refillSeconds*1.25f || count > 0)
                {
                    // Carry fractional timer units forward so refill time is independent of frame rate.
                    refillCarry += elapsed * 255f / Mathf.Max(1,refillSeconds);
                    int units = Mathf.FloorToInt(refillCarry);
                    refillCarry -= units;
                    brush.SetFloat("_Refill",units / 255f);
                    Graphics.Blit(activeMask,spare,brush,1);
                    (activeMask,spare) = (spare,activeMask);
                    Bind();
                }
                elapsed = 0;
            }
            if (count == 0) return;
            sincePrint = 0;
            batch.Clear(false);
            batch.SetVertices(corners,0,count*4);
            batch.SetUVs(0,marks,0,count*4);
            batch.SetIndices(indices,0,count*6,MeshTopology.Triangles,0,false);
            var old = RenderTexture.active;
            try
            {
                RenderTexture.active = activeMask;
                if (brush.SetPass(0)) Graphics.DrawMeshNow(batch,Matrix4x4.identity);
            }
            finally { RenderTexture.active = old; count = 0; }
        }

        static readonly int[] indices = Indices();
        static int[] Indices()
        {
            var result = new int[Capacity*6];
            for (int i = 0; i < Capacity; i++)
            {
                int k=i*6,v=i*4;
                result[k]=v; result[k+1]=v+1; result[k+2]=v+2;
                result[k+3]=v; result[k+4]=v+2; result[k+5]=v+3;
            }
            return result;
        }
    }
}
