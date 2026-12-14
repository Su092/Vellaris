using System.Collections.Generic;
using S.Battle;
using S.Core;
using S.Core.Balance;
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

        float burnNext, burnDamage, plagueEnd, plagueNext, plagueRatio, frostEnd;
        Part burnSource;
        int frostLayers;
        float pullUntil;
        Vector3 pullVelocity;

        public bool IsFrozen => Time.time < FrozenUntil;
        public bool IsSlowed => Time.time < SlowUntil;

        public float MoveSpeedScale
        {
            get
            {
                if (!IsSlowed) return 1f;
                float scale = GameDataCatalog.Current.BellSlowStatus.MoveSpeedScale;
                return scale > 0f ? scale : .5f;
            }
        }

        public Vector3 ActivePullVelocity => Time.time < pullUntil ? pullVelocity : Vector3.zero;

        public void Reset()
        {
            BurnEnd = burnNext = burnDamage = plagueEnd = plagueNext = plagueRatio = frostEnd = FrozenUntil = SlowUntil = pullUntil = 0f;
            PlagueLayers = frostLayers = 0;
            PlagueSources?.Clear();
            pullVelocity = Vector3.zero;
        }

        public void PullToward(Vector3 motorPos, Vector3 point, float speed)
        {
            Vector3 delta = Vector3.ProjectOnPlane(point - motorPos, Vector3.up);
            pullVelocity = Vector3.ClampMagnitude(delta / Time.fixedDeltaTime, speed);
            pullUntil = Time.time + Time.fixedDeltaTime;
        }

        public void SlowFor(float seconds) => SlowUntil = Mathf.Max(SlowUntil, Time.time + seconds);

        public void Apply(BattleSession session, BattleEnemy owner, Bounds bodyBounds, in Shot shot, float hitDamage)
        {
            float now = Time.time;
            var catalog = GameDataCatalog.Current;

            if (shot.Burn > 0f)
            {
                ref readonly var burnCfg = ref catalog.BurnStatus;
                float tick = burnCfg.TickInterval > 0f ? burnCfg.TickInterval : .5f;
                float baseDur = burnCfg.BaseDuration > 0f ? burnCfg.BaseDuration : 3f;
                if (now >= BurnEnd)
                {
                    burnNext = now + tick;
                    session.ModifierArt.StatusDabs(bodyBounds, false, 0);
                }
                burnSource = shot.SourceFrame;
                burnDamage = shot.Burn * hitDamage;
                BurnEnd = now + baseDur * shot.Duration;
            }

            if (shot.Plague > 0f)
            {
                ref readonly var plagueCfg = ref catalog.PlagueStatus;
                float tick = plagueCfg.TickInterval > 0f ? plagueCfg.TickInterval : 1f;
                float baseDur = plagueCfg.BaseDuration > 0f ? plagueCfg.BaseDuration : 6f;
                PlagueSources ??= new Dictionary<Part, int>(4);
                if (now >= plagueEnd)
                {
                    PlagueLayers = 0;
                    PlagueSources.Clear();
                    plagueNext = now + tick;
                }
                PlagueSources.TryGetValue(shot.SourceFrame, out int layers);
                PlagueSources[shot.SourceFrame] = layers + 1;
                PlagueLayers++;
                if (PlagueLayers == 1) session.ModifierArt.StatusDabs(bodyBounds, true, PlagueLayers);
                plagueRatio = shot.Plague;
                plagueEnd = now + baseDur * shot.Duration;
            }

            if (shot.Freeze > 0f)
            {
                ref readonly var freezeCfg = ref catalog.FreezeStatus;
                float baseDur = freezeCfg.BaseDuration > 0f ? freezeCfg.BaseDuration : 5f;
                int maxStacks = freezeCfg.MaxStacks > 0 ? freezeCfg.MaxStacks : 10;
                float stunDur = freezeCfg.ControlDuration > 0f ? freezeCfg.ControlDuration : 2.5f;

                if (now >= frostEnd) frostLayers = 0;
                frostEnd = now + baseDur * shot.Duration;
                if (++frostLayers >= maxStacks)
                {
                    frostLayers = 0;
                    FrozenUntil = now + stunDur * shot.Duration;
                    session.ModifierArt.IceChips(bodyBounds);
                    owner.ClearDesiredVelocity();
                    owner.Hit(hitDamage * shot.Freeze, Vector3.zero, shot.SourceFrame);
                }
            }
        }

        public Vector4 Tick(BattleSession session, BattleEnemy owner, Bounds bodyBounds, Vector4 previousStatusInk)
        {
            float now = Time.time;
            bool frozen = now < FrozenUntil;
            if (previousStatusInk.w > 0f && !frozen) session.ModifierArt.IceChips(bodyBounds);

            var catalog = GameDataCatalog.Current;
            int freezeCap = catalog.FreezeStatus.MaxStacks > 0 ? catalog.FreezeStatus.MaxStacks : 10;
            Vector4 ink = new Vector4(
                now < BurnEnd ? 1f : 0f,
                now < plagueEnd ? Mathf.Min(1f, .35f + .12f * PlagueLayers) : 0f,
                now < frostEnd ? frostLayers / (float)freezeCap : 0f,
                frozen ? 1f : 0f);

            float burnInterval = catalog.BurnStatus.TickInterval > 0f ? catalog.BurnStatus.TickInterval : .5f;
            while (!owner.IsDead && BurnEnd > 0f && burnNext <= BurnEnd && now >= burnNext)
            {
                burnNext += burnInterval;
                session.ModifierArt.StatusDabs(bodyBounds, false, 0);
                owner.Hit(burnDamage, Vector3.zero, burnSource);
            }

            float plagueInterval = catalog.PlagueStatus.TickInterval > 0f ? catalog.PlagueStatus.TickInterval : 1f;
            while (!owner.IsDead && plagueEnd > 0f && plagueNext <= plagueEnd && now >= plagueNext)
            {
                plagueNext += plagueInterval;
                session.ModifierArt.StatusDabs(bodyBounds, true, PlagueLayers);
                owner.Hit(owner.MaxHp * plagueRatio * PlagueLayers, Vector3.zero, plagueTick: true);
            }
            return ink;
        }
    }
}
