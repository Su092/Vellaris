using System.Collections.Generic;
using S.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace S.Battle
{
    // Runtime mesh catalogue and pooled presentation. Rules remain owned by BattleSession and SpecialAmmo.
    internal sealed class SpecialAmmoPresentation : MonoBehaviour
    {
        const string ResourcePath = "SpecialAmmo/";
        const int MaxTransientEffects = 96;
        static readonly int LightGlaze = Shader.PropertyToID("_LightGlaze");
        readonly Dictionary<string,Mesh> meshes = new Dictionary<string,Mesh>();
        readonly Stack<GameObject> idle = new Stack<GameObject>();
        readonly List<Cue> cues = new List<Cue>();
        readonly Dictionary<BattleEnemy,Mark> marks = new Dictionary<BattleEnemy,Mark>();
        readonly List<BattleEnemy> removed = new List<BattleEnemy>();
        readonly Stack<RawImage> images = new Stack<RawImage>();
        Material laserGlaze;
        internal Material EnergyStroke { get; private set; }
        internal Mesh BrushQuad { get; private set; }
        internal Material ParticleBrush { get; private set; }
        BattleSession game;
        Material palette;
        Texture2D atlas;
        Canvas canvas;
        GameObject muzzleCharge;
        bool chargeReady;
        internal Vector3 PaluMuzzle { get; private set; } = new Vector3(0,.5f,.4f);

        struct Cue
        {
            public GameObject Object;
            public Vector3 Point, Move, Spin;
            public Quaternion Rotation;
            public float Age, Life, Size, Start, End;
        }
        sealed class Mark
        {
            public RawImage Image;
            public int Generation, Count;
            public float BurstUntil;
        }

        internal void Bind(BattleSession owner)
        {
            game = owner;
            var stroke = Resources.Load<Shader>(ResourcePath+"Battle_Shader_EnergyStroke");
            EnergyStroke = new Material(stroke) { name="瓷白激光" };
            ParticleBrush = new Material(stroke) { name="引力釉彩粒子" };
            BrushQuad = GravityFieldParticles.CreateBrushMesh();
            ParticleBrush.SetFloat("_Petal", 1);
            var catalogue = Resources.Load<GameObject>(ResourcePath+"Battle_Model_SpecialAmmo");
            if (catalogue)
            {
                foreach (var item in catalogue.GetComponentsInChildren<MeshFilter>(true))
                    if (item.sharedMesh && item.TryGetComponent(out MeshRenderer surface))
                    {
                        meshes[item.name] = item.sharedMesh;
                        if (!palette) palette = surface.sharedMaterial;
                    }
                var socket = catalogue.transform.Find("PaluMuzzle");
                if (socket) PaluMuzzle = socket.localPosition;
            }
            if (palette)
            {
                laserGlaze = new Material(palette) { name="浅青激光釉" };
                laserGlaze.SetFloat(LightGlaze, 1);
            }
            atlas = Resources.Load<Texture2D>(ResourcePath+"Battle_atlas_FocusProgress");
            if (!catalogue || !atlas) Debug.LogWarning("Special ammunition presentation assets are incomplete.", owner);
        }

        internal bool TryFlight(Shot shot, out Mesh mesh, out Material material)
        {
            string key = shot.Kind switch
            {
                Part.Gravity => "GravityProjectile",
                Part.Magnet => shot.Positive ? "MagnetPositiveProjectile" : "MagnetNegativeProjectile",
                Part.Palu => "PaluThrowOrb",
                _ => null
            };
            material = palette;
            mesh = null;
            return key != null && palette && meshes.TryGetValue(key, out mesh);
        }

        internal GameObject Model(string key,string label,Vector3 point,Quaternion rotation,float size)
        {
            if (!palette || !meshes.TryGetValue(key,out var mesh)) return null;
            var obj = new GameObject(label,typeof(MeshFilter),typeof(MeshRenderer));
            Attach(obj,point,rotation,size);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            SetSurface(obj.GetComponent<MeshRenderer>(),key);
            return obj;
        }

        void Attach(GameObject obj,Vector3 point,Quaternion rotation,float size)
        {
            obj.transform.SetParent(game.ground.transform,false);
            obj.transform.SetPositionAndRotation(point,rotation);
            obj.transform.localScale = Vector3.one*size;
        }

        void SetSurface(MeshRenderer renderer,string key)
        {
            renderer.sharedMaterial = key.StartsWith("Laser",System.StringComparison.Ordinal) ? laserGlaze : palette;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.SetPropertyBlock(null);
        }

        internal static Quaternion OnSurface(Vector3 normal)
        {
            if (normal.sqrMagnitude < .0001f) return Quaternion.identity;
            return Quaternion.FromToRotation(Vector3.up,normal.normalized);
        }

        internal void Play(string key,Vector3 point,Quaternion rotation,float size,float life,
            float start = .3f,float end = 1.35f,Vector3 move = default,Vector3 spin = default)
        {
            if (!palette || !meshes.TryGetValue(key,out var mesh) || cues.Count >= MaxTransientEffects) return;
            var obj = idle.Count == 0
                ? new GameObject(key+" FX",typeof(MeshFilter),typeof(MeshRenderer))
                : idle.Pop();
            obj.name = key+" FX";
            Attach(obj,point,rotation,size*start);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            SetSurface(obj.GetComponent<MeshRenderer>(),key);
            obj.SetActive(true);
            cues.Add(new Cue { Object=obj, Point=point, Rotation=rotation, Life=life,
                Size=size, Start=start, End=end, Move=move, Spin=spin });
        }

        internal void UpdateModifierReady(float progress, Vector3 origin, Vector3 direction)
        {
            bool ready = progress >= .99999f;
            if (ready && !chargeReady)
                game.ModifierArt.Ring(origin+direction*.09f, direction, .24f, .26f);
            chargeReady = ready;
        }

        internal void UpdateCharge(float fraction,Vector3 origin,Vector3 direction)
        {
            if (fraction <= 0 || !game.Playing)
            {
                chargeReady = false;
                if (muzzleCharge) muzzleCharge.SetActive(false);
                return;
            }
            var rotation = Quaternion.LookRotation(direction,Vector3.up)*Quaternion.Euler(90f,0,0);
            var scale = chargeReady ? .36f : Mathf.Lerp(.15f,.32f,Mathf.Sqrt(fraction))*(1+.075f*Mathf.Sin(Time.time*20));
            if (!muzzleCharge) muzzleCharge = Model("LaserMuzzleCharge","蓄力枪口",origin,rotation,scale);
            if (!muzzleCharge) return;
            muzzleCharge.SetActive(true);
            muzzleCharge.transform.SetPositionAndRotation(origin+direction*.06f,rotation*Quaternion.Euler(0,Time.time*85,0));
            muzzleCharge.transform.localScale=Vector3.one*scale;
        }

        internal void Hatch(Vector3 point)
        {
            var origin=point+Vector3.up*.39f;
            Play("PaluHatchUpper",origin,Quaternion.identity,.61f,.40f,1f,1f,
                new Vector3(-.27f,.33f,.12f),new Vector3(160,0,-98));
            Play("PaluHatchLower",origin,Quaternion.identity,.61f,.37f,1f,.88f,
                new Vector3(.24f,-.06f,-.12f),new Vector3(40,32,-78));
            for (int i=0;i<3;i++)
            {
                float a=(i+.37f)*Mathf.PI*2/3;
                Vector3 outward=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                Play("PaluHatchChip"+(i+1),origin+outward*.20f,Quaternion.Euler(0,a*Mathf.Rad2Deg,0),.87f,
                    .32f+i*.035f,.8f,1.05f,outward*.36f+Vector3.up*.26f,new Vector3(130,-35,85));
            }
        }

        internal void Focus(BattleEnemy target,int count,bool eighth)
        {
            if (!atlas || !target || target.Hp <= 0) return;
            if (!marks.TryGetValue(target,out var mark))
            {
                mark = new Mark { Image=GetImage(), Generation=target.SpawnVersion };
                marks.Add(target,mark);
            }
            if (mark.Generation != target.SpawnVersion)
            {
                mark.Generation=target.SpawnVersion;
                mark.BurstUntil=0;
            }
            mark.Count=count;
            if (eighth) mark.BurstUntil=Time.time+.23f;
        }

        RawImage GetImage()
        {
            if (images.Count > 0) return images.Pop();
            if (!canvas)
            {
                canvas=new GameObject("Focus Progress 2D",typeof(Canvas)).GetComponent<Canvas>();
                canvas.transform.SetParent(transform,false);
                canvas.renderMode=RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder=3;
            }
            var obj=new GameObject("Focus progress sprite",typeof(RectTransform),typeof(CanvasRenderer),typeof(RawImage));
            obj.transform.SetParent(canvas.transform,false);
            var image=obj.GetComponent<RawImage>();
            image.texture=atlas;
            image.raycastTarget=false;
            image.enabled=false;
            image.rectTransform.anchorMin=image.rectTransform.anchorMax=Vector2.zero;
            return image;
        }

        internal static Rect FocusFrame(int frame)
        {
            const float cell = 1f/3;
            return new Rect(frame%3*cell,(2-frame/3)*cell,cell,cell);
        }

        void DrawFocus()
        {
            if (!canvas) return;
            canvas.enabled=game.Playing;
            removed.Clear();
            Camera camera=game.eyes;
            float size=Mathf.Clamp(camera.pixelHeight*.043f,24,92);
            foreach (var pair in marks)
            {
                var target=pair.Key;
                var marker=pair.Value;
                bool burst=Time.time<marker.BurstUntil;
                if (!target || !target.isActiveAndEnabled || target.Hp<=0 ||
                    target.SpawnVersion!=marker.Generation || (marker.Count==0 && !burst))
                {
                    marker.Image.enabled=false;
                    images.Push(marker.Image);
                    removed.Add(target);
                    continue;
                }
                var bounds=target.GetComponent<BoxCollider>().bounds;
                var point=new Vector3(bounds.center.x,bounds.max.y+.16f,bounds.center.z);
                var screen=camera.WorldToScreenPoint(point);
                bool onScreen=screen.z > camera.nearClipPlane && screen.x >= 0 && screen.y >= 0 &&
                    screen.x <= camera.pixelWidth && screen.y <= camera.pixelHeight;
                bool visible=game.Playing && onScreen && !Physics.Linecast(camera.transform.position,target.Aim,
                    BattleSession.MapMask,QueryTriggerInteraction.Ignore);
                marker.Image.enabled=visible;
                if (!visible) continue;
                marker.Image.uvRect=FocusFrame(burst ? 8 : marker.Count);
                marker.Image.rectTransform.anchoredPosition=new Vector2(screen.x,screen.y);
                marker.Image.rectTransform.sizeDelta=Vector2.one*(burst ? size*1.14f : size);
            }
            foreach (var target in removed) marks.Remove(target);
        }

        void LateUpdate()
        {
            float dt=game.EffectDeltaTime;
            for (int i=cues.Count-1;i>=0;i--)
            {
                var cue=cues[i];
                if (!cue.Object) { cues.RemoveAt(i); continue; }
                cue.Age+=dt;
                if (cue.Age>=cue.Life)
                {
                    cue.Object.SetActive(false);
                    idle.Push(cue.Object);
                    cues.RemoveAt(i);
                    continue;
                }
                float t=cue.Age/cue.Life;
                var pose=cue.Object.transform;
                pose.SetPositionAndRotation(cue.Point+cue.Move*Mathf.Sin(t*Mathf.PI*.5f),cue.Rotation*Quaternion.Euler(cue.Spin*t));
                float open=Mathf.SmoothStep(cue.Start,cue.End,Mathf.Clamp01(t*2.3f));
                float close=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.60f,1,t));
                pose.localScale=Vector3.one*(cue.Size*open*close);
                cues[i]=cue;
            }
            DrawFocus();
        }

        void OnDestroy()
        {
            if (muzzleCharge) Destroy(muzzleCharge);
            Destroy(laserGlaze);
            Destroy(EnergyStroke);
            Destroy(ParticleBrush);
            Destroy(BrushQuad);
            foreach (var cue in cues) if (cue.Object) Destroy(cue.Object);
            foreach (var obj in idle) if (obj) Destroy(obj);
        }
    }
}
