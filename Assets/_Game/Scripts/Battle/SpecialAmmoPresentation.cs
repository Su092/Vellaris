using System;
using System.Collections.Generic;
using S.Core;
using S.Infrastructure.Content;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    // Runtime mesh catalogue and pooled presentation. Assets resolved once via ContentCatalog.
    internal sealed class SpecialAmmoPresentation : MonoBehaviour
    {
        // One visual sequence per core and battle. No draws from the gameplay random stream.
        readonly Dictionary<Part, int> variants = new Dictionary<Part, int>();
        internal int NextVariant(Part kind)
        {
            variants.TryGetValue(kind, out int value);
            variants[kind] = value == 0 ? -1 : value == -1 ? 1 : 0;
            return value;
        }

        const int MaxTransientEffects = 96;
        static readonly int LightGlaze = Shader.PropertyToID("_LightGlaze");
        readonly Stack<GameObject> idle = new Stack<GameObject>();
        readonly List<Cue> cues = new List<Cue>();
        readonly Dictionary<BattleEnemy, Mark> marks = new Dictionary<BattleEnemy, Mark>();
        readonly List<BattleEnemy> removed = new List<BattleEnemy>();
        readonly Stack<Mark> idleMarks = new Stack<Mark>();
        internal MeteorEffects Meteors { get; private set; }
        internal LanceEffects Lances { get; private set; }
        internal ButterflyEffects Butterflies { get; private set; }
        internal DewBubbleEffects Dew { get; private set; }
        internal TwinLeafEffects Leaves { get; private set; }
        Material leafGlaze;
        Material laserGlaze;
        Mesh gravitySphere;
        Material gravityInk;
        Material ivoryFish, inkFish, ivoryShot, inkShot;
        internal float TwinSphereDiameter => gravitySphere.bounds.size.x;
        internal S.World.GrassForces Gusts { get; private set; }
        internal CoreBrush Brush { get; private set; }
        internal Material TwinLink { get; private set; }
        internal Material TwinImpact { get; private set; }

        static Material TwinMaterial(string name, float style)
        {
            var material = new Material(ContentCatalog.TwinGlaze) { name = name };
            material.SetFloat("_Style", style);
            return material;
        }
        internal Material ChargeLaser { get; private set; }
        Material chargeLight;
        MeshRenderer orb;
        float chargeAge, fullAge = -1f;
        internal static readonly int LaserState = Shader.PropertyToID("_LaserState");
        internal Material EnergyStroke { get; private set; }
        readonly List<Mesh> gravityRims = new List<Mesh>();
        internal Material GravityCollapse { get; private set; }
        internal Mesh NewGravityRim()
        {
            var mesh = GravityFieldParticles.CreateRimMesh();
            gravityRims.Add(mesh);
            return mesh;
        }
        internal Material GravityRim { get; private set; }
        internal Mesh BrushQuad { get; private set; }
        internal Material ParticleBrush { get; private set; }
        BattleSession game;
        Material palette;
        Texture2D atlas;
        Canvas canvas;
        GameObject muzzleCharge;
        bool chargeReady;

        struct Cue
        {
            public GameObject Object;
            public Vector3 Point, Move, Spin, Aspect;
            public Quaternion Rotation;
            public float Age, Life, Size, Start, End;
        }

        sealed class Mark
        {
            public FocusPips Image;
            public int Generation, Count;
            public float Started, Ends;
        }

        internal void Bind(BattleSession owner)
        {
            game = owner;
            if (owner.ground.TryGetComponent<S.World.LandscapeGrassField>(out var grass)) Gusts = grass.Forces;
            ContentCatalog.EnsureLoaded();
            ivoryFish = TwinMaterial("白釉鱼", 1f);
            inkFish = TwinMaterial("墨釉鱼", -1f);
            ivoryShot = TwinMaterial("白釉弹", 2f);
            inkShot = TwinMaterial("墨釉弹", -2f);
            Brush = new CoreBrush(ContentCatalog.CoreBrushShader);
            TwinLink = new Material(ContentCatalog.TwinLink);
            TwinImpact = new Material(ContentCatalog.TwinImpact);
            var stroke = ContentCatalog.EnergyStrokeShader;
            EnergyStroke = new Material(stroke) { name = "瓷白激光" };
            ChargeLaser = new Material(ContentCatalog.ChargeLaserShader) { name = "蓄光炮光束" };
            ParticleBrush = new Material(stroke) { name = "引力釉彩粒子" };
            BrushQuad = GravityFieldParticles.CreateBrushMesh();
            leafGlaze = new Material(ContentCatalog.LeafGlaze) { shader = ContentCatalog.LeafFlex, name = "双旋叶柔釉" };
            Leaves = new TwinLeafEffects(BrushQuad, ContentCatalog.LeafStroke);
            GravityCollapse = new Material(ContentCatalog.GravityCollapseShader) { name = "引力收束折射" };
            GravityRim = new Material(ContentCatalog.GravityRimShader) { name = "引力场双釉边" };
            ParticleBrush.SetFloat("_Petal", 1f);
            gravitySphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            Meteors = new MeteorEffects(game, ContentCatalog.MeteorPrefab, gravitySphere, ContentCatalog.MeteorAccents);
            Lances = new LanceEffects(game.ground.transform, ContentCatalog.LanceMesh, ContentCatalog.LanceGlaze,
                BrushQuad, EnergyStroke, ContentCatalog.LanceContact);
            Butterflies = new ButterflyEffects(game.ground.transform, ContentCatalog.ButterflyFold,
                ContentCatalog.ButterflyOpen, ContentCatalog.ButterflyGlaze);
            Dew = new DewBubbleEffects(game.ground.transform, gravitySphere, ContentCatalog.DewFilm);
            // Use the enemy's scene-dependent ink bands without sampling its eyes or plates.
            gravityInk = new Material(owner.black) { name = "引力墨釉", mainTexture = Texture2D.blackTexture };
            palette = ContentCatalog.SpecialPalette;
            if (palette)
            {
                laserGlaze = new Material(palette) { name = "浅青激光釉" };
                laserGlaze.SetFloat(LightGlaze, 1f);
            }
            atlas = ContentCatalog.FocusProgressAtlas;
            if (!palette || !atlas) Debug.LogWarning("Special ammunition presentation assets are incomplete.", owner);
        }

        static readonly string[] PetalNames = {
            "SM_B14_1", "SM_B14_2", "SM_B14_3", "SM_B14_4",
            "SM_B14_5", "SM_B14_6", "SM_B14_7", "SM_B14_8"
        };
        int chipFrame, chips;

        internal void PetalHit(Vector3 point, Vector3 normal, int index, float radius)
        {
            // Only limit decorative fragments. Each pellet still resolves its own hit.
            if (chipFrame != Time.frameCount) { chipFrame = Time.frameCount; chips = 0; }
            var face = Quaternion.LookRotation(normal);
            for (int i = 0; i < 2 && chips < 16; i++, chips++)
            {
                var rot = face * Quaternion.Euler(0f, 0f, index * 137.5f + 153f * i);
                var move = rot * new Vector3(i == 0 ? 2.1f : 1.35f, 0f, 1.6f) * radius;
                Play(PetalNames[(index + 3 * i) % PetalNames.Length], point + normal * .018f,
                    rot, radius * (i == 0 ? .42f : .29f), .15f + .024f * i, .86f, 1f,
                    move, new Vector3(115f, 72f, 49f));
            }
        }

        internal bool TryFlight(Shot shot, out Mesh mesh, out Material material)
        {
            if (shot.Kind == Part.Fireworks)
            {
                mesh = ContentCatalog.FireworkMesh;
                material = ContentCatalog.FireworkGlaze;
                return mesh && material;
            }
            if (shot.Kind == Part.SeedCore)
            {
                material = ContentCatalog.PearGlaze;
                return ContentCatalog.TryGetSpecialMesh(PetalNames[shot.ChildIndex % PetalNames.Length], out mesh);
            }
            if (shot.Kind == Part.TwinLeaf)
            {
                material = leafGlaze;
                return ContentCatalog.TryGetSpecialMesh(shot.ChildIndex == 0 ? "LeafIvory" : "LeafJade", out mesh) && material;
            }
            if (shot.Kind == Part.Gravity)
            {
                mesh = gravitySphere;
                material = gravityInk;
                return mesh && material;
            }
            if (shot.Kind == Part.Magnet)
            {
                mesh = gravitySphere;
                material = shot.Positive ? ivoryShot : inkShot;
                return mesh && material;
            }
            mesh = null;
            material = null;
            return false;
        }

        // Borrow the firing assets without creating a live projectile, a hitbox or a muzzle effect.
        internal void BindReplica(in Shot shot, MeshFilter filter, Renderer surface, float diameter)
        {
            var round = ContentCatalog.GetRoundCore(shot.Kind);
            var pigment = game.white;
            var model = round && round.flight ? round.flight : game.WaterDrop.flight;
            if (TryFlight(shot, out var special, out var glaze))
            {
                model = special;
                pigment = glaze;
            }
            else switch (shot.Kind)
            {
                case Part.Lance:
                    model = ContentCatalog.LanceMesh;
                    pigment = ContentCatalog.LanceGlaze;
                    break;
                case Part.Butterfly:
                    model = shot.Fragment ? ContentCatalog.ButterflyOpen : ContentCatalog.ButterflyFold;
                    pigment = ContentCatalog.ButterflyGlaze;
                    break;
                case Part.Meteor:
                    var fruit = ContentCatalog.MeteorPrefab;
                    model = fruit.GetComponent<MeshFilter>().sharedMesh;
                    pigment = fruit.GetComponent<MeshRenderer>().sharedMaterial;
                    break;
                case Part.ChargeLaser:
                    if (ContentCatalog.TryGetSpecialMesh("LaserMuzzleCharge", out var charge))
                    { model = charge; pigment = laserGlaze; }
                    break;
                case Part.Bubble:
                    model = gravitySphere;
                    pigment = Dew.Film;
                    break;
                case Part.FocusCore:
                    if (round is FocusRound focus && focus.beamMaterial) pigment = focus.beamMaterial;
                    break;
                case Part.HornCore:
                    if (round is HornRound horn && horn.flightMaterial) pigment = horn.flightMaterial;
                    break;
            }
            filter.sharedMesh = model;
            surface.sharedMaterial = pigment;
            surface.SetPropertyBlock(null);
            var size = model.bounds.size;
            filter.transform.localScale = Vector3.one * (diameter / Mathf.Max(.001f, Mathf.Max(size.x, Mathf.Max(size.y, size.z))));
        }

        internal GameObject Model(string key, string label, Vector3 point, Quaternion rotation, float size)
        {
            var mesh = gravitySphere;
            bool sphere = key == "GravityWellCore" || key == "TwinIvoryBall" || key == "TwinInkBall";
            if (!sphere && (!palette || !ContentCatalog.TryGetSpecialMesh(key, out mesh))) return null;
            var obj = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            Attach(obj, point, rotation, size);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            SetSurface(obj.GetComponent<MeshRenderer>(), key);
            return obj;
        }

        void Attach(GameObject obj, Vector3 point, Quaternion rotation, float size)
        {
            obj.transform.SetParent(game.ground.transform, false);
            obj.transform.SetPositionAndRotation(point, rotation);
            obj.transform.localScale = Vector3.one * size;
        }

        void SetSurface(MeshRenderer renderer, string key)
        {
            renderer.sharedMaterial = key.StartsWith("SM_B14_", StringComparison.Ordinal) ? ContentCatalog.PearGlaze :
                key == "TwinIvory" ? ivoryFish :
                key == "TwinInk" ? inkFish :
                key == "TwinResonance" ? ContentCatalog.TwinGlaze :
                key == "IvoryShard" || key == "TwinIvoryBall" ? ivoryShot :
                key == "InkShard" || key == "TwinInkBall" ? inkShot :
                key == "GravityWellCore" ? gravityInk :
                key.StartsWith("Laser", StringComparison.Ordinal) ? laserGlaze : palette;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.SetPropertyBlock(null);
        }

        internal static Quaternion OnSurface(Vector3 normal) =>
            normal.sqrMagnitude < .0001f ? Quaternion.identity : Quaternion.FromToRotation(Vector3.up, normal.normalized);

        internal void Play(string key, Vector3 point, Quaternion rotation, float size, float life,
            float start = .3f, float end = 1.35f, Vector3 move = default, Vector3 spin = default)
        {
            if (cues.Count >= MaxTransientEffects) return;
            var mesh = gravitySphere;
            if (key != "IvoryShard" && key != "InkShard" && !ContentCatalog.TryGetSpecialMesh(key, out mesh)) return;
            var obj = idle.Count == 0
                ? new GameObject(key + " FX", typeof(MeshFilter), typeof(MeshRenderer))
                : idle.Pop();
            obj.name = key + " FX";
            Attach(obj, point, rotation, size * start);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            SetSurface(obj.GetComponent<MeshRenderer>(), key);
            obj.SetActive(true);
            cues.Add(new Cue
            {
                Object = obj, Point = point, Rotation = rotation, Life = life,
                Size = size, Start = start, End = end, Move = move, Spin = spin,
                Aspect = key == "IvoryShard" || key == "InkShard" ? new Vector3(.48f, .48f, 1.65f) : Vector3.one
            });
        }

        internal void UpdateModifierReady(float progress, Vector3 origin, Vector3 direction)
        {
            bool ready = progress >= .99999f;
            if (ready && !chargeReady)
                game.ModifierArt.Ring(game.MuzzleEffectPoint(origin, direction, .09f), direction, .24f, .26f);
            chargeReady = ready;
        }

        internal void UpdateCharge(float fraction, Vector3 origin, Vector3 direction)
        {
            if (fraction <= 0f || !game.Playing)
            {
                chargeReady = false;
                if (muzzleCharge) muzzleCharge.SetActive(false);
                HideOrb();
                return;
            }
            var rotation = Quaternion.LookRotation(direction, Vector3.up) * Quaternion.Euler(90f, 0f, 0f);
            var scale = chargeReady ? .36f : Mathf.Lerp(.15f, .32f, Mathf.Sqrt(fraction)) * (1f + .075f * Mathf.Sin(Time.time * 20f));
            bool laser = game.Gun.LaserChargeProgress > 0f;
            if (laser) scale = DrawOrb(fraction, origin, direction);
            else HideOrb();
            if (!muzzleCharge) muzzleCharge = Model("LaserMuzzleCharge", "蓄力枪口", origin, rotation, scale);
            if (!muzzleCharge) return;
            muzzleCharge.SetActive(true);
            muzzleCharge.transform.SetPositionAndRotation(laser ? orb.transform.position : game.MuzzleEffectPoint(origin, direction, .06f), rotation * Quaternion.Euler(0f, Time.time * 85f, 0f));
            muzzleCharge.transform.localScale = Vector3.one * scale;
        }

        void HideOrb()
        {
            chargeAge = 0f;
            fullAge = -1f;
            if (orb && orb.gameObject.activeSelf) orb.gameObject.SetActive(false);
        }

        float DrawOrb(float fraction, Vector3 origin, Vector3 direction)
        {
            if (!orb)
            {
                chargeLight = new Material(ChargeLaser) { name = "蓄光炮聚光" };
                chargeLight.EnableKeyword("CHARGING");
                var obj = new GameObject("蓄光炮聚光", typeof(MeshFilter), typeof(MeshRenderer));
                obj.transform.SetParent(game.ground.transform, false);
                obj.GetComponent<MeshFilter>().sharedMesh = BrushQuad;
                orb = obj.GetComponent<MeshRenderer>();
                orb.sharedMaterial = chargeLight;
                orb.shadowCastingMode = ShadowCastingMode.Off;
                orb.receiveShadows = false;
            }
            chargeAge += game.EffectDeltaTime;
            fullAge = fraction < .99999f ? -1f : fullAge < 0f ? 0f : fullAge + game.EffectDeltaTime;
            float contraction = fullAge < 0f ? 0f : Mathf.Sin(Mathf.PI * Mathf.Clamp01(fullAge / .16f));
            float breathe = fullAge < 0f ? 1f : 1f + .045f * Mathf.Sin(fullAge * 6f);
            float size = Mathf.Lerp(.13f, .31f, fraction) * (breathe - .24f * contraction);
            var point = game.MuzzleEffectPoint(origin, direction, .095f);
            bool firstPerson = (point - origin).sqrMagnitude > .0001f;
            if (!firstPerson) point += direction * .13f;
            float extent = firstPerson ? .30f : .80f;
            if (!orb.gameObject.activeSelf) orb.gameObject.SetActive(true);
            orb.transform.SetPositionAndRotation(point, game.eyes.transform.rotation * Quaternion.Euler(-90f,0,0));
            orb.transform.localScale = Vector3.one * extent;
            chargeLight.SetVector(LaserState, new Vector4(chargeAge, fraction, size, fullAge));
            return extent * size * 1.56f;
        }

        internal void ClearFocus(BattleEnemy target)
        {
            if (!marks.TryGetValue(target, out var mark)) return;
            mark.Count = 0;
            mark.Image.enabled = false;
        }

        internal void Focus(BattleEnemy target, int count, bool burst, float end, bool restored = false)
        {
            if (!atlas || !target || target.Hp <= 0f) return;
            if (!marks.TryGetValue(target, out var mark))
            {
                mark = idleMarks.Count > 0 ? idleMarks.Pop() : new Mark { Image = GetImage() };
                marks.Add(target, mark);
            }
            // A new pulse always supersedes the previous burst, even during rapid fire.
            mark.Generation = target.SpawnVersion;
            mark.Count = burst ? 4 : count;
            mark.Started = Time.time - (restored ? .135f : 0f);
            mark.Ends = burst ? Time.time + FocusPips.BurstLife : end;
            mark.Image.Pose(mark.Count, Time.time - mark.Started, mark.Ends - Time.time);
        }

        FocusPips GetImage()
        {
            if (!canvas)
            {
                canvas = new GameObject("Focus Progress 2D", typeof(Canvas)).GetComponent<Canvas>();
                canvas.transform.SetParent(transform, false);
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 3;
            }
            var obj = new GameObject("Focus progress sprite", typeof(RectTransform), typeof(CanvasRenderer), typeof(FocusPips));
            obj.transform.SetParent(canvas.transform, false);
            var image = obj.GetComponent<FocusPips>();
            image.texture = atlas;
            image.raycastTarget = false;
            image.enabled = false;
            image.rectTransform.anchorMin = image.rectTransform.anchorMax = Vector2.zero;
            return image;
        }

        void DrawFocus()
        {
            if (!canvas) return;
            canvas.enabled = game.Playing;
            removed.Clear();
            Camera camera = game.eyes;
            float size = Mathf.Clamp(camera.pixelHeight * .043f, 24f, 92f);
            foreach (var pair in marks)
            {
                var target = pair.Key;
                var marker = pair.Value;
                float remaining = marker.Ends - Time.time;
                if (!target || !target.isActiveAndEnabled || target.Hp <= 0f ||
                    target.SpawnVersion != marker.Generation || marker.Count == 0 || remaining <= 0f)
                {
                    marker.Image.enabled = false;
                    idleMarks.Push(marker);
                    removed.Add(target);
                    continue;
                }
                var bounds = target.GetComponent<BoxCollider>().bounds;
                var point = new Vector3(bounds.center.x, bounds.max.y + .16f, bounds.center.z);
                var screen = camera.WorldToScreenPoint(point);
                bool onScreen = screen.z > camera.nearClipPlane && screen.x >= 0f && screen.y >= 0f &&
                                screen.x <= camera.pixelWidth && screen.y <= camera.pixelHeight;
                bool visible = game.Playing && onScreen && !Physics.Linecast(camera.transform.position, target.Aim,
                    BattleSession.MapMask, QueryTriggerInteraction.Ignore);
                marker.Image.enabled = visible;
                if (!visible) continue;
                marker.Image.Pose(marker.Count, Time.time - marker.Started, remaining);
                // Leave a screen-space gap above animated silhouettes, including raised wings.
                float y = Mathf.Min(screen.y + size * .65f, camera.pixelHeight - size * .55f);
                marker.Image.rectTransform.anchoredPosition = new Vector2(screen.x, y);
                marker.Image.rectTransform.sizeDelta = Vector2.one * size;
            }
            for (int i = 0; i < removed.Count; i++) marks.Remove(removed[i]);
        }

        void LateUpdate()
        {
            float dt = game.EffectDeltaTime;
            Leaves.Tick(dt);
            Dew.Tick(dt);
            Butterflies.Tick(dt);
            Meteors.Tick(dt, game.BattleFinished);
            Lances.Tick(dt);
            for (int i = cues.Count - 1; i >= 0; i--)
            {
                var cue = cues[i];
                if (!cue.Object) { cues.RemoveAt(i); continue; }
                cue.Age += dt;
                if (cue.Age >= cue.Life)
                {
                    cue.Object.SetActive(false);
                    idle.Push(cue.Object);
                    cues.RemoveAt(i);
                    continue;
                }
                float t = cue.Age / cue.Life;
                var pose = cue.Object.transform;
                pose.SetPositionAndRotation(cue.Point + cue.Move * Mathf.Sin(t * Mathf.PI * .5f), cue.Rotation * Quaternion.Euler(cue.Spin * t));
                float open = Mathf.SmoothStep(cue.Start, cue.End, Mathf.Clamp01(t * 2.3f));
                float close = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.60f, 1f, t));
                pose.localScale = cue.Aspect * (cue.Size * open * close);
                cues[i] = cue;
            }
            DrawFocus();
            if (game.Playing || game.BattleFinished) Brush.Render(game.eyes);
        }

        void OnDestroy()
        {
            Brush?.Dispose();
            if (muzzleCharge) Destroy(muzzleCharge);
            if (orb) Destroy(orb.gameObject);
            if (chargeLight) Destroy(chargeLight);
            if (ChargeLaser) Destroy(ChargeLaser);
            if (laserGlaze) Destroy(laserGlaze);
            if (gravityInk) Destroy(gravityInk);
            if (ivoryFish) Destroy(ivoryFish);
            if (inkFish) Destroy(inkFish);
            if (ivoryShot) Destroy(ivoryShot);
            if (inkShot) Destroy(inkShot);
            if (TwinLink) Destroy(TwinLink);
            if (TwinImpact) Destroy(TwinImpact);
            if (EnergyStroke) Destroy(EnergyStroke);
            if (ParticleBrush) Destroy(ParticleBrush);
            Leaves?.Dispose();
            Dew?.Dispose();
            Butterflies?.Dispose();
            Meteors?.Dispose();
            Lances?.Dispose();
            if (leafGlaze) Destroy(leafGlaze);
            if (BrushQuad) Destroy(BrushQuad);
            foreach (var mesh in gravityRims) if (mesh) Destroy(mesh);
            if (GravityCollapse) Destroy(GravityCollapse);
            if (GravityRim) Destroy(GravityRim);
            for (int i = 0; i < cues.Count; i++) if (cues[i].Object) Destroy(cues[i].Object);
            while (idle.Count > 0) { var obj = idle.Pop(); if (obj) Destroy(obj); }
        }
    }
}
