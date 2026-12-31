using S.AppServices.Enemies;
using S.Core;
using S.Core.Balance;
using S.Infrastructure.PhysicsQuery;
using S.World;
using UnityEngine;

namespace S.Battle
{
    internal enum DamageKind
    {
        Direct, Critical, Blast, Lightning, Burn, Plague, Freeze, Collision, Trail, Gravity, Magnet
    }

    [DefaultExecutionOrder(-50)]
    public sealed partial class BattleEnemy : MonoBehaviour
    {
        internal const float BoxScale = .90f;
        const float DefaultLocomotionPace = .85f;
        const float KnockbackDeceleration = 28f;
        const float HitInterval = .2f;
        const float RangedAttackRate = .75f;
        const float ChallengeRangedRateBonus = 1.25f;
        const float HitFlashDuration = .16f;
        const float LootDropPhase = .8f;
        static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");
        static readonly int StatusInk = Shader.PropertyToID("_StatusInk");

        BattleSession session;
        EnemySpec spec;
        EnemyRow stats;
        internal bool BossAdd;
        internal int DropXp;
        internal float HiddenSeconds;
        internal PackRole GroupRole => stats.PackRole;
        internal float KillWeight => stats.KillWeight;
        internal float FirstAttackDelay;
        Rigidbody motor;
        BoxCollider box;
        readonly BattleCrowd.Agent crowdAgent = new BattleCrowd.Agent();
        readonly EnemyStatusController status = new EnemyStatusController();

        Vector3 desiredVelocity, facing, knockbackVelocity;
        float floorOffset, supportedY;
        Vector3 lastSnowStep;
        Plane supportPlane;
        Vector2 supportXZ;
        GameObject visual;
        EnemyMotion motion;
        AnimationClip clip;
        float clipAge, cooldown, speed, damage, reach, radius, strafeLeft;
        SkinnedMeshRenderer body;
        MaterialPropertyBlock hitProperties;
        float flashRemaining, nextRecoilTime;
        Vector3 inkSize, obstacleNormal;
        float nextPose, poseElapsed, probeLeft, compressionDuration;
        float interruptedClipAge, nextHitTime;
        bool dropHeart, dropMagnet;
        bool attacking, resolved, dead, splashPending, lootPending;
        bool killedByPlayer;
        BomberWarning warning;
        Vector3 strafe;
        SummonThreat threat;
        internal SummonAgent AggroTarget => threat.Target;
        internal int ForcedThreat => threat.Priority;
        internal void Taunt(SummonAgent ram)
        {
            if (!Armored) threat.Force(ram, controlScale);
        }
        Vector3 AttackAim => AggroTarget?.Aim ?? session.PlayerAimPosition;

        // Mirrored status fields preserved for diagnostics and automated reflection checks.
        float burnEnd;
        int plagueLayers;
        Vector4 statusInk;
        int focusHits;
        float focusEnd;
        Shot collisionShot;
        System.Collections.Generic.Dictionary<ShotLink, int> relayHits;
        internal bool Frozen => status.IsFrozen;
        internal EnemyStatusController Status => status;

        PracticeTargetFeedback practiceFeedback;
        internal PracticeDamage Meter { get; private set; }
        internal bool PracticeTarget => Meter != null;
        internal int PracticeBreaks { get; private set; }
        float remaining;

        internal void InitPractice(BattleSession owner, Material pigment, CapsuleCollider puppet = null, MeshRenderer visual = null)
        {
            session = owner;
            gameObject.layer = BattleSession.EnemyLayer;
            box = gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(.91f, 1.59f, .64f);
            box.center = new Vector3(0, 1.22f, 0);
            radius = .45f;
            MaxHp = Hp = owner.Director.SpawnHealth(false, false, false);
            Meter = new PracticeDamage();
            if (puppet)
            {
                // Reuse each doll's authored footprint without a second wall blocking projectile hits.
                puppet.enabled = false;
                box.center = puppet.center;
                radius = puppet.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z);
                box.size = new Vector3(puppet.radius * 2f, puppet.height, puppet.radius * 2f);
            }
            practiceFeedback = new PracticeTargetFeedback(transform, pigment, visual);
            ResetPractice();
        }

        internal void ResetPractice()
        {
            threat = default;
            Meter.Reset();
            remaining = MaxHp;
            PracticeBreaks = focusHits = plagueLayers = 0;
            burnEnd = 0;
            status.Reset();
            relayHits?.Clear();
            focusEnd = 0f;
            if (session.AmmoArt) session.AmmoArt.ClearFocus(this);
            SetStatusInk(Vector4.zero);
            practiceFeedback.Reset();
            SetHitFlash(0);
        }
        internal bool IsDead => dead;
        public bool IsBoss { get; private set; }
        internal int SpawnVersion { get; private set; }
        public float Hp { get; private set; }
        public float MaxHp { get; private set; }
        internal SkinnedMeshRenderer BodyRenderer => body;
        internal float BodyRadius => radius;
        internal bool CanRelocate => isActiveAndEnabled && AggroTarget == null && !dead && !PracticeTarget && !attacking &&
            !spec.elite && !IsBoss && status.SlowUntil <= Time.time && status.BurnEnd <= Time.time && status.PlagueLayers == 0 &&
            !status.IsFrozen && status.ActivePullVelocity == Vector3.zero && knockbackVelocity == Vector3.zero;
        public Vector3 Aim => transform.TransformPoint(box.center);
        internal Vector3 HeadPosition => Aim + Vector3.up * spec.restBounds.extents.y;

        internal void ClearDesiredVelocity() => desiredVelocity = Vector3.zero;

        internal bool CountFocusHit(Shot shot)
        {
            if (dead || !session.Catalog.TryGetSpecialAmmo(Part.FocusCore, shot.Level, out var sp)) return false;
            if (Time.time >= focusEnd) focusHits = 0;
            focusEnd = Time.time + sp.Duration * shot.Duration;
            bool burst = ++focusHits >= sp.MaxCount;
            if (burst) focusHits = 0;
            session.AmmoArt.Focus(this, focusHits, burst, focusEnd);
            return burst;
        }

        internal bool RelayReady(ShotLink link)
        {
            relayHits ??= new System.Collections.Generic.Dictionary<ShotLink, int>();
            relayHits.TryGetValue(link, out int count);
            bool ready = count + 1 >= link.BossThreshold;
            relayHits[link] = ready ? 0 : count + 1;
            return ready;
        }

        internal void Prepare(BattleSession owner, EnemySpec definition)
        {
            session = owner;
            spec = definition;
            if (!motor) BuildModel();
        }

        public void Init(BattleSession owner, EnemySpec definition, bool asBoss)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.Spawn);
            BattleFrameSimulation.Registered(this);
#endif
            SpawnVersion++;
            BossAdd = false;
            DropXp = 0;
            HiddenSeconds = FirstAttackDelay = 0;
            relayHits?.Clear();
            collisionShot = default;
            focusEnd = 0f;
            focusHits = 0;
            IsBoss = asBoss;
            Prepare(owner, definition);

            var catalog = owner.Catalog;
            string modelName = spec.model ? spec.model.name : null;
            bool bomber = spec.role == EnemyRole.Bomber;
            stats = catalog.GetEnemyStats(modelName, (EnemyArchetypeRole)spec.role, spec.elite, IsBoss);
            // Place resets the stride clock using the current spawn's cycle distance.
            ResetSpawnState();
            var mapRule = owner.MapRule;

            float threat = owner.Director.Pressure;
            MaxHp = owner.Director.SpawnHealth(IsBoss, spec.elite, bomber, modelName);
            Hp = MaxHp;

            status.Reset();
            burnEnd = 0f;
            plagueLayers = 0;
            SetStatusInk(Vector4.zero);

            float locomotionPace = stats.LocomotionPace > 0f ? stats.LocomotionPace : DefaultLocomotionPace;
            damage = stats.BaseDamage * (1f + mapRule.DmgThreatBonus * threat);
            speed = stats.MoveSpeed * locomotionPace;
            if (owner.IsChallenge) speed *= spec.hoverHeight > 0f ? 1.15f : 1.10f;
            reach = spec.role == EnemyRole.Melee ? radius + stats.ReachOffset : stats.ReachOffset;
            ResetBoss();
            Play(spec.walk);
        }

        [System.Serializable]
        internal struct Snapshot
        {
            public int rosterIndex, focus;
            public BossState bossState;
            public EnemyStatusController.Snapshot status;
            public Vector3 position, strafe, knockbackVelocity;
            public Quaternion rotation;
            public bool boss, attacking, resolved, bossAdd;
            public float hp, maxHp, damage, cooldown, firstAttackDelay, attackAge, strafeLeft, focusLeft;
        }

        internal Snapshot Capture(int index) => new Snapshot
        {
            rosterIndex = index, boss = IsBoss, bossAdd = BossAdd, position = motor.position, rotation = motor.rotation,
            status = status.Capture(), bossState = bossState,
            hp = Hp, maxHp = MaxHp, damage = damage, cooldown = cooldown, firstAttackDelay = FirstAttackDelay, focus = focusHits, focusLeft = Mathf.Max(0f, focusEnd - Time.time),
            attacking = attacking, resolved = resolved, attackAge = clip == spec.hit ? interruptedClipAge : clipAge,
            strafeLeft = strafeLeft, strafe = strafe, knockbackVelocity = knockbackVelocity
        };

        internal void Restore(Snapshot saved)
        {
            ResetNavigation();
            Hp = saved.hp;
            MaxHp = saved.maxHp;
            BossAdd = saved.bossAdd;
            damage = saved.damage;
            cooldown = saved.cooldown;
            FirstAttackDelay = saved.firstAttackDelay;
            focusHits = saved.focusLeft > 0f ? saved.focus : 0;
            focusEnd = Time.time + saved.focusLeft;
            if (focusHits > 0) session.AmmoArt.Focus(this, focusHits, false, focusEnd, true);
            status.Restore(saved.status);
            attacking = saved.attacking;
            resolved = saved.resolved;
            strafeLeft = saved.strafeLeft;
            strafe = saved.strafe;
            knockbackVelocity = saved.knockbackVelocity;
            motor.rotation = saved.rotation;
            if (IsBoss) RestoreBoss(saved.bossState);
            if (attacking) Play(spec.attack, saved.attackAge);
            if (attacking && !resolved && spec.role == EnemyRole.Bomber)
                warning.Begin(session.Sounds, this, spec.attack.length * spec.impactTime, saved.attackAge);
        }

        void ResetSpawnState()
        {
            visual.transform.localScale = Vector3.one * spec.CombatSize;
            var rest = spec.restBounds;
            box.size = rest.size * BoxScale;
            box.center = rest.center;
            radius = Mathf.Max(.2f, Mathf.Min(box.size.x, box.size.z) * .5f);
            floorOffset = spec.hoverHeight - rest.min.y + .015f;
            if (spec.elite || IsBoss) session.Contours.Track(body, IsBoss);
            if (flashRemaining > 0f) SetHitFlash(0f);

            nextRecoilTime = 0f;
            motor.isKinematic = false;
            Place(SnapToTerrain(transform.position), transform.rotation);
            box.enabled = true;
            // SnapToTerrain owns height. With Y locked, a ramp contact pushes the box downhill.
            // Reapply after enabling the collider on every pooled spawn.
            Physics.IgnoreCollision(box, session.ground);
            session.Crowd.Add(crowdAgent);

            threat = default;
            warning.Cancel(session.Sounds);
            attacking = resolved = dead = splashPending = lootPending = killedByPlayer = false;
            cooldown = 0f;
            nextHitTime = 0f;
        }

        internal void Relocate(Vector3 groundPoint, Quaternion rotation)
        {
            supportPlane = new Plane(Vector3.up, groundPoint);
            Place(groundPoint + Vector3.up * floorOffset, rotation);
        }

        void Place(Vector3 position, Quaternion rotation)
        {
            ResetNavigation();
            lastSnowStep = position;
            desiredVelocity = facing = knockbackVelocity = obstacleNormal = strafe = Vector3.zero;
            strafeLeft = 0f;
            probeLeft = Random.value * .12f;
            supportXZ = new Vector2(position.x, position.z);
            supportedY = position.y;
            motor.linearVelocity = motor.angularVelocity = Vector3.zero;
            transform.SetPositionAndRotation(position, rotation);
            motor.position = position;
            motor.rotation = rotation;
            poseElapsed = 0f;
            motion.Reset(Mathf.RoundToInt(probeLeft * 10000000f) ^ SpawnVersion, stats.CycleMeters);
        }

        void OnDestroy()
        {
            motion?.Dispose();
            bossFx?.Dispose();
        }

        void BuildModel()
        {
            gameObject.layer = BattleSession.EnemyLayer;
            visual = Instantiate(spec.model, transform);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.Euler(0f, spec.meshYaw, 0f);
            // Sample at unit scale so skinning and the renderer transform do not both apply the combat scale.
            visual.transform.localScale = Vector3.one;
            body = visual.transform.Find("Body").GetComponent<SkinnedMeshRenderer>();
            if (!visual.TryGetComponent<Animator>(out _)) visual.AddComponent<Animator>();
            inkSize = EnemyInkSplash.MeasureBody(visual.transform, body);
            motion = new EnemyMotion(visual.transform, spec, inkSize.y,
                session.GetComponent<BattlePlayerView>().MotionSource, session.ground);
            if (spec.restBounds.size == Vector3.zero)
            {
                var baked = new Mesh();
                body.BakeMesh(baked, false);
                var vertices = baked.vertices;
                var toRoot = transform.worldToLocalMatrix * body.transform.localToWorldMatrix;
                var bounds = new Bounds(toRoot.MultiplyPoint3x4(vertices[0]), Vector3.zero);
                for (int i = 0; i < vertices.Length; i++)
                    bounds.Encapsulate(toRoot.MultiplyPoint3x4(vertices[i]));
                spec.restBounds = new Bounds(bounds.center * spec.CombatSize, bounds.size * spec.CombatSize);
                Destroy(baked);
            }
            box = gameObject.AddComponent<BoxCollider>();
            motor = gameObject.AddComponent<Rigidbody>();
            crowdAgent.body = motor;
            crowdAgent.box = box;
            motor.useGravity = false;
            motor.centerOfMass = Vector3.zero;
            motor.maxDepenetrationVelocity = 3f;
            motor.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotation;
            motor.interpolation = RigidbodyInterpolation.Interpolate;
            motor.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        }

        Vector3 SnapToTerrain(Vector3 position)
        {
            var ray = new Ray(position + Vector3.up * 12f, Vector3.down);
            supportPlane = default;
            if (session.ground.Raycast(ray, out var ground, 32f))
            {
                supportPlane = new Plane(ground.normal, ground.point);
                position.y = ground.point.y + floorOffset;
            }
            return position;
        }

        void FixedUpdate()
        {
            if (PracticeTarget || dead || !session.Playing) return;
            Vector3 p = motor.position;
            if (session.Snow && spec.hoverHeight <= 0f) session.Snow.TrackEnemy(p, radius, ref lastSnowStep);
            float dt = Time.fixedDeltaTime;
            if (Armored)
            {
                BossMotor(dt);
                return;
            }
            Vector3 velocity = desiredVelocity;
            if (knockbackVelocity.sqrMagnitude > 0f)
            {
                float brakingTime = Mathf.Min(dt, knockbackVelocity.magnitude / KnockbackDeceleration);
                var endVelocity = Vector3.MoveTowards(knockbackVelocity, Vector3.zero, KnockbackDeceleration * dt);
                velocity = (knockbackVelocity + endVelocity) * (.5f * brakingTime / dt);
                knockbackVelocity = endVelocity;
                if (collisionShot.Effects != null)
                {
                    CheckBowling(Aim, velocity * dt);
                    if (dead) return;
                    if (endVelocity == Vector3.zero) collisionShot = default;
                }
            }
            velocity += status.PullVelocity(p);
            Vector2 target = session.ClampToMap(new Vector2(p.x + velocity.x * dt, p.z + velocity.z * dt), radius);
            motor.linearVelocity = new Vector3((target.x - p.x) / dt, 0f, (target.y - p.z) / dt);
            if (facing.sqrMagnitude > .001f)
                motor.MoveRotation(Quaternion.RotateTowards(motor.rotation, Quaternion.LookRotation(facing), 420f * dt));
        }

        void OnDisable()
        {
            bossFx?.Clear();
            if (session) warning.Cancel(session.Sounds);
            if (session && session.Contours && spec != null && (spec.elite || IsBoss)) session.Contours.Untrack(body);
            if (!PracticeTarget && session && session.Crowd) session.Crowd.Remove(crowdAgent);
        }

        void Play(AnimationClip action, float age = 0f)
        {
            clip = action;
            clipAge = age;
            // Reuse this clip's phase roll so a death doesn't consume an extra gameplay RNG draw.
            float phase = Random.value;
            nextPose = phase / 48f;
            if (action == spec.death) compressionDuration = EnemyRupture.CompressionDuration(phase);
            poseElapsed = 0f;
            motion.Sample(clip, age, 0f, Vector3.zero, Vector3.forward, supportPlane);
        }

        // Use the viewer, not the AI target, to decide which poses can be skipped.
        // Nearby actors and large silhouettes advance every render frame like the player.
        float PoseInterval()
        {
            bool walking = clip == spec.walk;
            if (!body.isVisible) return walking ? .125f : .08f;
            var camera = session.eyes;
            if (!camera) return 1f / 60f;
            float distance = Vector3.Distance(camera.transform.position, Aim);
            float halfFrame = camera.orthographic ? camera.orthographicSize
                : distance * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
            float extent = Mathf.Max(inkSize.x, inkSize.y) * visual.transform.localScale.y;
            if (distance < 5f || extent >= halfFrame * .25f) return 0f;
            return !walking || distance < 10f ? 1f / 60f : 1f / 30f;
        }

        void SamplePose(float time, bool force = false)
        {
            float interval = PoseInterval();
            if (!force && time < clip.length && poseElapsed < Mathf.Min(nextPose, interval)) return;
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(dead ? FrameTask.DeathPose : FrameTask.LivePose);
#endif
            var root = visual.transform;
            var velocity = dead ? Vector3.zero : root.InverseTransformDirection(motor.linearVelocity);
            var aim = dead ? Vector3.forward : root.InverseTransformDirection(AttackAim - Aim).normalized;
            motion.Sample(clip, time, poseElapsed, velocity, aim, supportPlane);
            nextPose = force || interval <= 0f ? interval : interval - Mathf.Repeat(poseElapsed - nextPose, interval);
            poseElapsed = 0f;
        }

        void Update()
        {
            practiceFeedback?.Tick(session.EffectDeltaTime);
            if (flashRemaining > 0f)
                SetHitFlash(Mathf.Max(0f, flashRemaining - session.EffectDeltaTime));
            if (dead)
            {
                UpdateDeath();
                return;
            }
            if (!session.Playing) return;
            if (focusHits > 0 && Time.time >= focusEnd)
            {
                focusHits = 0;
                session.AmmoArt.ClearFocus(this);
            }
            threat.Tick(Time.deltaTime);
            if (PracticeTarget) { TickStatus(); return; }
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.EnemyAI);
#endif
            Vector3 p = motor.position;
            Vector2 xz = new Vector2(p.x, p.z);
            if ((supportXZ - xz).sqrMagnitude > .000001f)
            {
                supportXZ = xz;
                supportedY = SnapToTerrain(p).y;
            }
            float height = supportedY;
            if (spec.hoverHeight > 0f)
                height += motion.FlightHeight;
            if (Mathf.Abs(p.y - height) > .0005f)
                motor.position = new Vector3(p.x, height, p.z);

            float dt = Time.deltaTime;
            desiredVelocity = Vector3.zero;
            crowdAgent.intent = Vector3.zero;
            TickStatus();
            if (dead || status.IsFrozen) return;

            poseElapsed += dt;
            clipAge += clip == spec.hit ? dt / controlScale : dt;
            if (clip == spec.hit)
            {
                SamplePose(Mathf.Min(clipAge, clip.length));
                if (clipAge >= clip.length)
                {
                    nextHitTime = Time.time + HitInterval;
                    Play(attacking ? spec.attack : spec.walk, interruptedClipAge);
                }
                return;
            }

            cooldown -= dt;
            var victim = AggroTarget;
            Vector3 delta = (victim?.Position ?? session.transform.position) - transform.position;
            delta.y = 0f;
            float distance = delta.magnitude;
            Vector3 forward = delta.normalized;
            if (IsBoss && TickBoss(dt, forward, distance)) return;
            if (attacking)
            {
                if (!resolved && spec.role == EnemyRole.Ranged) Face(forward);
                float release = clip.length * spec.impactTime;
                bool due = !resolved && clipAge >= release;
                if (!resolved && spec.role == EnemyRole.Bomber)
                    warning.Tick(session.Sounds, this, clipAge, release);
                // Sample the release pose exactly, even when a slow frame crosses the attack marker.
                SamplePose(due ? release : Mathf.Min(clipAge, clip.length), due);
                if (due)
                {
                    resolved = true;
                    Impact(distance);
                    if (dead || !session.Playing) return;
                }
                if (clipAge >= clip.length)
                {
                    attacking = false;
                    cooldown = stats.AttackCooldown > 0f ? stats.AttackCooldown : (spec.role == EnemyRole.Ranged ? 1.55f : .55f);
                    if (spec.role == EnemyRole.Ranged)
                    {
                        strafe = Quaternion.Euler(0f, Random.Range(65f, 125f) * (Random.value < .5f ? -1f : 1f), 0f) * forward;
                        float sMin = stats.StrafeMin > 0f ? stats.StrafeMin : .7f;
                        float sMax = stats.StrafeMax > 0f ? stats.StrafeMax : 1.35f;
                        strafeLeft = Random.Range(sMin, sMax);
                        // Strafing overlaps cooldown. Scale the full cycle without retiming the release pose.
                        float cycle = clip.length + Mathf.Max(cooldown, strafeLeft);
                        float rate = session.IsChallenge ? RangedAttackRate * ChallengeRangedRateBonus : RangedAttackRate;
                        cooldown = cycle / rate - clip.length;
                    }
                    Play(spec.walk);
                }
                return;
            }

            SamplePose(Mathf.Repeat(clipAge, clip.length));
            if (strafeLeft > 0f)
            {
                strafeLeft -= dt;
                Move(strafe, dt);
                Face(forward);
                return;
            }
            if (distance <= reach && !Physics.Linecast(Aim, AttackAim, BattleSession.MapMask))
            {
                Face(forward);
                if (FirstAttackDelay > 0f)
                {
                    cooldown = FirstAttackDelay;
                    FirstAttackDelay = 0;
                }
                if (cooldown <= 0f)
                {
                    attacking = true;
                    resolved = false;
                    Play(spec.attack);
                    if (spec.role == EnemyRole.Bomber)
                        warning.Begin(session.Sounds, this, spec.attack.length * spec.impactTime);
                }
            }
            else
            {
                if (victim == null && session.EnemyFlow is { } flow)
                    Pursue(flow.For(spec), p, forward, distance, dt);
                else Move(forward, dt);
                Face(forward);
            }
        }

        void Face(Vector3 dir) => facing = dir;

        internal void PullToward(Vector3 point, float pullSpeed)
        {
            if (!dead && !Armored && !PracticeTarget) status.PullToward(motor.position, point, pullSpeed * controlScale);
        }

        internal void PullPulse(Vector3 point, float speed, float duration)
        {
            if (!dead && !Armored && !PracticeTarget) status.PullPulse(point, speed * controlScale, duration);
        }

        internal void Bowl(Shot shot, Vector3 direction)
        {
            if (dead || Armored || PracticeTarget) return;
            direction = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            if (direction.sqrMagnitude < .01f) return;
            var fx = shot.Effects;
            float distance = stats.KnockbackDist > 0f ? stats.KnockbackDist : fx.KnockbackDistance;
            PushOutward(direction, distance * (1f + fx.Knockback));
            collisionShot = shot;
        }

        void CheckBowling(Vector3 start, Vector3 step)
        {
            using var scope = PhysicsQueryService.OverlapCapsule(start, start + step, radius,
                1 << BattleSession.EnemyLayer);
            for (int i = 0; i < scope.Count; i++)
            {
                if (!scope.Buffer[i].TryGetComponent<BattleEnemy>(out var other) ||
                    other == this || other.IsDead || Vector3.Dot(other.Aim - start, step) < 0f) continue;
                var shot = collisionShot;
                collisionShot = default;
                float amount = shot.Damage * shot.Effects.CollisionDamage;
                session.Combat.Secondary(shot, other, amount, DamageKind.Collision, step.normalized);
                session.Combat.Secondary(shot, this, amount, DamageKind.Collision, reactionDirection: -step.normalized);
                return;
            }
        }

        internal void ApplyStatus(Shot shot, float hitDamage)
        {
            status.Apply(session, this, box.bounds, in shot, hitDamage);
            burnEnd = status.BurnEnd;
            plagueLayers = status.PlagueLayers;
        }

        void SetStatusInk(Vector4 value)
        {
            if (statusInk == value) return;
            statusInk = value;
            if (PracticeTarget) return;
            hitProperties ??= new MaterialPropertyBlock();
            body.GetPropertyBlock(hitProperties);
            hitProperties.SetVector(StatusInk, value);
            body.SetPropertyBlock(hitProperties);
        }

        void TickStatus()
        {
            var ink = status.Tick(session, this, box.bounds, statusInk);
            burnEnd = status.BurnEnd;
            plagueLayers = status.PlagueLayers;
            if (!dead) SetStatusInk(ink);
        }

        internal void SlowFor(float seconds)
        {
            if (!Armored) status.SlowFor(seconds * controlScale);
        }

        internal void PushOutward(Vector3 direction, float distance)
        {
            if (!dead && !Armored) knockbackVelocity = direction * Mathf.Sqrt(2f * KnockbackDeceleration * distance * controlScale);
        }

        void Move(Vector3 dir, float dt)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.MoveEnemy);
#endif
            probeLeft -= dt;
            if (probeLeft <= 0f)
            {
                probeLeft = .12f;
                // Casts still see the terrain. Keep looking for a wall beyond the slope.
                obstacleNormal = Vector3.zero;
                using var hits = PhysicsQueryService.SphereCastSorted(Aim, radius * .7f, dir,
                    radius + .75f, BattleSession.MapMask);
                for (int i = 0; i < hits.Count; i++)
                {
                    var hit = hits.Buffer[i];
                    if (hit.collider == session.ground) continue;
                    obstacleNormal = hit.normal;
                    break;
                }
            }
            if (obstacleNormal.sqrMagnitude > 0f && Vector3.Dot(dir, obstacleNormal) < 0f)
            {
                var side = Vector3.Cross(Vector3.up, obstacleNormal).normalized;
                if (Vector3.Dot(side, dir) < 0f) side = -side;
                dir = (dir * .16f + side).normalized;
            }
            desiredVelocity = dir * speed * Mathf.Lerp(1f, status.MoveSpeedScale, controlScale);
        }

        void Impact(float distance)
        {
            Vector3 start = spec.role == EnemyRole.Ranged ? motion.Muzzle : Aim;
            var victim = AggroTarget;
            Vector3 target = victim?.Aim ?? session.PlayerAimPosition;
            bool clear = !Physics.Linecast(start, target, BattleSession.MapMask);
            if (spec.role == EnemyRole.Melee) session.Sounds.PlayAt(SfxId.Melee, start);
            if (spec.role == EnemyRole.Ranged)
            {
                if (!clear) return;
                float shotSpeed = stats.EnemyShotSpeed > 0f ? stats.EnemyShotSpeed : 9f;
                if (victim == null && session.IsChallenge)
                    target += session.InterceptOffset(Vector3.Distance(start, target) / shotSpeed);
                Vector3 dir = (target - start).normalized;
                if (dir == Vector3.zero) dir = transform.forward;
                float shotRadius = stats.EnemyShotRadius > 0f ? stats.EnemyShotRadius : .12f;
                float shotRange = stats.EnemyShotRange > 0f ? stats.EnemyShotRange : 25f;
                BattleProjectile.Launch(session, start, dir,
                    new Shot { Damage = damage, Speed = shotSpeed, Radius = shotRadius, Range = shotRange }, false);
                session.Sounds.PlayAt(SfxId.Ranged, start);
                Vector3 back = Vector3.ProjectOnPlane(-dir, Vector3.up).normalized;
                if (stats.ShotRecoil > 0f)
                    knockbackVelocity = (back == Vector3.zero ? -transform.forward : back) * Mathf.Sqrt(2f * KnockbackDeceleration * stats.ShotRecoil);
            }
            else if (spec.role == EnemyRole.Bomber)
            {
                float blast = stats.BomberBlastRadius > 0f ? stats.BomberBlastRadius : 3.2f;
                warning.Cancel(session.Sounds);
                session.Sounds.PlayAt(SfxId.BomberBlast, start);
                session.Summons.Blast(start, blast, damage);
                if (Vector3.ProjectOnPlane(session.transform.position - transform.position, Vector3.up).sqrMagnitude <= blast * blast &&
                    !Physics.Linecast(start, session.PlayerAimPosition, BattleSession.MapMask))
                    session.DamagePlayer(damage, session.PlayerAimPosition - start, 1.2f);
                Die(false);
            }
            else if (clear && distance <= reach + .3f)
            {
                var push = target - start;
                if (victim != null) victim.Hurt(damage, push);
                else session.DamagePlayer(damage * (1f - session.Gun.Effects.Reduction), push);
            }
        }

        void SetHitFlash(float remaining)
        {
            flashRemaining = remaining;
            if (PracticeTarget)
            {
                practiceFeedback.Flash(remaining / HitFlashDuration);
                return;
            }
            hitProperties ??= new MaterialPropertyBlock();
            body.GetPropertyBlock(hitProperties);
            hitProperties.SetFloat(HitFlashId, remaining / HitFlashDuration);
            body.SetPropertyBlock(hitProperties);
        }

        public bool Hit(float amount) => Hit(amount, Vector3.zero);

        internal bool Hit(float amount, Vector3 impactDirection, Part sourceFrame = default, DamageKind kind = DamageKind.Direct,
            int summonerId = 0, bool passiveButterfly = false, Vector3? reactionDirection = null)
        {
            if (dead || !session.Playing || session.Safe || amount <= 0f || session.InRoomRange && !session.enabled) return false;
            threat.Record(summonerId == 0 ? null : session.Summons.Find(summonerId));
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.Hit);
#endif
            if (PracticeTarget)
            {
                double now = Time.timeAsDouble;
                Meter.Record(now, amount);
                session.Hud?.ShowDamage(this, amount, kind);
                session.Range.Combined.Record(now, amount);
                // Simulate a normal enemy for kill relays without capping damage or awarding loot.
                remaining -= amount;
                session.OnWeaponDamage(sourceFrame, amount, remaining <= 0f, this, passiveButterfly);
                if (remaining <= 0f) { remaining = MaxHp; PracticeBreaks++; }
                practiceFeedback.Strike(reactionDirection ?? impactDirection, kind);
                SetHitFlash(HitFlashDuration);
                return true;
            }
            float before = Hp;
            Hp = Mathf.Max(0f, Hp - amount);
            double lost = before - Hp;
            session.OnWeaponDamage(sourceFrame, (float)lost, Hp <= 0f, this, passiveButterfly);
            session.Hud?.ShowDamage(this, (float)lost, kind);
            if (lost > 0 && Hp > 0f && !IsBoss)
                session.Hud?.ShowEnemyHealth(this);
            if (kind == DamageKind.Plague)
                session.RecordPlagueDamage(status.PlagueSources, status.PlagueLayers, lost);
            else
                session.RecordDamage(sourceFrame, lost);
            SetHitFlash(HitFlashDuration);
            // Keep the visual impulse independent of the hit-stun and knockback cooldowns.
            if (lost > 0)
                motion.React(reactionDirection ?? impactDirection, kind, Armored, Hp <= 0f);
            // Elemental damage can react visually without pushing or consuming the recoil cooldown.
            if (kind is DamageKind.Lightning or DamageKind.Burn or DamageKind.Plague or DamageKind.Freeze)
                impactDirection = Vector3.zero;
            impactDirection.y = 0f;
            if (!Armored && Hp > 0f && impactDirection.sqrMagnitude > .0001f && Time.time >= nextRecoilTime)
            {
                float distance = stats.KnockbackDist > 0f
                    ? stats.KnockbackDist
                    : (IsBoss ? .32f : spec.elite ? .65f : 1.15f);
                if (knockbackVelocity.sqrMagnitude < 2f * KnockbackDeceleration * distance * controlScale)
                    PushOutward(impactDirection.normalized, distance);
                nextRecoilTime = Time.time + .30f;
            }
            if (Hp == 0f) Die(true);
            else if (!Armored && amount > 0f && spec.hit && clip != spec.hit && Time.time >= nextHitTime)
            {
                interruptedClipAge = clipAge;
                desiredVelocity = facing = Vector3.zero;
                motor.linearVelocity = Vector3.zero;
                motion.Hit();
                Play(spec.hit);
            }
            return true;
        }

        void Die(bool playerKill)
        {
            SetStatusInk(Vector4.zero);
            if (dead) return;
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.Death);
#endif
            dead = true;
            EndBoss();
            killedByPlayer = playerKill;
            warning.Cancel(session.Sounds);
            focusHits = 0;
            if (session.AmmoArt) session.AmmoArt.ClearFocus(this);
            Hp = 0f;
            box.enabled = false;
            session.Crowd.Remove(crowdAgent);
            motor.linearVelocity = Vector3.zero;
            motor.isKinematic = true;
            dropHeart = playerKill && session.RollHeartDrop(spec);
            dropMagnet = playerKill && (IsBoss || session.RollMagnetDrop());
            if (playerKill) status.Death(session, this);
            session.EnemyDied(this, spec, playerKill);
            bool playDeath = spec.death;
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            playDeath &= BattleFrameTrace.Mode != "noDeathFx";
#endif
            if (!playDeath)
            {
                session.DropLoot(this, spec, dropHeart, dropMagnet);
                session.Retire(this, spec);
                return;
            }
            lootPending = true;
            splashPending = true;
            Play(spec.death);
        }

        internal void CapturePendingLoot(System.Collections.Generic.List<FloatingBattlePickup.Snapshot> drops)
        {
            if (!lootPending) return;
            var at = session.GroundBelow(transform.position);
            if (DropXp > 0) drops.Add(new FloatingBattlePickup.Snapshot
            {
                position = at + Vector3.up * .24f, xp = DropXp
            });
            if (dropHeart) drops.Add(new FloatingBattlePickup.Snapshot { position = at + Vector3.up * .25f });
            if (dropMagnet) drops.Add(new FloatingBattlePickup.Snapshot { position = at + Vector3.up * .55f, magnet = true });
        }

        void UpdateDeath()
        {
            float dt = session.EffectDeltaTime;
            if (dt <= 0f) return;
            // Loot and retirement stay on the original clock.
            clipAge += dt;
            if (splashPending)
            {
                poseElapsed += dt;
                float poseTime = Mathf.Min(EnemyRupture.PoseTime(clipAge, compressionDuration), clip.length);
                // Never skip the visibility transition, even at reduced pose update rates.
                SamplePose(poseTime, poseTime >= motion.BurstTime);
            }
            if (splashPending && !body.enabled)
            {
                splashPending = false;
                if (killedByPlayer) session.Sounds.PlayAt(SfxId.InkSplash, transform.position);
                EnemyInkSplash.Spawn(transform, Vector3.Scale(inkSize, visual.transform.lossyScale),
                    session.inkSplashMaterial, session, body: body);
            }
            if (lootPending && clipAge >= clip.length * LootDropPhase)
            {
                lootPending = false;
                session.DropLoot(this, spec, dropHeart, dropMagnet);
            }
            if (clipAge >= clip.length) session.Retire(this, spec);
        }
    }
}
