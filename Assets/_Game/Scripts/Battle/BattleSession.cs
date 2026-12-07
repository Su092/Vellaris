using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using S.Core;
using S.Player;
using S.World;
using S.Battle.UI;
using UnityEngine.EventSystems;
using Random = UnityEngine.Random;

namespace S.Battle
{
    public enum EnemyRole { Melee, Ranged, Bomber }
    public enum ScreenState { Playing, Bag, Upgrade, Pause, Victory, Defeat, Shop }

    internal enum RewardSource { Level, EliteChest }

    [Serializable]
    public sealed class EnemySpec
    {
        public GameObject model;
        public AnimationClip walk, attack, hit, death;
        public EnemyRole role;
        public bool elite, boss;
        [Min(0)] public float hoverHeight;
        [NonSerialized] internal Bounds restBounds;
        // Equal scaling on three axes gives 1.4 times the original volume.
        internal float BodyScale(bool asBoss) => elite && !asBoss ? 1.118689f : 1f;
        internal Bounds BodyBounds(bool asBoss)
        {
            float scale = BodyScale(asBoss);
            return new Bounds(restBounds.center * scale, restBounds.size * scale);
        }
        public float size = 1.3f, meshYaw, impactTime = .5f;
    }

    [DefaultExecutionOrder(-100)]
    public sealed class BattleSession : MonoBehaviour
    {
        [SerializeField] bool practiceRange;
        public SpawnRules waves = new SpawnRules();
        [Min(.1f)] public float pickupRadius = 1.65f;
        public EnemySpec[] roster;
        public MeshCollider ground;
        public Camera eyes;
        public BattleHudView hudPrefab;
        internal BattleHudView Hud { get; private set; }
        BattleMenus menus;
        internal bool UIPointer => Playing && Input.GetKey(KeyCode.LeftAlt);
        public Material white, black, crystal, inkSplashMaterial;
        [SerializeField] Mesh dewPearlMesh;
        [SerializeField] Mesh heartCandyMesh;
        [SerializeField] Material heartCandyMaterial;
        [SerializeField, Range(0f, 1f)] float normalHeartDropChance = .005f;
        [SerializeField] WaterDropRound waterDrop;
        internal WaterDropRound WaterDrop => waterDrop;
        public const int PlayerLayer = 8, EnemyLayer = 9;
        public const int MapMask = 1 << 0;
        public RunDirector Director { get; private set; }
        public RunState Run { get; private set; }
        public GunRuntime Gun { get; private set; }
        readonly Dictionary<Part,(ChainItem[] rack,GunRuntime gun)> weaponConfigs = new();
        public ScreenState Screen { get; private set; }
        public bool Playing => Screen == ScreenState.Playing;
        internal float EffectDeltaTime => Screen == ScreenState.Victory || Screen == ScreenState.Defeat
            ? Time.unscaledDeltaTime : Time.deltaTime;
        public float Hp { get; private set; }
        public BattleEnemy Boss { get; private set; }
        public Part[] Offers { get; private set; }
        [SerializeField] BattleWorldRewards worldRewards = new BattleWorldRewards();

        internal string InteractionPrompt => worldRewards.Prompt;
        internal RewardSource Reward { get; private set; }
        public int Kills { get; private set; }
        readonly List<EnemySpec> normalPool = new List<EnemySpec>(), elitePool = new List<EnemySpec>();
        internal ObjectPool<BattleProjectile> FriendlyShots { get; private set; }
        internal ObjectPool<BattleProjectile> EnemyShots { get; private set; }
        internal ObjectPool<InstrumentProjectile> InstrumentShots { get; private set; }
        internal ObjectPool<InstrumentImpact> InstrumentImpacts { get; private set; }
        internal ObjectPool<WaterGrenade> Grenades { get; private set; }
        internal ObjectPool<WaterGrenadeSplash> GrenadeSplashes { get; private set; }
        FocusBeam beam;
        Shot beamShot;
        internal InstrumentRound FocusImpactRound => RoundFor(Part.FocusCore);
        InstrumentRound beamRound;
        readonly Dictionary<Part, InstrumentRound> roundCores = new Dictionary<Part, InstrumentRound>();

        internal ModifierEffects ModifierArt { get; private set; }
        SpecialAmmo specialAmmo;
        internal SpecialAmmoPresentation AmmoArt { get; private set; }
        InstrumentRound RoundFor(Part kind) => Parts.IsRoundCore(kind) ? roundCores[kind] : null;

        internal ObjectPool<BattleImpactSplash> ImpactSplashes { get; private set; }
        internal ObjectPool<BattleHeartPickup> Hearts { get; private set; }
        internal ObjectPool<BattlePickup> Crystals { get; private set; }
        EnemySpec bossSpec;
        readonly Collider[] spawnContacts = new Collider[16];
        const int MaxIdleModels = 20;
        readonly Dictionary<EnemySpec, Stack<BattleEnemy>> idleModels = new Dictionary<EnemySpec, Stack<BattleEnemy>>();
        int regularAlive, pendingRegular, pendingElites, idleCount;
        bool pendingBoss;
        float grace;
        LandscapePlayArea area;
        LandscapeDayNight palette;
        readonly HashSet<BattleEnemy> nightEnemies = new HashSet<BattleEnemy>();
        BattlePlayerView playerView;
        internal Vector3 MuzzlePosition => playerView.MuzzlePosition;
        internal Vector3 PlayerAimPosition => playerView.EyePosition;

        internal EliteContours Contours { get; private set; }
        internal BattleCrowd Crowd { get; private set; }

        internal static TrialLoadout StartingLoadout { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStartingLoadout() => StartingLoadout = null;

        void Awake()
        {
            gameObject.layer = PlayerLayer;

            playerView = GetComponent<BattlePlayerView>();
            Crowd = gameObject.AddComponent<BattleCrowd>();
            Contours = eyes.gameObject.AddComponent<EliteContours>();
            Time.timeScale = 1;
            Hp = PlayerDef.MaxHp;
            FriendlyShots = BattleProjectile.CreatePool<BattleProjectile>("White shot", white, waterDrop.flight);
            EnemyShots = BattleProjectile.CreatePool<BattleProjectile>("Black shot", black, waterDrop.flight);
            Grenades = WaterGrenade.CreatePool(white);
            GrenadeSplashes = WaterGrenadeSplash.CreatePool();
            InstrumentShots = InstrumentProjectile.CreatePool(white);
            InstrumentImpacts = InstrumentImpact.CreatePool(white);
            ImpactSplashes = BattleImpactSplash.CreatePool();
            Hearts = BattleProjectile.CreatePool<BattleHeartPickup>("Heart Candy", heartCandyMaterial, heartCandyMesh);
            Crystals = BattleProjectile.CreatePool<BattlePickup>("Experience", crystal, dewPearlMesh);
            var preset = practiceRange ? null : StartingLoadout;
            Director = new RunDirector(waves, trial: preset != null);
            if (practiceRange)
            {
                Run = new RunState(Environment.TickCount, Parts.Count + 2);
                foreach (var part in Parts.Available) Run.StoreReward(part);
            }
            else Run = new RunState(Environment.TickCount, startingLevel: preset != null ? RunState.MaxLevel : 1);
            foreach (var round in Resources.LoadAll<InstrumentRound>("BattleRounds"))
                roundCores.Add(round.CorePart, round);
            if (preset != null)
            {
                var choices = hudPrefab.GetComponent<BattleMenus>().WeaponChoices;
                var weapon = Array.Find(choices, choice => choice.Round.CorePart == preset.Frame);
                if (weapon != playerView.WeaponPrefab) playerView.EquipWeapon(weapon);
                preset.Equip(Run);
            }
            var frame = playerView.Round.CorePart;
            Run.UseSlots(GunStats.For(frame).Slots);
            Gun = new GunRuntime(Run.Equipment,frame);
            weaponConfigs.Add(frame,(Run.Equipment,Gun));
            AmmoArt = gameObject.AddComponent<SpecialAmmoPresentation>();
            AmmoArt.Bind(this);
            var effects = new GameObject("配件战斗表现");
            effects.transform.SetParent(ground.transform, false);
            ModifierArt = effects.AddComponent<ModifierEffects>();
            ModifierArt.Bind(AmmoArt);
            specialAmmo = gameObject.AddComponent<SpecialAmmo>();
            specialAmmo.Bind(this);
            area = ground.GetComponent<LandscapePlayArea>();
            foreach (var spec in roster)
            {
                idleModels.Add(spec, new Stack<BattleEnemy>());
                if (spec.boss) bossSpec = spec;
                var pool = spec.elite ? elitePool : normalPool;
                // One draw entry for ranged enemies, two for each other model.
                pool.Add(spec);
                if (spec.role != EnemyRole.Ranged) pool.Add(spec);
            }
            if (ground.TryGetComponent(out palette)) palette.WarmInk(transform.position, inkSplashMaterial);
            else EnemyInkSplash.Prewarm(ground, transform.position, inkSplashMaterial);
            Hud = Instantiate(hudPrefab);
            menus = Hud.GetComponent<BattleMenus>();
            menus.Bind(this);
            Hud.Bind(this);
            worldRewards.Bind(this, area);
            Hud.PauseRequested += ToggleHudPause;
            if (!EventSystem.current)
                new GameObject("Battle EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            GetComponent<LandscapeWalkTest>().BindBattle(this);
            Show(ScreenState.Playing);
        }

        void Start()
        {
            if (!practiceRange) return;
            var centre = transform.position + transform.forward * 8f;
            for (int i = -1; i <= 1; i++)
            {
                var point = GroundBelow(centre + transform.right * (i * 2.5f));
                var target = SpawnAt(roster[0], false, point);
                target.PracticeTarget = true;
            }
        }

        void Update()
        {
            if (practiceRange && Input.GetKeyDown(KeyCode.B))
            {
                if (Playing) OpenStationLoadout();
                else if (Screen == ScreenState.Bag) Resume();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (Playing) Show(ScreenState.Pause);
                else if (ReplacingGun) CancelReplacement();
                else if (Screen == ScreenState.Pause) menus.PauseEscape();
                else if (Screen == ScreenState.Shop) Resume();
                else if (Screen == ScreenState.Bag) Resume();
                return;
            }
            if (!Playing) return;
            if (!practiceRange && weaponConfigs.Count == GunLimit && Input.GetKeyDown(KeyCode.Q))
            {
                var next = Array.Find(menus.WeaponChoices, w => CanSelectWeapon(w) && w.Round.CorePart != playerView.Round.CorePart);
                if (next) EquipConfigured(next);
            }
            if (Input.GetKeyDown(KeyCode.LeftAlt) || Input.GetKeyUp(KeyCode.LeftAlt))
                SetPointer(UIPointer);
            float dt = Time.deltaTime;
            if (!practiceRange) worldRewards.Tick(dt, Input.GetKeyDown(KeyCode.F));
            if (!Playing) return;
            menus.enabled = InteractionPrompt != null;
            grace -= dt;
            Gun.Tick(dt);
            if (Input.GetKeyDown(KeyCode.R)) Gun.StartReload();

            if (practiceRange) return;
            Director.Tick(dt, regularAlive + pendingRegular, out int wave, out int elites, out bool boss);
            pendingElites += elites;
            pendingBoss |= boss;
            pendingRegular += wave;
            if (pendingBoss && TrySpawn(bossSpec, true)) { pendingBoss = false; return; }
            if (pendingElites > 0 && TrySpawn(Pick(elitePool))) { pendingElites--; return; }
            if (pendingRegular > 0)
            {
                pendingRegular--;
                TrySpawn(Pick(normalPool));
            }
        }
        void LateUpdate()
        {
            if (!Playing || UIPointer)
            {
                Gun.CancelCharge();
                playerView.UpdateCharge();
                AmmoArt.UpdateCharge(0,Vector3.zero,Vector3.forward);
                StopBeam();
                return;
            }
            bool held = Input.GetMouseButton(0);
            bool fired = Gun.Trigger(Input.GetMouseButtonDown(0), held, Time.deltaTime, out var shot);
            playerView.UpdateCharge();
            float modifier = Gun.ModifierChargeProgress;
            float charge = Gun.LaserChargeProgress > 0 ? Gun.LaserChargeProgress : modifier;
            Vector3 direction = charge > 0 ? Aim(MuzzlePosition,30f) : Vector3.forward;
            AmmoArt.UpdateModifierReady(modifier, MuzzlePosition, direction);
            AmmoArt.UpdateCharge(charge, MuzzlePosition, direction);
            if (fired)
                FireGroup(shot, null);
            else if (held && !Gun.Charging && Gun.ReloadLeft <= 0 && beam && beam.gameObject.activeSelf)
                beam.Trace(this, beamRound, beamShot, MuzzlePosition, Aim(MuzzlePosition,beamShot.Range), false,true);
            else StopBeam();
        }

        void StopBeam() { if (beam && beam.gameObject.activeSelf) beam.StopBeam(); }

        internal Vector3 Aim(Vector3 origin, float range) => playerView.ShotDirection(origin, range);

        internal void TryFireWeapon(Vector3? aimPoint = null)
        {
            if (Playing && Gun.TryFire(out var shot)) FireGroup(shot, aimPoint);
        }

        void FireGroup(Shot shot, Vector3? target)
        {
            playerView.PlayShot();
            var origin = MuzzlePosition;
            var dir = target.HasValue ? (target.Value-origin).normalized : Aim(origin,shot.Range);
            StopBeamUnlessFocus(shot);
            if (shot.Kind == Part.ChargeLaser)
                specialAmmo.BeginLaser(shot,origin,dir,true,Gun,!target.HasValue);
            else Emit(shot,origin,dir,true,!target.HasValue);
            foreach (var extra in Gun.ExtraShots) Emit(extra,origin,dir,true,false);
        }

        void StopBeamUnlessFocus(Shot shot)
        {
            var round = RoundFor(shot.Kind);
            if (!round || round.pattern != InstrumentPattern.Focus) StopBeam();
        }

        internal void Emit(Shot shot,Vector3 origin,Vector3 dir,bool muzzle,bool sustain)
        {
            if (!Playing || dir.sqrMagnitude < .00001f) return;
            if (shot.Kind == Part.ChargeLaser)
            {
                specialAmmo.BeginLaser(shot,origin,dir,muzzle,null,false);
                return;
            }
            Volley(shot,origin,dir,muzzle,sustain);
            if (shot.Burst > 1) StartCoroutine(RepeatVolley(shot,origin,dir,muzzle));
        }

        System.Collections.IEnumerator RepeatVolley(Shot shot,Vector3 origin,Vector3 dir,bool muzzle)
        {
            for (int i = 1; i < shot.Burst; i++)
            {
                yield return new WaitForSeconds(.08f);
                if (!Playing) yield break;
                Volley(shot,muzzle ? MuzzlePosition : origin,dir,muzzle,false);
            }
        }

        void Volley(Shot shot,Vector3 origin,Vector3 dir,bool muzzle,bool sustain)
        {
            Launch(shot.ForPellet(0),origin,dir,muzzle,sustain);
            if (shot.Pellets != 3) return;
            var side = shot.ForPellet(1);
            float angle = 20f * shot.Spread;
            Launch(side,origin,Quaternion.AngleAxis(-angle,Vector3.up)*dir,muzzle,false);
            Launch(side,origin,Quaternion.AngleAxis(angle,Vector3.up)*dir,muzzle,false);
        }

        void Launch(Shot shot,Vector3 origin,Vector3 direction,bool muzzle,bool sustain)
        {
            if (shot.Kind == Part.Magnet) shot.Positive = specialAmmo.NextPole();
            var round = RoundFor(shot.Kind);
            if (muzzle && !(round is WaterGrenadeRound) && Physics.Linecast(PlayerAimPosition,origin,out var cover,MapMask,QueryTriggerInteraction.Ignore))
            {
                if (round) round.ImpactAt(this,shot,cover,direction);
                else if (shot.Kind != Part.Gravity && (shot.Kind != Part.Palu || cover.normal.y <= .45f))
                    SplashAt(cover,direction,shot.Radius,true);
                Contact(shot,null,cover.point,cover.normal,direction,shot.Damage);
                return;
            }
            if (muzzle && !(round is WaterGrenadeRound) &&
                Physics.CheckSphere(origin,round && round.pattern == InstrumentPattern.Horn ? .0001f : shot.Radius,
                    MapMask,QueryTriggerInteraction.Ignore)) return;
            if (round is WaterGrenadeRound grenade)
                Grenades.Get().Launch(this,grenade,shot,origin,direction,muzzle);
            else if (round && round.pattern == InstrumentPattern.Focus)
            {
                if (sustain && !beam)
                {
                    beam = new GameObject("Focused beam").AddComponent<FocusBeam>();
                    beam.transform.SetParent(transform,true);
                }
                var pulse = sustain ? beam : new GameObject("Beam pulse").AddComponent<FocusBeam>();
                if (sustain) { beamRound = round; beamShot = shot; }
                pulse.Trace(this,round,shot,origin,direction,true,sustain);
                if (!sustain) Destroy(pulse.gameObject,.07f);
            }
            else if (round is WaterDropRound drop) BattleProjectile.Launch(this,origin,direction,shot,true,drop);
            else if (round) InstrumentShots.Get().Launch(this,round,shot,origin,direction);
            else BattleProjectile.Launch(this,origin,direction,shot,true);
        }

        internal void SplashAt(RaycastHit hit, Vector3 incoming, float radius, bool friendly)
        {
            waterDrop.Splash(this, hit, incoming, radius, friendly ? white : black);
        }

        Collider[] trackContacts = new Collider[32];
        internal BattleEnemy Track(BattleEnemy previous,float range)
        {
            var view = eyes.transform;
            bool Valid(BattleEnemy e) => e && e.isActiveAndEnabled && e.Hp > 0 &&
                (e.Aim-view.position).sqrMagnitude <= range*range &&
                Vector3.Angle(view.forward,e.Aim-view.position) <= 17.5f;
            if (Valid(previous)) return previous;
            int count;
            while ((count = Physics.OverlapSphereNonAlloc(view.position,range,trackContacts,1<<EnemyLayer,
                    QueryTriggerInteraction.Ignore)) == trackContacts.Length)
                Array.Resize(ref trackContacts,trackContacts.Length*2);
            BattleEnemy best = null;
            float smallest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                if (!trackContacts[i].TryGetComponent<BattleEnemy>(out var e) || !Valid(e)) continue;
                float angle = Vector3.Angle(view.forward,e.Aim-view.position);
                if (angle < smallest) { best = e; smallest = angle; }
            }
            return best;
        }

        internal void Contact(Shot shot,BattleEnemy actor,Vector3 point,Vector3 normal,Vector3 dir,float damage,bool directDamage = true, Vector3? impactDirection = null)
        {
            if (!Playing) return;
            bool killed = false;
            if (actor && shot.Kind != Part.Palu && shot.Kind != Part.Gravity)
            {
                if (actor.Hp <= 0 || (directDamage && !actor.Hit(damage, impactDirection ?? dir,shot.SourceFrame))) return;
                if (actor.Hp > 0) actor.ApplyStatus(shot,damage);
                killed = actor.Hp <= 0;
                if (directDamage || killed) Hud.ConfirmHit(killed);
            }
            if (shot.Kind != Part.Gravity && (shot.Blast > 0 || (actor && shot.Lightning > 0)))
            {
                if (shot.Blast > 0) ModifierArt.Blast(point, normal, 2f * shot.Area);
                BattleEnemy nearest = null;
                float best = float.PositiveInfinity;
                float radius = Mathf.Max(shot.Blast > 0 ? 2 : 0,actor && shot.Lightning > 0 ? 5 : 0)*shot.Area;
                foreach (var c in Physics.OverlapSphere(point,radius,1<<EnemyLayer,QueryTriggerInteraction.Ignore))
                {
                    if (!c.TryGetComponent<BattleEnemy>(out var target) || target.Hp <= 0) continue;
                    float d = Vector3.Distance(point,c.ClosestPoint(point));
                    if (shot.Blast > 0 && d <= 2*shot.Area) InstrumentProjectile.Hit(this,target,damage*shot.Blast,shot.SourceFrame,target.Aim-point);
                    if (target != actor && target.Hp > 0 && d < best) { nearest = target; best = d; }
                }
                if (actor && nearest && shot.Lightning > 0)
                {
                    ModifierArt.Lightning(point, nearest.Aim, nearest.BodyRadius);
                    InstrumentProjectile.Hit(this,nearest,damage*shot.Lightning,shot.SourceFrame,nearest.Aim-point);
                }
                if (actor && actor.Hp <= 0) killed = true;
            }
            if (shot.Kind == Part.Magnet) specialAmmo.Attach(shot,actor,point,normal);
            if (shot.Kind == Part.Palu && !actor && normal.y > .45f) specialAmmo.Summon(shot,point);
            if (shot.Kind == Part.Gravity) StartCoroutine(GravityWell(shot,point,damage,dir));
            if (shot.ReturnDamage > 0)
            {
                var back = shot;
                back.Damage *= shot.ReturnDamage;
                back.ReturnDamage = 0;
                back.Trajectory = default;
                if (back.Kind == Part.ChargeLaser)
                    specialAmmo.BeginLaser(back,point+normal*.05f,(PlayerAimPosition-point).normalized,false,null,false);
                else Launch(back,point+normal*(back.Radius+.02f),(PlayerAimPosition-point).normalized,false,false);
            }
            TriggerLinks(shot,point,normal,dir,onImpact:true,killed:killed);
        }

        void TriggerLinks(Shot shot,Vector3 point,Vector3 normal,Vector3 dir,bool onImpact,bool killed)
        {
            if (!Playing || shot.Links == null) return;
            foreach (var link in shot.Links)
            {
                bool killRelay = link.KillChance > 0;
                if (killRelay ? !killed || Random.value >= link.KillChance : !onImpact) continue;
                var right = link.Right;
                right.Damage *= link.DamageScale;
                if (killRelay && shot.Kind == Part.Gravity && right.Kind == Part.Gravity && right.Burst > 1)
                    StartCoroutine(GravityRain(right,point));
                else
                    Emit(right,point+normal*(right.Radius+.02f),dir,false,false);
            }
        }

        IEnumerator GravityRain(Shot shot,Vector3 center)
        {
            int count = shot.Burst;
            shot.Burst = 1; // Each position emits one round of the original burst.
            float phase = Random.Range(0f,2f*Mathf.PI);
            for (int i = 0; i < count; i++)
            {
                if (i > 0) yield return new WaitForSeconds(.08f);
                if (!Playing) yield break;
                float angle = phase + i * (2f*Mathf.PI / count);
                Vector3 offset = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle)) * 2.4f;
                Vector3 at = GroundBelow(center + offset);
                Emit(shot,at + Vector3.up * 2.8f,Vector3.down,false,false);
            }
        }

        IEnumerator GravityWell(Shot shot,Vector3 point,float damage,Vector3 direction)
        {
            float life = (shot.Level == 1 ? 3 : shot.Level == 2 ? 3.5f : 4.5f)*shot.Duration;
            float tick = damage*(shot.Level == 1 ? .30f : shot.Level == 2 ? .45f : .60f);
            Vector3 visualPoint = point+Vector3.up*.024f;
            float radius = 3f*shot.Area;
            float size = .64f*shot.Area;
            var core = AmmoArt.Model("GravityWellCore","引力弹黑洞",visualPoint,Quaternion.identity,size);
            var field = new GravityFieldParticles(ground.transform,visualPoint,radius,AmmoArt.ParticleBrush,AmmoArt.BrushQuad);
            float age = 0;
            int next = 1;
            var contacts = new Collider[16];
            while (age < life && Screen != ScreenState.Victory && Screen != ScreenState.Defeat)
            {
                yield return null;
                if (!Playing) continue;
                float dt = Mathf.Min(Time.deltaTime,life-age);
                age += dt;
                float shape = Mathf.Lerp(.22f,1,Mathf.SmoothStep(0,1,Mathf.Clamp01(age/.18f)))*
                    Mathf.SmoothStep(0,1,Mathf.Clamp01((life-age)/.21f));
                if (core)
                {
                    core.transform.localScale = Vector3.one*(size*shape);
                    core.transform.position = visualPoint + Vector3.up*(size*(.34f+.045f*Mathf.Sin(age*6))*shape);
                    core.transform.rotation = Quaternion.Euler(0,age*235f,0);
                }
                int ticks = Mathf.Max(0,Mathf.FloorToInt(age+.00001f)-next+1);
                next += ticks;
                field.Draw(age,shape,ticks > 0);
                int count;
                while ((count = Physics.OverlapSphereNonAlloc(point,radius,contacts,1<<EnemyLayer,
                           QueryTriggerInteraction.Ignore)) == contacts.Length)
                    Array.Resize(ref contacts,contacts.Length*2);
                for (int i = 0; i < count; i++)
                    if (contacts[i].TryGetComponent<BattleEnemy>(out var e))
                    {
                        e.PullToward(point,3f);
                        if (ticks > 0 && InstrumentProjectile.Hit(this,e,ticks*tick,shot.SourceFrame))
                            TriggerLinks(shot,e.Aim,Vector3.up,direction,onImpact:false,killed:true);
                    }
            }
            Destroy(core);
            // A pulse on the final damage tick still gets its outward brush stroke.
            float tail = 0;
            while (tail < .33f && Screen != ScreenState.Victory && Screen != ScreenState.Defeat)
            {
                yield return null;
                if (!Playing) continue;
                tail += Time.deltaTime;
                field.Draw(age+tail,0,false);
            }
            field.Dispose();
        }

        static EnemySpec Pick(List<EnemySpec> pool) => pool[Random.Range(0, pool.Count)];

        internal bool TrySpawn(EnemySpec spec, bool asBoss = false)
        {
            float near = Mathf.Max(SpawnRules.MinimumSpawnRadius, waves.nearRadius);
            float far = Mathf.Max(near, waves.farRadius);
            Vector2 centre = new Vector2(transform.position.x, transform.position.z);
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float angle = Random.value * 2 * Mathf.PI;
                float r = Random.Range(near, far);
                Vector2 p = area.ClampPosition(centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r, 1.5f);
                if ((p - centre).sqrMagnitude < near * near) continue;
                if (!ground.Raycast(new Ray(new Vector3(p.x, transform.position.y + 40, p.y), Vector3.down), out var hit, 100)) continue;
                bool measured = spec.restBounds.size != Vector3.zero;
                if (measured && SpawnBlocked(spec, asBoss, hit.point)) continue;
                var actor = SpawnAt(spec, asBoss, hit.point);
                if (!measured && SpawnBlocked(spec, asBoss, hit.point, actor))
                {
                    if (asBoss) Boss = null;
                    else if (!spec.elite) regularAlive--;
                    Retire(actor, spec);
                    continue;
                }
                if (palette && (asBoss || spec.elite))
                {
                    nightEnemies.Add(actor);
                    palette.SetNight(true);
                }
                return true;
            }
            return false;
        }

        bool SpawnBlocked(EnemySpec spec, bool asBoss, Vector3 point, BattleEnemy ignore = null)
        {
            var rest = spec.BodyBounds(asBoss);
            Vector3 centre = point + rest.center + Vector3.up * (spec.hoverHeight - rest.min.y + .015f);
            int mask = MapMask | (1 << EnemyLayer) | (1 << PlayerLayer);
            int count = Physics.OverlapBoxNonAlloc(centre, rest.extents * BattleEnemy.BoxScale, spawnContacts,
                Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
            if (count == spawnContacts.Length) return true;
            for (int i = 0; i < count; ++i)
            {
                var c = spawnContacts[i];
                if (c != ground && (!ignore || c.gameObject != ignore.gameObject)) return true;
            }
            return false;
        }

        internal BattleEnemy SpawnAt(EnemySpec spec, bool asBoss, Vector3 point)
        {
            var pool = idleModels[spec];
            BattleEnemy actor;
            if (pool.Count > 0)
            {
                actor = pool.Pop();
                idleCount--;
            }
            else actor = new GameObject(spec.model.name).AddComponent<BattleEnemy>();
            actor.transform.SetPositionAndRotation(point + Vector3.up * .05f, Quaternion.identity);
            actor.gameObject.SetActive(true);
            actor.Init(this, spec, asBoss);
            Hud.AddMarker(actor.transform, BattleHudView.Marker.Enemy);
            if (asBoss) Boss = actor;
            else if (!spec.elite) regularAlive++;
            return actor;
        }

        internal void Retire(BattleEnemy actor, EnemySpec spec)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.Retire);
            BattleFrameSimulation.Retired(actor);
#endif
            Hud.RemoveMarker(actor.transform);
            if (idleCount >= MaxIdleModels)
            {
                Destroy(actor.gameObject);
                return;
            }
            actor.gameObject.SetActive(false);
            idleModels[spec].Push(actor);
            idleCount++;
        }

        public Vector2 ClampToMap(Vector2 point, float inset) => area.ClampPosition(point, inset);
        public void DamagePlayer(float damage)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            if (BattleFrameTrace.Mode == "crowd" || BattleFrameTrace.Mode == "crowdMiss") return;
#endif
            if (!Playing || grace > 0 || damage <= 0) return;
            Hp = Mathf.Max(0, Hp - damage);
            Hud.AnimateHealth(Hp, PlayerDef.MaxHp);
            grace = PlayerDef.HitGrace;
            if (Hp <= 0) Show(ScreenState.Defeat);
        }
        public void EnemyDied(BattleEnemy actor, EnemySpec spec, bool killedByPlayer)
        {
            Hud.RemoveMarker(actor.transform);
            if (!actor.IsBoss && !spec.elite) regularAlive--;
            if (nightEnemies.Remove(actor) && (actor.IsBoss || nightEnemies.Count == 0))
                palette.SetNight(false, duringVictory: actor.IsBoss);
            if (killedByPlayer)
            {
                Kills++;
                int reward = actor.IsBoss ? 25 : spec.elite ? 10 : UnityEngine.Random.Range(0, 100) < 70 ? 1 : 2;
                Run.AwardWater(reward);
            }
            if (spec.elite && !actor.IsBoss && killedByPlayer) worldRewards.DropChest(GroundBelow(actor.transform.position));
            if (actor.IsBoss && Playing) Show(ScreenState.Victory);
        }
        internal Vector3 GroundBelow(Vector3 at)
        {
            return ground.Raycast(new Ray(at + Vector3.up * 3, Vector3.down), out var hit, 12) ? hit.point : at;
        }

        internal bool RollHeartDrop(EnemySpec spec)
        {
            return spec.elite || normalHeartDropChance >= 1f || Random.value < normalHeartDropChance;
        }

        internal void DropLoot(BattleEnemy actor, EnemySpec spec, bool dropHeart)
        {
            Vector3 at = GroundBelow(actor.transform.position);
            if (dropHeart)
            {
                Vector3 side = eyes.transform.right;
                side.y = 0f;
                float spacing = spec.elite && !actor.IsBoss ? 1.15f : .4f;
                var besideOrb = GroundBelow(at + side.normalized * spacing);
                BattleHeartPickup.Drop(this, besideOrb + Vector3.up * .25f);
            }
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            if (BattleFrameTrace.Mode == "noXP") return;
#endif
            int amount = actor.IsBoss ? 80 : spec.elite ? 48 : 8;
            BattlePickup.Drop(this, at + Vector3.up * .24f, amount);
        }

        internal void CollectHeart()
        {
            float healed = Mathf.Min(PlayerDef.MaxHp, Hp + PlayerDef.MaxHp * .5f);
            if (healed == Hp) return;
            Hp = healed;
            Hud.AnimateHealth(Hp, PlayerDef.MaxHp);
        }

        public void Collect(int amount)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.Collect);
#endif
            Run.AddXp(amount);
            if (Run.Pending > 0 && Playing) NextReward();
        }
        void NextReward()
        {
            BeginReward(RewardSource.Level);
        }

        internal void OpenChestReward(int xp, Part[] preferred)
        {
            Run.AwardWater(15);
            Run.AddXp(xp);
            BeginReward(RewardSource.EliteChest, preferred);
        }

        internal RunState.ShopStock ActiveShop { get; private set; }
        internal bool BuyMerchandise(int slot)
        {
            if (Screen != ScreenState.Shop || !ActiveShop.Buy(slot)) return false;
            if (ActiveShop.SoldOut)
            {
                worldRewards.RemoveShop(ActiveShop);
                Resume();
            }
            return true;
        }

        internal void OpenShop(RunState.ShopStock stock)
        {
            if (!Playing) return;
            ActiveShop = stock;
            Show(ScreenState.Shop);
        }

        internal void OpenStationLoadout() { if (Playing) Show(ScreenState.Bag); }

        internal const int GunLimit = 2;
        internal bool CanSelectWeapon(BattleHeldWeapon weapon) =>
            practiceRange || OwnsWeapon(weapon);
        internal bool OwnsWeapon(BattleHeldWeapon weapon) => weaponConfigs.ContainsKey(weapon.Round.CorePart);
        internal BattleHeldWeapon ChestGun { get; private set; }
        internal bool ReplacingGun { get; private set; }
        internal int ChestPicks { get; private set; }
        internal readonly bool[] ChestSelected = new bool[5];
        readonly Dictionary<Part,double> weaponDamage = new();
        internal double DamageFor(Part frame) => weaponDamage.TryGetValue(frame,out var value) ? value : 0;
        internal void RecordDamage(Part frame,double damage)
        {
            if (frame != default && damage > 0) weaponDamage[frame] = DamageFor(frame) + damage;
        }
        internal GunRuntime GunFor(BattleHeldWeapon weapon) => weaponConfigs[weapon.Round.CorePart].gun;
        internal ChainItem[] RackFor(BattleHeldWeapon weapon) => weaponConfigs[weapon.Round.CorePart].rack;

        internal int SelectedParts => ChestPicks - (ChestSelected[Offers.Length] ? 1 : 0);

        bool GunFits(int reserved)
        {
            int free = Run.FreeBagSlots - reserved;
            if (free < 0) return false;
            if (weaponConfigs.Count < GunLimit) return true;
            foreach (var config in weaponConfigs.Values)
                if (RunState.Overflow(config.rack, ChestGun.Round.CorePart) <= free) return true;
            return false;
        }

        internal int ChestQuota => Run.FreeBagSlots >= 2 || GunFits(1) ? 2 : 1;

        internal bool CanSelectChest(int index)
        {
            if (ChestSelected[index]) return true;
            if (ChestPicks >= ChestQuota) return false;
            bool gun = index == Offers.Length;
            int parts = SelectedParts + (gun ? 0 : 1);
            return parts <= Run.FreeBagSlots && (!(gun || ChestSelected[Offers.Length]) || GunFits(parts));
        }

        internal void CancelReplacement() => ReplacingGun = false;

        internal void ReplaceGun(BattleHeldWeapon old)
        {
            if (Screen != ScreenState.Upgrade || !ReplacingGun || !weaponConfigs.ContainsKey(old.Round.CorePart)) return;
            var frame = ChestGun.Round.CorePart;
            if (RunState.Overflow(RackFor(old), frame) + SelectedParts > Run.FreeBagSlots) return;
            var rack = Run.TransferRack(RackFor(old), frame);
            if (rack == null) return;
            weaponConfigs.Remove(old.Round.CorePart);
            ReceiveGun(rack);
            CommitChestParts();
        }

        void ReceiveGun(ChainItem[] rack)
        {
            var frame = ChestGun.Round.CorePart;
            weaponConfigs.Add(frame, (rack, new GunRuntime(rack, frame)));
            EquipConfigured(ChestGun);
            ReplacingGun = false;

        }

        internal void SelectStationWeapon(BattleHeldWeapon prefab)
        {
            if (Screen != ScreenState.Bag || !CanSelectWeapon(prefab) || playerView.WeaponPrefab == prefab) return;
            var frame = prefab.Round.CorePart;
            if (!weaponConfigs.TryGetValue(frame,out var config))
            {
                var rack = new ChainItem[Run.Equipment.Length];
                rack[0] = new ChainItem(frame);
                config = (rack,new GunRuntime(rack,frame));
                weaponConfigs.Add(frame,config);
            }
            EquipConfigured(prefab);
        }

        void EquipConfigured(BattleHeldWeapon prefab)
        {
            var frame = prefab.Round.CorePart;
            var config = weaponConfigs[frame];
            Gun.CancelCharge();
            playerView.EquipWeapon(prefab);
            Run.EquipRack(config.rack,frame);
            Gun = config.gun;
        }

        internal bool MovePart(int from,int to)
        {
            if (Screen != ScreenState.Bag || !Run.Move(from,to)) return false;
            Gun.Refresh();
            return true;
        }

        void BeginReward(RewardSource source, Part[] preferred = null)
        {
            Reward = source;
            Offers = source == RewardSource.EliteChest ? Run.RollChest(preferred) : Run.Roll();
            if (source == RewardSource.EliteChest)
            {
                var pool = Array.FindAll(menus.WeaponChoices, w => !weaponConfigs.ContainsKey(w.Round.CorePart));
                ChestGun = pool[UnityEngine.Random.Range(0, pool.Length)];
                ChestPicks = 0;
                ReplacingGun = false;
                Array.Clear(ChestSelected, 0, ChestSelected.Length);
            }
            Show(ScreenState.Upgrade);
        }

        internal void ConfirmChest()
        {
            if (Screen != ScreenState.Upgrade || Reward != RewardSource.EliteChest || ReplacingGun
                || ChestPicks != ChestQuota || SelectedParts > Run.FreeBagSlots) return;
            if (ChestSelected[Offers.Length])
            {
                if (!GunFits(SelectedParts)) return;
                if (weaponConfigs.Count >= GunLimit)
                {
                    ReplacingGun = true;
                    return;
                }
                var rack = new ChainItem[Run.Equipment.Length];
                rack[0] = new ChainItem(ChestGun.Round.CorePart);
                ReceiveGun(rack);
            }
            CommitChestParts();
        }

        void CommitChestParts()
        {
            for (int i = 0; i < Offers.Length; i++)
                if (ChestSelected[i]) Run.StoreReward(Offers[i]);
            FinishReward();
        }

        public void Choose(int index)
        {
            if (Screen != ScreenState.Upgrade || ReplacingGun) return;
            if (Reward == RewardSource.EliteChest && index >= 0)
            {
                if (index >= ChestSelected.Length || !CanSelectChest(index)) return;
                ChestSelected[index] = !ChestSelected[index];
                ChestPicks += ChestSelected[index] ? 1 : -1;
                return;
            }
            if (index < 0)
            {
                if (Reward == RewardSource.Level) Run.SkipReward();
            }
            else
            {
                if (index >= Offers.Length) return;
                bool stored = Reward == RewardSource.Level ? Run.TakeReward(Offers[index]) : Run.StoreReward(Offers[index]);
                if (!stored) return;
            }
            FinishReward();
        }

        void FinishReward()
        {
            ChestGun = null;
            Offers = null;
            if (Run.Pending > 0) NextReward(); else Show(ScreenState.Playing);
        }
        internal InstrumentPattern EquippedPattern => playerView.Round.pattern;
        internal void GiveUp()
        {
            if (Screen != ScreenState.Pause) return;
            Show(ScreenState.Defeat);
        }

        void ToggleHudPause()
        {
            if (Screen == ScreenState.Bag) Resume();
            else Pause();
        }

        public void Pause() { if (Playing) Show(ScreenState.Pause); }
        public void Resume()
        {
            if (Screen == ScreenState.Bag && !practiceRange) worldRewards.ReleaseStationWave();
            Show(Offers != null ? ScreenState.Upgrade : ScreenState.Playing);
        }
        void Show(ScreenState state)
        {
            if (Screen != state) S.UI.MenuNavigation.Open();
            bool enteringResult = state != Screen && (state == ScreenState.Victory || state == ScreenState.Defeat);
            if (state != ScreenState.Shop) ActiveShop = null;
            Screen = state;
            Time.timeScale = Playing ? 1 : 0;
            menus.enabled = !Playing;
            Hud.SetPlaying(Playing, keepHealthFeedback: state == ScreenState.Defeat);
            if (state == ScreenState.Bag) Hud.PauseButton.interactable = true;
            SetPointer(!Playing || UIPointer);
            if (state == ScreenState.Pause) menus.OpenPause();
            else menus.HidePause();
            menus.SetStationOpen(state == ScreenState.Bag);
            menus.SetShopOpen(state == ScreenState.Shop);
            if (enteringResult) menus.OpenSettlement();
        }
        static void SetPointer(bool visible)
        {
            Cursor.lockState = visible ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = visible;
        }
        public void Restart()
        {
            Time.timeScale = 1;
            S.UI.SceneLoadingView.Reload(gameObject.scene);
        }
        void OnDestroy()
        {
            if (Hud) Hud.PauseRequested -= ToggleHudPause;
            Time.timeScale = 1;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
