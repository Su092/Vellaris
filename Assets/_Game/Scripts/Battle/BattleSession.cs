using System;
using System.Collections.Generic;
using S.AppServices;
using S.Battle.UI;
using S.Core;
using S.Core.Balance;
using S.Core.Progression;
using S.Infrastructure.Content;
using S.Infrastructure.Flow;
using S.Infrastructure.PhysicsQuery;
using S.Infrastructure.Pooling;
using S.Infrastructure.Scheduling;
using S.Player;
using S.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Pool;
using Random = UnityEngine.Random;

namespace S.Battle
{
    public enum EnemyRole { Melee, Ranged, Bomber }
    public enum EnemyTier { Boss = 0, Elite = 1, Second = 2, Third = 3 }

    [Serializable]
    public sealed class EnemySpec
    {
        public GameObject model;
        public AnimationClip walk, attack, hit, death;
        public EnemyRole role;
        public EnemyTier tier = EnemyTier.Second;
        public bool boss => tier == EnemyTier.Boss;
        // Bosses still use the elite loot and damage rules. Only Elite enters the timed elite draw.
        public bool elite => tier == EnemyTier.Elite || boss;
        [Min(0)] public float hoverHeight;
        [NonSerialized] internal Bounds restBounds;
        [NonSerialized] internal EnemySole[] soles;
        public float size = 1f, meshYaw, impactTime = .5f;
        // Keep the authored model size intact across map loads and pooled spawns.
        internal float CombatSize => size * 1.20f;
    }

    [DefaultExecutionOrder(-100)]
    public sealed partial class BattleSession : MonoBehaviour
    {
        const float HomingCosThreshold = 0.95371695f; // cos(17.5 deg)
        const float RegenDelay = 4f, RegenInterval = .5f, RegenRatio = .03f;

        [SerializeField] bool practiceRange;
        [SerializeField, Tooltip("单关测试。击败首领即结算，不写入存档和永久解锁。")]
        bool testBattle;
        internal bool IsTestBattle => testBattle;
        [SerializeField, Tooltip("地面怪、首领和飞行怪按碰撞体尺寸与高度共享绕障路线")]
        bool useEnemyFlowField = true;
        [SerializeField, Tooltip("追击受阻时允许短距离回退并重新寻找出口")]
        internal bool recoverStalledEnemies = true;
        [SerializeField, Tooltip("怪群提前减速和侧移，保留物理重叠修正")]
        internal bool steerEnemyCrowds = true;
        EnemyFlowField enemyFlow;
        internal EnemyFlowField EnemyFlow => useEnemyFlowField && enemyFlow != null && enemyFlow.Uses(ground) ? enemyFlow : null;
        [SerializeField] Material practicePigment;
        internal PracticeRange Range { get; private set; }
        [SerializeField] string mapId = SpawnRules.DefaultMapId;
        internal bool IsPractice => practiceRange;
        internal IGameDataCatalog Catalog { get; private set; }
        internal SpawnRuleRow MapRule { get; private set; }
        public SpawnRules waves = new SpawnRules();
        [Min(.1f)] public float pickupRadius = 3f;
        public EnemySpec[] roster;
        public MeshCollider ground;
        internal S.World.LandscapeSnow Snow { get; private set; }
        public Camera eyes;
        public BattleHudView hudPrefab;
        public Material white, black, crystal, inkSplashMaterial;
        [SerializeField] Mesh dewPearlMesh;
        [SerializeField] Mesh heartCandyMesh;
        [SerializeField] Material heartCandyMaterial;
        [SerializeField, Range(0f, 1f)] float normalHeartDropChance = .005f;
        [SerializeField] WaterDropRound waterDrop;
        [SerializeField] BattleWorldRewards worldRewards = new BattleWorldRewards();

        public const int PlayerLayer = 8, EnemyLayer = 9;
        public const int MapMask = 1 << 0;

        readonly BattleStateMachine stateMachine = new BattleStateMachine();
        DamageLedger damageLedger = new DamageLedger();
        readonly Dictionary<Part, (ChainItem[] rack, GunRuntime gun)> weaponConfigs = new();
        // Only carried guns tick or grant reserve effects. Keep returned builds off the active list.
        // The range and its challenge keep the player's slot order rather than catalogue order.
        BattleHeldWeapon[] rangeSlots;
        Dictionary<Part, (ChainItem[] rack, GunRuntime gun)> storedPracticeGuns;
        EnemyRegistry enemyRegistry;
        BattleMenus menus;
        BattlePlayerView playerView;
        SpecialAmmo specialAmmo;
        FocusBeam beam;
        internal bool FocusActive => beam && beam.gameObject.activeSelf;
        Shot beamShot;
        InstrumentRound beamRound;
        LandscapePlayArea area;
        LandscapeDayNight palette;
        int pendingRegular, pendingElites;
        bool pendingBoss;
        float grace;

        internal BattleHudView Hud { get; private set; }
        internal BattleMenus Menus => menus;
        internal WaterDropRound WaterDrop => waterDrop;
        internal bool UIPointer => Playing && BattleInputSnapshot.Sample().AltHeld;
        public RunDirector Director { get; private set; }
#if UNITY_EDITOR
        internal void TestAdventureStage(int stage)
        {
            Director = new RunDirector(waves, stage: stage);
            worldRewards.Bind(this, area, 0);
        }
#endif
        public RunState Run { get; private set; }
        public GunRuntime Gun { get; private set; }
        public ScreenState Screen => stateMachine.Current;
        public bool Playing => stateMachine.IsPlaying;
        internal float EffectDeltaTime => Screen == ScreenState.Victory || Screen == ScreenState.Defeat
            ? Time.unscaledDeltaTime : Time.deltaTime;
        public float Hp { get; private set; }
        internal readonly ShieldPool Shields = new ShieldPool();
        internal float Shield => Shields.Total;
        internal double TimeUntilRegen { get; private set; }
        public BattleEnemy Boss => enemyRegistry != null ? enemyRegistry.Boss : null;
        RewardFlow rewards;
        public Part[] Offers => rewards?.Offers;
        internal string InteractionPrompt => InRoomRange ? RoomInteractionPrompt : worldRewards.Prompt;
        internal Material GuideMaterial => worldRewards.GuideMaterial;
        internal int UnopenedChests => worldRewards.UnopenedChests;
        internal RewardSource Reward => rewards.Source;
        public int Kills { get; private set; }

        internal BattleObjectFactory ObjectFactory { get; private set; }
        internal BattleScheduler Scheduler { get; private set; }
        internal CombatResolver Combat { get; private set; }
        internal BattleSummons Summons { get; private set; }

        internal bool HasSummonCore(ChainItem item)
        {
            foreach (var weapon in weaponConfigs.Values)
                if (Array.IndexOf(weapon.rack, item) >= 0) return true;
            return false;
        }
        internal SpecialAmmo SpecialAmmoService => specialAmmo;

        internal ObjectPool<BattleProjectile> FriendlyShots => ObjectFactory.FriendlyShots;
        internal ObjectPool<BattleProjectile> EnemyShots => ObjectFactory.EnemyShots;
        internal ObjectPool<InstrumentProjectile> InstrumentShots => ObjectFactory.InstrumentShots;
        internal ObjectPool<InstrumentImpact> InstrumentImpacts => ObjectFactory.InstrumentImpacts;
        internal ObjectPool<WaterGrenade> Grenades => ObjectFactory.Grenades;
        internal ObjectPool<WaterGrenadeSplash> GrenadeSplashes => ObjectFactory.GrenadeSplashes;
        internal ObjectPool<BattleImpactSplash> ImpactSplashes => ObjectFactory.ImpactSplashes;
        internal ObjectPool<BattleHeartPickup> Hearts => ObjectFactory.Hearts;
        internal ObjectPool<BattlePickup> Crystals => ObjectFactory.Crystals;

        internal InstrumentRound FocusImpactRound => RoundFor(Part.FocusCore);
        internal ModifierEffects ModifierArt { get; private set; }
        internal SpecialAmmoPresentation AmmoArt { get; private set; }
        internal bool IsRolling => playerView.IsRolling;
        internal Vector3 MuzzlePosition => InRoomRange && !enabled ? playerView.EyePosition : playerView.MuzzlePosition;
        // First-person effects sit just beyond the hand model. World-space effects use the port itself.
        internal Vector3 MuzzleEffectPoint(Vector3 origin, Vector3 direction, float firstPersonLead) =>
            playerView.ShowingBody ? origin : origin + direction * firstPersonLead;
        internal Vector3 PlayerAimPosition => playerView.EyePosition;
        internal Vector3 InterceptOffset(float flightTime) => enemyRegistry.InterceptOffset(flightTime);
        internal EliteContours Contours { get; private set; }
        internal BattleCrowd Crowd { get; private set; }

        internal static TrialLoadout StartingLoadout { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStartingLoadout() => StartingLoadout = null;

        static InstrumentRound RoundFor(Part kind) => ContentCatalog.GetRoundCore(kind);

        // Populate the existing fields once. Play checks can still override them after Awake.
        internal void BindRules(IGameDataCatalog catalog)
        {
            Catalog = catalog;
            MapRule = catalog.GetSpawnRule(mapId);
            waves.MapId = MapRule.MapId;
            pickupRadius = catalog.Player.PickupRadius;
            if (practiceRange) return;
            waves.Apply(MapRule);
            normalHeartDropChance = catalog.Economy.NormalHeartChance;
        }

        internal readonly Sfx Sounds = new Sfx();
        bool levelSoundPending;

        void Awake()
        {
            // TavernRange adds this component during room startup, then supplies the room references.
            if (TryGetComponent<S.UI.StartRoomHud>(out _)) return;
            try
            {
                InitializeSession();
                // A rejected arrival can return without throwing. The loading overlay owns the retry.
                if (RunContext.Unclaimed == null) Sounds.Begin(gameObject.scene, practiceRange, Screen);
            }
            catch (Exception ex) when (RunContext.Unclaimed != null)
            {
                enabled = false;
                if (Hud) Hud.gameObject.SetActive(false);
                Debug.LogError("地图初始化失败 " + ex);
            }
        }

        void InitializeSession()
        {
            BindRules(GameDataCatalog.Current);
            Sounds.Prepare();
            if (!InRoomRange) gameObject.layer = PlayerLayer;
            playerView = GetComponent<BattlePlayerView>();
            Crowd = gameObject.AddComponent<BattleCrowd>();
            Contours = eyes.gameObject.AddComponent<EliteContours>();
            if (!InRoomRange) Time.timeScale = 1f;
            Hp = PlayerDef.MaxHp;

            ObjectFactory = new BattleObjectFactory(
                transform, white, black, waterDrop.flight,
                heartCandyMaterial, heartCandyMesh, crystal, dewPearlMesh);
            Scheduler = new BattleScheduler(
                (s, orig, d, muz) =>
                {
                    var from = muz && !s.Prepaid ? MuzzlePosition : orig;
                    if (s.ReplayDelay <= 0f) { Volley(s, from, d, muz, false); return; }
                    s.ReplayDelay = 0f;
                    Sounds.Fire(Catalog.GetWeapon(s.SourceFrame).WeaponAssetKey, playerView.ThirdPerson);
                    Emit(s, from, d, muz, false);
                },
                (s, orig, d) => specialAmmo.TraceLaserPulse(s, orig, d));
            Combat = new CombatResolver(this, ObjectFactory);
            Summons = new BattleSummons(this);

            if ((practiceRange || testBattle) && RunContext.Unclaimed != null)
                throw new InvalidOperationException("测试战斗或练习场不能接收正式关卡");
            if (!practiceRange)
            {
                context = RunContext.Receive(mapId);
                testBattle |= context.IsMapTest;
            }
            if (context != null) pickupRadius += context.Setup.PickupRadiusBonus;
            var preset = context?.Trial;
            Director = new RunDirector(waves, trial: context?.Trial != null, stage: Stage, challenge: IsChallenge);
            if (practiceRange)
            {
                Run = new RunState(Environment.TickCount, Parts.Count);
                Run.SetPracticeTier(Math.Min(3, ItemFusion.MaxLevel));
            }
            else
            {
                int level = IsChallenge || preset != null ? RunState.MaxLevel : 1;
                Run = context.State ?? new RunState(Environment.TickCount, startingLevel: level, setup: context.Setup);
            }

            rewards = new RewardFlow(Run, GunFits, Catalog.Economy.ChestMaxQuota);
            ContentCatalog.EnsureLoaded();
            if (context?.State != null) RestoreRun();
            else if (IsChallenge) context.ChallengeLoadout.Equip(this);
            else if (!InRoomRange) InitializeLoadout(preset);

            InitializeWorld();
            if (context?.Resume != null) RestoreBattle(context.Resume);
            context?.Accept();
            if (!practiceRange && RunContext.Unclaimed == null)
            {
                if (context.Resume == null) BeginMapBonuses();
                saving = !testBattle && !IsChallenge && SaveSlots.Current != null;
                SaveProgress();
            }
        }

        void InitializeLoadout(TrialLoadout preset)
        {
            if (preset != null)
            {
                var choices = hudPrefab.GetComponent<BattleMenus>().WeaponChoices;
                var weapon = Array.Find(choices, choice => choice.Frame == preset.Frame);
                if (weapon != playerView.WeaponPrefab) playerView.EquipWeapon(weapon);
                preset.Equip(Run);
            }
            var frame = playerView.WeaponPrefab.Frame;
            if (preset == null)
                Run.Equipment[0] = new ChainItem(Run.StartingBullet(Catalog.GetWeapon(frame).DefaultAmmo));
            Run.UseSlots(GunStats.For(frame).Slots);
            Gun = new GunRuntime(Run.Equipment, frame);
            weaponConfigs.Add(frame, (Run.Equipment, Gun));
            if (practiceRange)
            {
                rangeSlots = new BattleHeldWeapon[2];
                rangeSlots[0] = playerView.WeaponPrefab;
                storedPracticeGuns = new();
            }
            if (roomRack) roomRack.SetEquipped(frame);
        }

        void InitializeWorld()
        {
            AmmoArt = gameObject.AddComponent<SpecialAmmoPresentation>();
            AmmoArt.Bind(this);
            var effects = new GameObject("配件战斗表现");
            effects.transform.SetParent(ground.transform, false);
            ModifierArt = effects.AddComponent<ModifierEffects>();
            ModifierArt.Bind(AmmoArt);
            specialAmmo = gameObject.AddComponent<SpecialAmmo>();
            specialAmmo.Bind(this);

            area = ground.GetComponent<LandscapePlayArea>();
            Snow = ground.GetComponent<S.World.LandscapeSnow>();
            if (ground.TryGetComponent(out palette)) palette.WarmInk(transform.position, inkSplashMaterial);
            else EnemyInkSplash.Prewarm(ground, InRoomRange ? ground.bounds.center : transform.position, inkSplashMaterial);
            enemyRegistry = new EnemyRegistry(this, roster, area, palette);

            Hud = Instantiate(hudPrefab);
            menus = Hud.GetComponent<BattleMenus>();
            menus.Bind(this);
            Hud.Bind(this);
            worldRewards.Bind(this, area, context?.UnopenedChests ?? 0);
            if (InRoomRange) return; // Leave movement, cursor and input with the tavern until entry.
            Hud.PauseRequested += Pause;
            if (!EventSystem.current)
                new GameObject("Battle EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            GetComponent<LandscapeWalkTest>().BindBattle(this);
            Show(ScreenState.Playing);
        }

        void Start()
        {
            if (!practiceRange || InRoomRange) return;
            Range = new PracticeRange(this, practicePigment);
            Hud.BindRange(Range);
        }

        public event Action ItemUseRequested, ItemCycleRequested;

        bool waitForAttackRelease;

        void Update()
        {
            if (S.UI.SceneLoadingView.PortalActive || (InRoomRange && !roomWalker.isActiveAndEnabled)) return;
            if (BattleFinished) Summons?.Clear();
            var input = BattleInputSnapshot.Sample();

            if (practiceRange && input.BagToggleDown)
            {
                if (Playing) OpenStationLoadout();
                else if (Screen == ScreenState.Bag) Resume();
                return;
            }
            if (input.EscapeDown)
            {
                if (Playing && InRoomRange) return;
                if (Playing) Show(ScreenState.Pause);
                else if (Screen == ScreenState.Contract) SelectContract(-1);
                else if (ReplacingParts) CancelPartReplacement();
                else if (ReplacingGun) CancelReplacement();
                else if (Screen == ScreenState.Pause) menus.PauseEscape();
                else if (Screen == ScreenState.Shop) Resume();
                else if (Screen == ScreenState.Bag) Resume();
                return;
            }
            if (!Playing) return;

            if (input.InteractDown && InRoomRange && TryOpenRoomInteraction()) return;
            if (practiceRange && input.ResetStatsDown) Range.Reset();
            bool rackKeys = AtWeaponRack;
            if (input.UseItemDown && !rackKeys) ItemUseRequested?.Invoke();
            if (input.CycleItemDown) ItemCycleRequested?.Invoke();
            if (rangeSlots != null && input.QuickSlot > 0)
            {
                int index = input.QuickSlot - 1;
                // The rack consumes slot keys after resolving the current gaze in LateUpdate.
                if (!rackKeys && index < rangeSlots.Length && rangeSlots[index] &&
                    rangeSlots[index].Frame != EquippedFrame)
                    EquipConfigured(rangeSlots[index]);
            }
            else if (input.QuickSlot > 0)
            {
                int slot = input.QuickSlot;
                foreach (var choice in menus.WeaponChoices)
                {
                    if (!CanSelectWeapon(choice) || --slot != 0) continue;
                    if (choice != playerView.WeaponPrefab) EquipAvailable(choice);
                    break;
                }
            }
            else if (!practiceRange && weaponConfigs.Count == Catalog.Economy.GunLimit && input.QuickSwapWeaponDown)
            {
                var next = Array.Find(menus.WeaponChoices, w => CanSelectWeapon(w) && w.Frame != playerView.WeaponPrefab.Frame);
                if (next) EquipConfigured(next);
            }
            if (input.AltToggled)
                BattleStateMachine.SetPointer(UIPointer);

            float dt = Time.deltaTime;
            if (Shields.Tick(dt)) Hud.RefreshShield();
            if (Clearing) { AdvanceClear(); return; }
            if (!practiceRange) worldRewards.Tick(dt, input.InteractDown);
            if (!Playing) return;

            grace -= dt;
            TickHealthRegen(dt);
            foreach (var config in weaponConfigs.Values)
                if (config.gun != Gun) config.gun.TickReserve(dt);
            TickCompanion(dt);
            Combat.Tick(dt);
            if (!Safe) Summons.Tick(dt);
            Gun.Tick(dt);
            if (input.ReloadDown) Gun.StartReload();
            UpdateWeaponEffects();

            if (practiceRange || Safe) return;
            if (useEnemyFlowField && area)
            {
                enemyFlow ??= new EnemyFlowField(ground, area.Centre, area.Radius);
                enemyFlow.Tick(transform.position, Time.time);
            }
            enemyRegistry.TickRelocation(dt);
            if (Contract?.Tick(dt) == true) CompleteContract();
            Director.Tick(dt, enemyRegistry.RegularAlive + pendingRegular, out int wave, out int elites, out bool boss);
            pendingElites += elites;
            if (!Director.BossPhase && Director.Timeline.Challenge?.Resting == true)
            {
                pendingRegular = 0;
                return;
            }
            if (boss)
            {
                pendingBoss = true;
                pendingRegular = pendingElites = 0;
                enemyRegistry.ClearPack();
            }
            if (pendingBoss)
            {
                if (enemyRegistry.TrySpawnBoss()) pendingBoss = false;
                return;
            }
            if (wave > 0 && pendingRegular == 0)
                pendingRegular = enemyRegistry.BeginPack(wave);
            if (pendingElites > 0 && enemyRegistry.TrySpawnRandomElite()) { pendingElites--; return; }
            if (pendingRegular > 0) enemyRegistry.AdvancePack(dt, ref pendingRegular);
        }

        void LateUpdate()
        {
            if (saving && (saveRequested || Playing && Time.unscaledTime >= nextSave)) SaveProgress();
            if (S.UI.SceneLoadingView.PortalActive || !Playing || UIPointer || Clearing || IsRolling ||
                InRoomRange && !roomWalker.isActiveAndEnabled)
            {
                Gun.CancelCharge();
                DrawStoredShots(0);
                playerView.UpdateCharge();
                AmmoArt.UpdateCharge(0f, Vector3.zero, Vector3.forward);
                StopBeam();
                return;
            }
            var input = BattleInputSnapshot.Sample();
            if (!input.FireHeld || input.FirePressed) waitForAttackRelease = false;
            bool held = input.FireHeld && !waitForAttackRelease;
            bool fired = Gun.Trigger(input.FirePressed && !waitForAttackRelease, held, Time.deltaTime, out var shot);
            playerView.UpdateCharge();
            float modifier = Gun.ModifierChargeProgress;
            float charge = Gun.LaserChargeProgress > 0f ? Gun.LaserChargeProgress : modifier;
            Vector3 direction = charge > 0f ? Aim(MuzzlePosition, 30f) : Vector3.forward;
            AmmoArt.UpdateModifierReady(modifier, MuzzlePosition, direction);
            AmmoArt.UpdateCharge(charge, MuzzlePosition, direction);
            DrawStoredShots(Gun.StoredCount);
            if (fired)
                FireGroup(shot, null);
            else if (held && !Gun.Charging && Gun.ReloadLeft <= 0f && beam && beam.gameObject.activeSelf)
                beam.Trace(this, beamRound, beamShot, MuzzlePosition, Aim(MuzzlePosition, beamShot.Range), false, true);
            else
                StopBeam();
        }

        void StopBeam()
        {
            if (beam && beam.gameObject.activeSelf) beam.StopBeam();
        }

        internal Vector3 Aim(Vector3 origin, float range) => playerView.ShotDirection(origin, range);

        internal void TryFireWeapon(Vector3? aimPoint = null)
        {
            if (Playing && !IsRolling && Gun.TryFire(out var shot)) FireGroup(shot, aimPoint);
        }

        void FireGroup(Shot shot, Vector3? target)
        {
            bool paying = Gun.Channeling;
            StopBeamUnlessFocus(shot);
            Sounds.Fire(Catalog.GetWeapon(EquippedFrame).WeaponAssetKey, playerView.ThirdPerson);
            playerView.PlayShot(shot.Kind == Part.ChargeLaser || !target.HasValue && shot.Kind == Part.FocusCore);
            FireOne(shot, true);
            foreach (var extra in Gun.ExtraShots) FireOne(extra, false);
            int meteors = Gun.TakeMeteors();
            for (int i = 0; i < meteors; i++) CallPassiveMeteor();

            void FireOne(Shot current, bool primary)
            {
                bool stored = current.Prepaid && current.StoredIndex < storedMarkers.Count;
                var origin = stored ? storedMarkers[current.StoredIndex].root.position : MuzzlePosition;
                var dir = target.HasValue ? (target.Value - origin).normalized : Aim(origin, current.Range);
                current.FixedAim = target.HasValue;
                if (current.ReplayDelay > 0f)
                {
                    Scheduler.ScheduleReplay(current, origin, dir);
                    return;
                }
                if (current.Kind == Part.ChargeLaser)
                {
                    specialAmmo.BeginLaser(current, origin, dir, true, paying ? Gun : null, !target.HasValue && !stored);
                    paying = false;
                }
                else Emit(current, origin, dir, true, primary && !stored && !target.HasValue);
            }
        }

        void StopBeamUnlessFocus(Shot shot)
        {
            var round = RoundFor(shot.Kind);
            if (!round || round.pattern != InstrumentPattern.Focus) StopBeam();
        }

        internal void Emit(Shot shot, Vector3 origin, Vector3 dir, bool muzzle, bool sustain)
        {
            if (!Playing || dir.sqrMagnitude < .00001f) return;
            if (shot.Kind == Part.ChargeLaser)
            {
                specialAmmo.BeginLaser(shot, origin, dir, muzzle, null, false);
                return;
            }
            Volley(shot, origin, dir, muzzle, sustain);
            if (shot.Burst > 1) Scheduler.ScheduleVolleyBurst(in shot, origin, dir, muzzle);
        }

        void Volley(Shot shot, Vector3 origin, Vector3 dir, bool muzzle, bool sustain)
        {
            // Scatter pellets share one look. Scheduled bursts advance on their own volley.
            shot.VisualVariant = AmmoArt.NextVariant(shot.Kind);
            Launch(shot.ForPellet(0), origin, dir, muzzle, sustain);
            if (shot.Pellets != 3) return;
            var side = shot.ForPellet(1);
            float angle = (shot.Effects?.SpreadDegrees ?? 20f) * shot.Spread;
            Launch(side, origin, Quaternion.AngleAxis(-angle, Vector3.up) * dir, muzzle, false);
            Launch(side, origin, Quaternion.AngleAxis(angle, Vector3.up) * dir, muzzle, false);
        }

        internal void LaunchProjectile(Shot shot, Vector3 origin, Vector3 direction, bool muzzle, bool sustain)
        {
            shot.VisualVariant = AmmoArt.NextVariant(shot.Kind);
            Launch(shot, origin, direction, muzzle, sustain);
        }

        void Launch(Shot shot, Vector3 origin, Vector3 direction, bool muzzle, bool sustain)
        {
            shot.StartFlight();
            if (shot.Kind == Part.Magnet) shot.Positive = specialAmmo.NextPole();
            var round = RoundFor(shot.Kind);
            // Lift wide rounds clear of the floor without allowing the muzzle to pass through cover.
            if (muzzle && shot.Kind == Part.Bubble &&
                Physics.Raycast(origin, Vector3.down, out var floor, shot.Radius + .04f, MapMask, QueryTriggerInteraction.Ignore))
            {
                float rise = (shot.Radius + .04f) / Mathf.Max(.5f, floor.normal.y) - floor.distance;
                if (rise > 0f) origin += Vector3.up * rise;
            }
            if (muzzle && !(round is WaterGrenadeRound) &&
                Physics.Linecast(PlayerAimPosition, origin, out var cover, MapMask, QueryTriggerInteraction.Ignore))
            {
                if (shot.Kind == Part.Lance)
                    AmmoArt.Lances.Stick(cover, direction, shot.Radius, 0);
                else if (shot.Kind == Part.SeedCore)
                    AmmoArt.PetalHit(cover.point, cover.normal, shot.ChildIndex, shot.Radius);
                else if (round is WaterDropRound dew && shot.Kind == Part.DewCore && !shot.Fragment)
                    dew.Splash(this, cover, direction, shot.Radius, white, dew: true);
                else if (round) round.ImpactAt(this, shot, cover, direction);
                else if (shot.Kind != Part.Gravity)
                    SplashAt(cover, direction, shot.Radius, true);
                if (shot.SummonCore != null) Summons.OnImpact(shot, cover.point, cover.normal);
                Contact(shot, null, cover.point, cover.normal, direction, shot.Damage);
                return;
            }
            if (muzzle && !(round is WaterGrenadeRound) &&
                Physics.CheckSphere(origin, round && round.pattern == InstrumentPattern.Horn ? .0001f : shot.Radius,
                    MapMask, QueryTriggerInteraction.Ignore))
                return;

            if (!shot.Fragment && LaunchCore(shot, origin, direction, muzzle)) return;
            if (round is WaterGrenadeRound grenade)
                Grenades.Get().Launch(this, grenade, shot, origin, direction, muzzle);
            else if (round && round.pattern == InstrumentPattern.Focus)
            {
                if (sustain && !beam)
                {
                    beam = new GameObject("Focused beam").AddComponent<FocusBeam>();
                    beam.transform.SetParent(transform, true);
                }
                var pulse = sustain ? beam : ObjectFactory.AcquireBeamPulse(.07f);
                if (sustain) { beamRound = round; beamShot = shot; }
                pulse.Trace(this, round, shot, origin, direction, true, muzzle && !shot.FixedAim && !shot.Returned);
            }
            else if (round is WaterDropRound drop)
                BattleProjectile.Launch(this, origin, direction, shot, true, drop);
            else if (round && round.pattern == InstrumentPattern.Horn)
                InstrumentShots.Get().Launch(this, round, shot, origin, direction);
            else
                BattleProjectile.Launch(this, origin, direction, shot, true);
        }

        internal void SplashAt(RaycastHit hit, Vector3 incoming, float radius, bool friendly) =>
            waterDrop.Splash(this, hit, incoming, radius, friendly ? white : black);

        internal Vector3 AssistAim(Vector3 origin, Vector3 target, float range, int strength)
        {
            var view = eyes.transform;
            float best = Mathf.Cos(strength * 2f * Mathf.Deg2Rad);
            Vector3 point = target;
            using (var scope = PhysicsQueryService.OverlapSphere(view.position, range, 1 << EnemyLayer))
            {
                for (int i = 0; i < scope.Count; i++)
                {
                    if (!scope.Buffer[i].TryGetComponent<BattleEnemy>(out var enemy) ||
                        !enemy.isActiveAndEnabled || enemy.Hp <= 0f) continue;
                    var aim = enemy.Aim;
                    var delta = aim - origin;
                    float score = Vector3.Dot((aim - view.position).normalized, view.forward);
                    if (score <= best || delta.sqrMagnitude > range * range || Vector3.Dot(delta, view.forward) <= 0 ||
                        Physics.Linecast(view.position, aim, MapMask, QueryTriggerInteraction.Ignore) ||
                        Physics.Linecast(origin, aim, MapMask, QueryTriggerInteraction.Ignore)) continue;
                    best = score;
                    point = aim;
                }
            }
            return Vector3.Slerp((target - origin).normalized, (point - origin).normalized, strength / 3f);
        }

        internal BattleEnemy Track(BattleEnemy previous, float range)
        {
            var view = eyes.transform;
            Vector3 viewPos = view.position;
            Vector3 viewFwd = view.forward;
            float rangeSq = range * range;

            bool TryMeasureCos(BattleEnemy e, out float cos)
            {
                cos = -1f;
                if (!e || !e.isActiveAndEnabled || e.Hp <= 0f) return false;
                Vector3 to = e.Aim - viewPos;
                float sq = to.sqrMagnitude;
                if (sq > rangeSq) return false;
                if (sq < 1e-8f) { cos = 1f; return true; }
                cos = Vector3.Dot(viewFwd, to) / Mathf.Sqrt(sq);
                return cos >= HomingCosThreshold;
            }

            if (TryMeasureCos(previous, out _)) return previous;

            BattleEnemy best = null;
            float bestCos = -1f;
            using (var scope = PhysicsQueryService.OverlapSphere(viewPos, range, 1 << EnemyLayer))
            {
                for (int i = 0; i < scope.Count; i++)
                {
                    if (!scope.Buffer[i].TryGetComponent<BattleEnemy>(out var e) || !TryMeasureCos(e, out float cos))
                        continue;
                    if (cos > bestCos)
                    {
                        best = e;
                        bestCos = cos;
                    }
                }
            }
            return best;
        }

        internal void Contact(Shot shot, BattleEnemy actor, Vector3 point, Vector3 normal, Vector3 dir, float damage,
            bool directDamage = true, Vector3? impactDirection = null, FocusBeam beam = null)
        {
            if (Snow && !actor && normal.y > .45f) Snow.Impact(point, shot.Radius * 2.2f);
            Combat.ApplyContact(shot, actor, point, normal, dir, damage, directDamage, impactDirection, beam);
        }

        internal bool TrySpawn(EnemySpec spec) => enemyRegistry.TrySpawn(spec);
        internal BattleEnemy SpawnAt(EnemySpec spec, bool asBoss, Vector3 point) => enemyRegistry.SpawnAt(spec, asBoss, point);
        internal void Retire(BattleEnemy actor, EnemySpec spec)
        {
            if (actor == Boss && Clearing) bossRetired = true;
            enemyRegistry.Retire(actor, spec);
        }

        public Vector2 ClampToMap(Vector2 point, float inset)
        {
            if (area) return area.ClampPosition(point, inset);

            // The tavern range builds a rectangular combat floor without a LandscapePlayArea.
            var bounds = ground.bounds;
            float halfX = Mathf.Max(0f, bounds.extents.x - inset);
            float halfZ = Mathf.Max(0f, bounds.extents.z - inset);
            return new Vector2(
                Mathf.Clamp(point.x, bounds.center.x - halfX, bounds.center.x + halfX),
                Mathf.Clamp(point.y, bounds.center.z - halfZ, bounds.center.z + halfZ));
        }

        public void DamagePlayer(float damage) => DamagePlayer(damage, Vector3.zero);

        internal void DamagePlayer(float damage, Vector3 impactDirection, float strength = 1f)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            if (BattleFrameTrace.Mode == "crowd" || BattleFrameTrace.Mode == "crowdMiss") return;
#endif
            if (!Playing || Safe || grace > 0f || damage <= 0f) return;
            if (bellReady)
            {
                bellReady = false;
                grace = PlayerDef.HitGrace;
                Hud.NotifyProgress("battle.bell");
                return;
            }
            if (Restricted(ContractKind.Fragile)) damage *= 1.5f;
            damage = Shields.Absorb(damage);
            Hp = Mathf.Max(0f, Hp - damage);
            TimeUntilRegen = RegenDelay;
            playerView.NotifyDamage(impactDirection, damage > 0f ? strength : strength * .55f);
            Hud.AnimateHealth(Hp, PlayerDef.MaxHp);
            grace = PlayerDef.HitGrace * (Restricted(ContractKind.Pursuit) ? .5f : 1f);
            if (Hp <= 0f) Show(ScreenState.Defeat);
        }

        public void EnemyDied(BattleEnemy actor, EnemySpec spec, bool killedByPlayer)
        {
            if (!enemyRegistry.NotifyDied(actor, spec)) return;
            if (Snow && spec.hoverHeight <= 0f) Snow.Impact(GroundBelow(actor.transform.position), actor.BodyRadius * 1.65f, true);
            if (actor.IsBoss && (!Playing || Safe || actor != Boss)) return;
            var economy = Catalog.Economy;
            actor.DropXp = actor.IsBoss ? economy.BossXp : spec.elite ? economy.EliteXp : economy.NormalXp;
            if (actor.BossAdd && !killedByPlayer) actor.DropXp = 0;
            if (killedByPlayer && !actor.IsBoss && !practiceRange)
            {
                if (spec.elite) Director.RecordElite();
                else Director.Timeline.RecordKill(actor.KillWeight / enemyRegistry.MeanKillWeight);
            }
            if (killedByPlayer)
            {
                Kills++;
                ref readonly var eco = ref Catalog.Economy;
                int lowThresh = Mathf.RoundToInt((eco.NormalWaterLowProb > 0f ? eco.NormalWaterLowProb : .7f) * 100f);
                int reward = actor.IsBoss ? eco.BossWater
                    : spec.elite ? eco.EliteWater
                    : Random.Range(0, 100) < lowThresh ? eco.NormalWaterLow : eco.NormalWaterHigh;
                if (actor.BossAdd) Director.Timeline.LimitLoot(ref reward, ref actor.DropXp);
                if (!spec.elite && !actor.IsBoss) reward = Director.Timeline.SettleWater(reward);
                if (reward > 0 && !Restricted(ContractKind.Tithe)) Run.AwardWater(reward);
                if (!practiceRange) OnProgressKill(spec.elite, actor.IsBoss);
            }
            if (spec.elite && !actor.IsBoss && killedByPlayer) worldRewards.DropChest(GroundBelow(actor.transform.position));
            if (actor.IsBoss) BossDefeated(actor.transform.position);
        }

        internal Vector3 GroundBelow(Vector3 at) => PhysicsQueryService.ProjectToGround(ground, at);

        internal bool RollHeartDrop(EnemySpec spec)
        {
            ref readonly var eco = ref Catalog.Economy;
            return (spec.elite && eco.EliteGuaranteedHeart) || normalHeartDropChance >= 1f || Random.value < normalHeartDropChance;
        }

        internal int MagnetPulse { get; private set; }

        internal void ActivateMagnet()
        {
            MagnetPulse++;
            Hud.NotifyProgress("battle.magnet");
        }

        internal bool RollMagnetDrop()
        {
            float chance = Catalog.Economy.MagnetDropChance;
            return !practiceRange && (chance >= 1f || Random.value < chance);
        }

        internal void DropLoot(BattleEnemy actor, EnemySpec spec, bool dropHeart, bool dropMagnet)
        {
            Vector3 at = GroundBelow(actor.transform.position);
            if (dropHeart || dropMagnet)
            {
                Vector3 side = Vector3.ProjectOnPlane(eyes.transform.right, Vector3.up).normalized;
                float spacing = spec.elite && !actor.IsBoss ? 1.15f : .4f;
                if (dropHeart) BattleHeartPickup.Drop(this, GroundBelow(at + side * spacing) + Vector3.up * .25f);
                if (dropMagnet) BattleMagnetPickup.Drop(this, GroundBelow(at - side * Mathf.Max(.8f, spacing)) + Vector3.up * .55f);
            }
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            if (BattleFrameTrace.Mode == "noXP") return;
#endif
            if (actor.DropXp > 0) BattlePickup.Drop(this, at + Vector3.up * .24f, actor.DropXp);
        }

        internal void CollectHeart() => Heal(Catalog.Economy.HeartHealRatio);

        void TickHealthRegen(float dt)
        {
            if (Hp <= 0f || Hp >= PlayerDef.MaxHp) return;
            TimeUntilRegen -= dt;
            while (TimeUntilRegen <= 0 && Hp < PlayerDef.MaxHp)
            {
                TimeUntilRegen += RegenInterval;
                Heal(RegenRatio);
            }
        }

        void Heal(float ratio)
        {
            if (!CanHeal) return;
            float healed = Mathf.Min(PlayerDef.MaxHp, Hp + PlayerDef.MaxHp * ratio);
            if (healed == Hp) return;
            Hp = healed;
            Hud.AnimateHealth(Hp, PlayerDef.MaxHp);
        }

        public void Collect(int amount)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.Collect);
#endif
            if (Carries(MagicItem.Prism)) amount += amount / 4;
            AddExperience(amount);
            if (Run.Pending > 0 && Playing) NextReward();
        }

        void AddExperience(int amount)
        {
            int before = Run.Level;
            Run.AddXp(amount);
            levelSoundPending |= Run.Level > before;
        }

        void NextReward() => BeginReward(RewardSource.Level);

        internal void OpenChestReward(int xp, Part[] preferred)
        {
            Run.AwardWater(Catalog.Economy.ChestOpenWater + (Carries(MagicItem.Purse) ? 20 : 0));
            AddExperience(xp);
            BeginReward(RewardSource.EliteChest, preferred);
        }

        internal RunState.ShopStock ActiveShop { get; private set; }
        internal void ClearActiveShop() => ActiveShop = null;

        internal bool RefreshShop() =>
            Screen == ScreenState.Shop && ActiveShop != null && ActiveShop.Refresh();

        internal bool TryShopMerge(BagReplacement[] slots, out ChainItem result, out int water)
        {
            result = null;
            water = 0;
            return Screen == ScreenState.Shop && ActiveShop != null &&
                ActiveShop.TryMerge(slots, out result, out water);
        }

        internal bool DiscardPart(int slot) =>
            Screen == ScreenState.Bag && Run.Discard(slot);

        internal bool BuyMerchandise(int slot)
        {
            if (Screen != ScreenState.Shop || ActiveShop == null || !ActiveShop.Buy(slot)) return false;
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

        internal bool CanSelectWeapon(BattleHeldWeapon weapon) =>
            (practiceRange && !InRoomRange) || OwnsWeapon(weapon);
        internal bool OwnsWeapon(BattleHeldWeapon weapon) => weaponConfigs.ContainsKey(weapon.Frame);
        internal BattleHeldWeapon ChestGun { get; private set; }
        internal bool ReplacingGun { get; private set; }
        internal int ChestPicks => rewards.Picks;
        internal bool[] ChestSelected => rewards.Selected;

        internal double DamageFor(Part frame) => damageLedger.GetDamage(frame);
        internal void RecordDamage(Part frame, double damage) => damageLedger.Record(frame, damage);
        internal void RecordPlagueDamage(Dictionary<Part, int> sources, int totalLayers, double lost) =>
            damageLedger.RecordPlagueTick(sources, totalLayers, lost);

        internal GunRuntime GunFor(BattleHeldWeapon weapon) => weaponConfigs[weapon.Frame].gun;
        internal ChainItem[] RackFor(BattleHeldWeapon weapon) => weaponConfigs[weapon.Frame].rack;

        internal int SelectedParts => rewards.SelectedParts;

        bool GunFits(int reserved)
        {
            int free = Run.FreeBagSlots - reserved;
            if (free < 0) return false;
            int maxGuns = Catalog.Economy.GunLimit;
            if (weaponConfigs.Count < maxGuns) return true;
            foreach (var config in weaponConfigs.Values)
                if (RunState.Overflow(config.rack, ChestGun.Frame) <= free) return true;
            return false;
        }

        internal int ChestQuota => rewards.Quota;
        internal bool CanSelectChest(int index) => rewards.CanSelect(index);

        internal void CancelReplacement() => ReplacingGun = false;

        internal void ReplaceGun(BattleHeldWeapon old)
        {
            if (Screen != ScreenState.Upgrade || !ReplacingGun || !weaponConfigs.ContainsKey(old.Frame)) return;
            var frame = ChestGun.Frame;
            if (RunState.Overflow(RackFor(old), frame) + SelectedParts > Run.FreeBagSlots) return;
            var rack = Run.TransferRack(RackFor(old), frame);
            if (rack == null) return;
            weaponConfigs.Remove(old.Frame);
            ReceiveGun(rack);
            CommitChestParts();
        }

        void ReceiveGun(ChainItem[] rack)
        {
            var frame = ChestGun.Frame;
            if (IsChallenge)
            {
                // Fill the empty slot, or the slot vacated by the weapon just traded in.
                int index = Array.FindIndex(rangeSlots, w => !w || !OwnsWeapon(w));
                rangeSlots[index] = ChestGun;
            }
            weaponConfigs.Add(frame, (rack, new GunRuntime(rack, frame)));
            EquipConfigured(ChestGun);
            ReplacingGun = false;
        }

        internal void SelectStationWeapon(BattleHeldWeapon prefab)
        {
            if (Screen == ScreenState.Bag && CanSelectWeapon(prefab) && playerView.WeaponPrefab != prefab)
                EquipAvailable(prefab);
        }

        internal void SelectPracticeTier(int tier)
        {
            if (practiceRange && Screen == ScreenState.Bag) Run.SetPracticeTier(tier);
        }

#if UNITY_EDITOR
        // Test fixtures enumerate the weapon catalogue without binding a gameplay key.
        internal void CyclePracticeWeapon()
        {
            if (!practiceRange || !Playing) return;
            var choices = menus.WeaponChoices;
            int index = Array.IndexOf(choices, playerView.WeaponPrefab);
            EquipAvailable(choices[(index + 1) % choices.Length]);
        }
#endif

        void EquipAvailable(BattleHeldWeapon prefab, int? targetSlot = null)
        {
            var frame = prefab.Frame;
            if (!weaponConfigs.ContainsKey(frame))
            {
                if (!practiceRange) return;
                // The stand-alone practice station still fills the spare slot first.
                int index = targetSlot ?? (!rangeSlots[1] ? 1 : rangeSlots[0].Frame == EquippedFrame ? 0 : 1);
                if (rangeSlots[index])
                {
                    var returned = rangeSlots[index].Frame;
                    storedPracticeGuns[returned] = weaponConfigs[returned];
                    weaponConfigs.Remove(returned);
                }
                if (!storedPracticeGuns.Remove(frame, out var config))
                {
                    var rack = new ChainItem[Run.Equipment.Length];
                    rack[0] = new ChainItem(Run.StartingBullet(Catalog.GetWeapon(frame).DefaultAmmo));
                    config = (rack, new GunRuntime(rack, frame));
                }
                weaponConfigs.Add(frame, config);
                rangeSlots[index] = prefab;
            }
            EquipConfigured(prefab);
        }

        void EquipConfigured(BattleHeldWeapon prefab)
        {
            var frame = prefab.Frame;
            var config = weaponConfigs[frame];
            Gun.Stow();
            if (Gun.Channeling) specialAmmo.CancelChannel();
            StopBeam();
            playerView.EquipWeapon(prefab);
            Run.EquipRack(config.rack, frame);
            Gun = config.gun;
            if (roomRack) roomRack.SetEquipped(rangeSlots[0].Frame, rangeSlots[1]?.Frame);
            if (frame == Part.JellyfishFrame || !weaponConfigs.ContainsKey(Part.JellyfishFrame)) HideCompanion();
            Gun.Draw();
        }

        internal bool MovePart(int from, int to)
        {
            if (Screen != ScreenState.Bag || !Run.Move(from, to)) return false;
            Gun.Refresh();
            return true;
        }

        void BeginReward(RewardSource source, Part[] preferred = null)
        {
            rewards.Begin(source, preferred);
            if (source == RewardSource.Level && levelSoundPending)
            {
                levelSoundPending = false;
                Sounds.Play(SfxId.LevelUp);
            }
            if (source == RewardSource.EliteChest)
            {
                var pool = Array.FindAll(menus.WeaponChoices, w => !weaponConfigs.ContainsKey(w.Frame));
                ChestGun = pool[Random.Range(0, pool.Length)];
                ReplacingGun = false;
            }
            Show(ScreenState.Upgrade);
        }

        internal void ConfirmChest()
        {
            if (Screen == ScreenState.Upgrade && Reward == RewardSource.MapBoss)
            {
                ConfirmBoss(Array.Empty<BagReplacement>());
                return;
            }
            if (Screen != ScreenState.Upgrade || Reward != RewardSource.EliteChest || ReplacingGun
                || ChestPicks != ChestQuota || SelectedParts > Run.FreeBagSlots) return;
            if (ChestSelected[Offers.Length])
            {
                if (!GunFits(SelectedParts)) return;
                int maxGuns = Catalog.Economy.GunLimit;
                if (weaponConfigs.Count >= maxGuns)
                {
                    ReplacingGun = true;
                    return;
                }
                var rack = new ChainItem[Run.Equipment.Length];
                rack[0] = new ChainItem(Run.StartingBullet(Catalog.GetWeapon(ChestGun.Frame).DefaultAmmo));
                ReceiveGun(rack);
            }
            CommitChestParts();
        }

        void CommitChestParts()
        {
            rewards.CommitParts();
            FinishReward();
        }

        public void Choose(int index)
        {
            if (Screen == ScreenState.Upgrade && !ReplacingGun && !ReplacingParts && rewards.Choose(index)) FinishReward();
        }

        void FinishReward()
        {
            ChestGun = null;
            if (rewards.Finish()) NextReward();
            else
            {
                Show(ScreenState.Playing);
                UnlockExit();
            }
        }

        internal Part EquippedFrame => playerView.WeaponPrefab.Frame;

        internal void GiveUp()
        {
            if (Screen != ScreenState.Pause) return;
            Show(ScreenState.Defeat);
        }

        public void Pause() { if (Playing) Show(ScreenState.Pause); }

        public void Resume()
        {
            if (Screen == ScreenState.Contract) return;
            if (Screen == ScreenState.Bag && !practiceRange && Offers == null) worldRewards.ReleaseStationWave();
            Show(Offers != null ? ScreenState.Upgrade : ScreenState.Playing);
        }

        void Show(ScreenState state)
        {
            stateMachine.TransitionTo(state, this, Hud, menus, UIPointer);
            if (!saving) return;
            if (state == ScreenState.Defeat || state == ScreenState.Victory || state == ScreenState.Pause)
                SaveProgress();
            else saveRequested = true;
        }

        public void Restart()
        {
            Time.timeScale = 1f;
            if (IsChallenge) RunContext.BeginChallenge(mapId, context.ChallengeLoadout, context.ChallengeNickname);
            else if (context?.IsMapTest == true) RunContext.BeginMapTest(mapId);
            else if (practiceRange || testBattle) SceneFlowService.Reload(gameObject.scene);
            else RunContext.Begin(restart: true);
        }

        void OnDestroy()
        {
            Sounds.End();
            if (Hud) Hud.PauseRequested -= Pause;
            Summons?.Clear();
            Scheduler?.Clear();
            ObjectFactory?.Dispose();
            enemyRegistry?.Dispose();
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
