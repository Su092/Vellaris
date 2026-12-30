using System.Collections.Generic;
using S.Battle;
using S.Core;
using S.Core.Balance;
using S.Infrastructure.PhysicsQuery;
using UnityEngine;

namespace S.AppServices.Enemies
{
    internal sealed class EnemyStatusController
    {
        public float BurnEnd { get; private set; }
        public int PlagueLayers { get; private set; }
        public Dictionary<Part, int> PlagueSources { get; private set; }
        public float FrozenUntil { get; private set; }
        public float SlowUntil { get; private set; }
        float burnNext, burnDamage, burnBurst, burnRadius;
        float plagueEnd, plagueNext, plagueDamage, spreadRadius, spreadRatio, plagueLife;
        float frostEnd, frostSlowEnd;
        int frostLayers, icicles;
        Shot fire, poison, ice;
        bool burnTicking, poisonTicking, thawPending;
        float pullUntil, pulseUntil, pulseSpeed;
        Vector3 pullVelocity, pullPoint;

        [System.Serializable]
        internal struct Snapshot
        {
            public float burn, burnNext, burnDamage, burnBurst, burnRadius;
            public float plague, plagueNext, plagueDamage, spreadRadius, spreadRatio, plagueLife;
            public float frost, frozen, slow, icePower, iceSpeed, iceLife, iceArea, iceFreeze;
            public Part burnSource, plagueSource, iceSource;
            public int frostLayers, iceCount;
            public bool frostSuppressed;
            public Part[] sources;
            public int[] layers;
        }

        internal Snapshot Capture()
        {
            float now = Time.time;
            var saved = new Snapshot
            {
                burn = BurnEnd - now, burnNext = burnNext - now, burnDamage = burnDamage, burnSource = fire.SourceFrame,
                burnBurst = burnBurst, burnRadius = burnRadius,
                plague = plagueEnd - now, plagueNext = plagueNext - now, plagueDamage = plagueDamage,
                plagueSource = poison.SourceFrame, spreadRatio = spreadRatio, spreadRadius = spreadRadius, plagueLife = plagueLife,
                frost = frostEnd - now, frostSuppressed = frostSlowEnd < frostEnd, frostLayers = frostLayers, frozen = FrozenUntil - now, slow = SlowUntil - now,
                iceSource = ice.SourceFrame, iceCount = icicles, iceSpeed = ice.Speed, icePower = ice.Damage,
                iceLife = ice.Life, iceArea = ice.Area, iceFreeze = ice.Freeze
            };
            if (saved.plague > 0 && PlagueSources != null)
            {
                saved.sources = new Part[PlagueSources.Count];
                saved.layers = new int[PlagueSources.Count];
                PlagueSources.Keys.CopyTo(saved.sources, 0);
                PlagueSources.Values.CopyTo(saved.layers, 0);
            }
            return saved;
        }

        internal void Restore(Snapshot saved)
        {
            Reset();
            float now = Time.time;
            if (saved.burn > 0)
            {
                BurnEnd = now + saved.burn;
                burnNext = now + saved.burnNext;
                burnDamage = saved.burnDamage;
                fire.SourceFrame = saved.burnSource;
                burnBurst = saved.burnBurst;
                burnRadius = saved.burnRadius;
            }
            // Pre-library saves used a fraction of maximum HP. Discard that transient effect.
            if (saved.plague > 0 && saved.plagueDamage > 0f && saved.sources != null && saved.layers != null)
            {
                plagueEnd = now + saved.plague;
                plagueNext = now + saved.plagueNext;
                plagueDamage = saved.plagueDamage;
                poison.SourceFrame = saved.plagueSource;
                spreadRadius = saved.spreadRadius;
                spreadRatio = saved.spreadRatio;
                plagueLife = saved.plagueLife;
                PlagueSources ??= new Dictionary<Part, int>();
                // Rescale old saves proportionally, including damage credit for each weapon.
                int size = Mathf.Min(saved.sources.Length, saved.layers.Length);
                int total = 0;
                for (int i = 0; i < size; i++) total += saved.layers[i];
                int limit = Mathf.Min(total, GameDataCatalog.Current.PlagueStatus.MaxStacks);
                if (total > limit) plagueDamage *= (float)limit / total;
                int seen = 0;
                for (int i = 0; i < size; i++)
                {
                    seen += saved.layers[i];
                    int cumulative = Mathf.RoundToInt((float)seen * limit / Mathf.Max(1, total));
                    if (cumulative > PlagueLayers) PlagueSources[saved.sources[i]] = cumulative - PlagueLayers;
                    PlagueLayers = cumulative;
                }
            }
            frostEnd = now + saved.frost;
            frostSlowEnd = saved.frostSuppressed ? 0 : frostEnd;
            frostLayers = saved.frostLayers;
            FrozenUntil = now + saved.frozen;
            SlowUntil = now + saved.slow;
            thawPending = saved.frozen > 0f;
            icicles = saved.iceCount;
            if (thawPending && icicles > 0)
            {
                ice = BattleSession.Fragment(saved.iceSource, saved.icePower, saved.iceSpeed, saved.iceLife, saved.iceArea);
                ice.Freeze = saved.iceFreeze;
                ice.Pierce = int.MaxValue;
            }
        }

        public bool IsFrozen => Time.time < FrozenUntil;
        public float MoveSpeedScale
        {
            get
            {
                var db = GameDataCatalog.Current;
                float speed = Time.time < SlowUntil ? db.BellSlowStatus.MoveSpeedScale : 1f;
                return frostLayers > 0 && Time.time < frostSlowEnd ? Mathf.Min(speed, db.FreezeStatus.MoveSpeedScale) : speed;
            }
        }

        public Vector3 ActivePullVelocity => Time.time < pullUntil ? pullVelocity : Vector3.zero;
        public Vector3 PullVelocity(Vector3 motorPos)
        {
            if (Time.time >= pulseUntil) return ActivePullVelocity;
            var delta = Vector3.ProjectOnPlane(pullPoint - motorPos, Vector3.up);
            return Vector3.ClampMagnitude(delta / Time.fixedDeltaTime, pulseSpeed);
        }

        public void Reset()
        {
            BurnEnd = burnNext = burnDamage = burnBurst = burnRadius = 0f;
            plagueEnd = plagueNext = plagueDamage = frostSlowEnd = frostEnd = FrozenUntil = SlowUntil = pullUntil = pulseUntil = 0f;
            PlagueLayers = frostLayers = icicles = 0;
            PlagueSources?.Clear();
            pullVelocity = Vector3.zero;
            burnTicking = poisonTicking = thawPending = false;
            fire = poison = ice = default;
        }

        internal void ClearDisplacement()
        {
            pullUntil = pulseUntil = SlowUntil = frostSlowEnd = 0f;
            pullVelocity = Vector3.zero;
        }

        public void PullToward(Vector3 motorPos, Vector3 point, float speed)
        {
            Vector3 delta = Vector3.ProjectOnPlane(point - motorPos, Vector3.up);
            pullVelocity = Vector3.ClampMagnitude(delta / Time.fixedDeltaTime, speed);
            pullUntil = Time.time + Time.fixedDeltaTime;
        }

        public void PullPulse(Vector3 point, float speed, float time)
        {
            if (Time.time < pulseUntil) return;
            pullPoint = point;
            pulseSpeed = speed;
            pulseUntil = Time.time + time;
        }

        public void SlowFor(float seconds) => SlowUntil = Mathf.Max(SlowUntil, Time.time + seconds);

        void AddPoison(Shot shot, int count, float perLayer, float life, float radius, float share)
        {
            float now = Time.time;
            ref readonly var cfg = ref GameDataCatalog.Current.PlagueStatus;
            PlagueSources ??= new Dictionary<Part, int>(4);
            if (now >= plagueEnd)
            {
                plagueDamage = PlagueLayers = 0;
                PlagueSources.Clear();
                plagueNext = now + cfg.TickInterval;
            }
            count = Mathf.Min(count, cfg.MaxStacks - PlagueLayers);
            if (count <= 0)
            {
                // A capped stack may refresh, but must not change the damage owner or spread.
                plagueEnd = Mathf.Max(plagueEnd, now + life);
                return;
            }
            PlagueSources.TryGetValue(shot.SourceFrame, out int layers);
            PlagueSources[shot.SourceFrame] = layers + count;
            PlagueLayers += count;
            plagueDamage += perLayer * count;
            plagueEnd = Mathf.Max(plagueEnd, now + life);
            plagueLife = life;
            spreadRatio = share;
            spreadRadius = radius;
            poison = shot;
        }

        public void Apply(BattleSession session, BattleEnemy owner, Bounds bodyBounds, in Shot shot, float hitDamage)
        {
            float now = Time.time;
            var catalog = GameDataCatalog.Current;
            var fx = shot.Effects;
            if (shot.Burn > 0f)
            {
                ref readonly var cfg = ref catalog.BurnStatus;
                if (now >= BurnEnd)
                {
                    burnNext = now + cfg.TickInterval;
                    session.ModifierArt.StatusDabs(bodyBounds, false, 0);
                }
                float tick = shot.Burn * hitDamage * (1f + (fx?.BurnBonus ?? 0f));
                if (now >= BurnEnd || tick >= burnDamage)
                {
                    fire = shot;
                    burnDamage = tick;
                    burnBurst = fx?.BurnBlast > 0f ? shot.FromBase(fx.BurnBlast) : 0f;
                    burnRadius = (fx?.BurnRadius ?? 0f) * shot.Area;
                    BurnEnd = now + cfg.BaseDuration * shot.Duration;
                }
            }
            if (shot.Plague > 0f)
            {
                AddPoison(shot, 1, shot.BaseDamage * shot.Plague, catalog.PlagueStatus.BaseDuration * shot.Duration,
                    (fx?.PoisonRadius ?? 0f) * shot.Area, fx?.PoisonShare ?? 0f);
                if (PlagueLayers == 1) session.ModifierArt.StatusDabs(bodyBounds, true, PlagueLayers);
            }
            if (shot.Freeze <= 0f) return;
            ref readonly var frost = ref catalog.FreezeStatus;
            if (now >= frostEnd) frostLayers = 0;
            frostEnd = now + frost.BaseDuration * shot.Duration;
            frostSlowEnd = owner.Armored ? 0f : frostEnd;
            if (++frostLayers < frost.MaxStacks) return;
            frostLayers = 0;
            // Further sets of five still deal damage. Keep the scheduled thaw and icicles.
            if (!thawPending && !owner.Armored)
            {
                FrozenUntil = now + frost.ControlDuration * shot.Duration * owner.ControlScale;
                thawPending = true;
                icicles = fx?.IceCount ?? 0;
                if (icicles > 0)
                {
                    ice = BattleSession.Fragment(shot.SourceFrame, shot.FromBase(fx.IceRatio), fx.IceSpeed,
                        fx.IceLife * shot.Duration, shot.Area);
                    ice.SummonerId = shot.SummonerId;
                    ice.Pierce = int.MaxValue;
                    ice.Freeze = shot.Freeze;
                }
                session.ModifierArt.IceChips(bodyBounds);
                owner.ClearDesiredVelocity();
            }
            owner.Hit(hitDamage * shot.Freeze, Vector3.zero, shot.SourceFrame, DamageKind.Freeze, shot.SummonerId);
        }

        public void Death(BattleSession session, BattleEnemy owner)
        {
            float now = Time.time;
            Vector3 point = owner.Aim;
            if (PlagueLayers > 0 && (now < plagueEnd || poisonTicking))
            {
                int count = Mathf.FloorToInt(PlagueLayers * spreadRatio);
                if (count > 0)
                {
                    using var scope = PhysicsQueryService.OverlapSphere(point, spreadRadius, 1 << BattleSession.EnemyLayer);
                    for (int i = 0; i < scope.Count; i++)
                    {
                        if (!scope.Buffer[i].TryGetComponent<BattleEnemy>(out var other) || other == owner || other.IsDead) continue;
                        other.Status.AddPoison(poison, count, plagueDamage / PlagueLayers, plagueLife, spreadRadius, spreadRatio);
                        session.ModifierArt.StatusDabs(scope.Buffer[i].bounds, true, count);
                    }
                }
            }
            if (burnBurst > 0f && (now < BurnEnd || burnTicking))
                session.Combat.Explode(fire, point, burnRadius, burnBurst);
        }

        public Vector4 Tick(BattleSession session, BattleEnemy owner, Bounds bodyBounds, Vector4 previousStatusInk)
        {
            float now = Time.time;
            var catalog = GameDataCatalog.Current;
            if (thawPending && !IsFrozen)
            {
                thawPending = false;
                session.ModifierArt.IceChips(bodyBounds);
                if (icicles > 0) session.LaunchRing(ice, owner.Aim, icicles, false);
                icicles = 0;
            }
            while (!owner.IsDead && BurnEnd > 0f && burnNext <= BurnEnd + .0001f && now >= burnNext)
            {
                burnNext += catalog.BurnStatus.TickInterval;
                session.ModifierArt.StatusDabs(bodyBounds, false, 0);
                burnTicking = true;
                if (owner.Hit(burnDamage, Vector3.zero, fire.SourceFrame, DamageKind.Burn, fire.SummonerId) && owner.IsDead)
                    session.Combat.OnKill(fire, owner.Aim, Vector3.forward);
                burnTicking = false;
            }
            while (!owner.IsDead && plagueEnd > 0f && plagueNext <= plagueEnd + .0001f && now >= plagueNext)
            {
                plagueNext += catalog.PlagueStatus.TickInterval;
                session.ModifierArt.StatusDabs(bodyBounds, true, PlagueLayers);
                poisonTicking = true;
                if (owner.Hit(plagueDamage, Vector3.zero, poison.SourceFrame, DamageKind.Plague, poison.SummonerId) && owner.IsDead)
                    session.Combat.OnKill(poison, owner.Aim, Vector3.forward);
                poisonTicking = false;
            }
            if (now >= plagueEnd && PlagueLayers > 0)
            {
                PlagueLayers = 0;
                PlagueSources.Clear();
            }
            return new Vector4(
                now < BurnEnd ? 1f : 0f,
                now < plagueEnd ? Mathf.Min(1f, .35f + .12f * PlagueLayers) : 0f,
                now < frostEnd ? frostLayers / (float)catalog.FreezeStatus.MaxStacks : 0f,
                IsFrozen ? 1f : 0f);
        }
    }
}
