using System;
using S.Core.Balance;

namespace S.Core.Spawning
{
    internal sealed class WaveTimeline
    {
        readonly SpawnRules rules;
        readonly bool trial;
        readonly int stageIndex;
        readonly float bossScale;
        readonly IGameDataCatalog catalog;
        readonly SpawnRuleRow map;
        internal readonly AdventureStage Stage;
        internal readonly ChallengeWaves Challenge;
        Snapshot state;

        [Serializable]
        internal struct Snapshot
        {
            public float elapsed, waveLeft, nextElite, repeatAt;
            public int eliteKills;
            public bool bossIssued, repeat;
            public int version, eliteCursor, placedElites, rewardsLeft, halfWater, waterCarry;
            public float clockOffset, progress, queued, released, budget, eliteDelay, relief;
        }

        internal Snapshot Capture() => state;
        internal void Restore(Snapshot saved)
        {
            state = saved;
            if (state.version > 0) return;
            // Old saves used a map-local clock. Do not replay expired events.
            state.version = 1;
            state.progress = state.bossIssued || state.repeat ? 1 : Math.Clamp(Elapsed / map.RampSeconds, 0, 1);
            state.clockOffset = state.progress * Stage.Seconds - Elapsed;
            state.released = Math.Max(0, state.progress * 3500 - EliteContribution);
            state.eliteCursor = Math.Min(Stage.Elites.Length, Math.Max(state.eliteKills,
                (int)Math.Round((state.nextElite - rules.firstElite) / Math.Max(1, rules.eliteInterval))));
            while (EliteDue) state.eliteCursor++;
            state.placedElites = state.eliteCursor;
        }

        public float Elapsed => state.elapsed;
        public int EliteKills => state.eliteKills;
        public float Progress => state.progress;
        public float Pressure => (stageIndex + Progress) / MapRoute.Length;
        internal bool BossPhase => state.bossIssued;
        internal float Budget => state.budget;
        // Allow queued leaders to overlap before the remaining 35s windows run out.
        internal int EliteLimit => Challenge != null ? 2 : Progress >= .92f || (1 - Progress) * Stage.Seconds * .8f <=
            35 * (Stage.Elites.Length - state.placedElites) ? Stage.Elites.Length : stageIndex < 2 ? 1 : 2;
        internal bool EliteReady => !BossPhase && state.eliteDelay <= 0 && Challenge?.Resting != true;
        bool EliteDue => Challenge != null ? Challenge.EliteDue(state.eliteCursor, Progress) :
            state.eliteCursor < Stage.Elites.Length && Progress * 100 >= Stage.Elites[state.eliteCursor];
        float EliteContribution => 500f * Math.Min(EliteKills, Stage.Elites.Length) / Stage.Elites.Length;
        float WavePressure => trial ? 1 : Pressure;

        public int Cap => BossPhase ? Stage.BossCap :
            BlendCount(rules.startCap, rules.endCap) + (Challenge?.Current.CapBonus ?? 0);
        internal int[] PackWeights => BossPhase || Challenge == null ? Stage.Weights : Challenge.Current.Weights;
        internal int RangedCap => (int)Math.Floor(Stage.Ranged * (Challenge == null ? Cap : Math.Min(Cap, rules.endCap)));
        public int WaveSize => BossPhase ? Stage.BossBatch : BlendCount(rules.startCount, rules.endCount);
        public float Interval => BossPhase ? Stage.BossInterval : Math.Max(.8f,
            (rules.startInterval + (rules.endInterval - rules.startInterval) * WavePressure) *
            (Challenge?.Current.Interval ?? (trial ? 1 : catalog.Adventure.Phase(Progress).interval)));

        public WaveTimeline(SpawnRules rules, bool trial, int stage, bool challenge = false)
        {
            if (stage < 1 || stage > MapRoute.Length) throw new ArgumentOutOfRangeException(nameof(stage));
            stageIndex = stage - 1;
            this.rules = rules;
            catalog = GameDataCatalog.Current;
            map = catalog.GetSpawnRule(rules.MapId);
            Stage = catalog.Adventure[stage];
            bossScale = (float)Math.Pow(map.BossStageHpMul, stageIndex);
            this.trial = trial;
            if (challenge)
            {
                if (trial || stage != MapRoute.Length) throw new ArgumentException(nameof(challenge));
                Challenge = new ChallengeWaves();
                Challenge.Update(0, Stage.Seconds);
            }
            state.version = 1;
        }

        public void RecordElite()
        {
            if (!BossPhase && !state.repeat) state.eliteKills++;
        }
        internal void RecordKill(float normalizedWeight)
        {
            if (Challenge == null && !BossPhase && !state.repeat && normalizedWeight > 0)
                state.queued += normalizedWeight * 3000f / Stage.Kills;
        }
        internal void ElitePlaced()
        {
            state.placedElites++;
            state.eliteDelay = 35;
            state.relief = 6;
        }
        internal void Spend(int cost) => state.budget = Math.Max(0, state.budget - cost);

        internal int SettleWater(int amount)
        {
            state.waterCarry += amount;
            int paid = state.waterCarry / Stage.WaterDivisor;
            state.waterCarry %= Stage.WaterDivisor;
            return paid;
        }

        // Reserve both drops at death. Delayed loot and saves reuse the same XP.
        internal void LimitLoot(ref int water, ref int xp)
        {
            if (state.rewardsLeft <= 0) { water = xp = 0; return; }
            state.rewardsLeft--;
            state.halfWater += water;
            water = state.halfWater / 2;
            state.halfWater %= 2;
            xp /= 2;
        }
        public void StartNextRound()
        {
            state.repeat = true;
            state.bossIssued = false;
            state.repeatAt = Elapsed + rules.RepeatSeconds;
        }

        public float SpawnHealth(bool boss, bool elite, bool bomber, string modelName = null)
        {
            var role = bomber ? EnemyArchetypeRole.Bomber : EnemyArchetypeRole.Melee;
            ref readonly var enemy = ref catalog.GetEnemyStats(modelName, role, elite, boss);
            float growth = boss || elite ? map.HpThreatBonus : map.NormalHpThreatBonus;
            return enemy.BaseHp * (1 + growth * Pressure) * (trial ? map.TrialHpMul : 1) * (boss ? bossScale : 1);
        }

        int BlendCount(int a, int b) => Math.Max(1, (int)Math.Round(a + (b - a) * WavePressure));

        public void Tick(float dt, int regularAlive, out int regular, out int elites, out bool boss)
        {
            regular = elites = 0;
            boss = false;
            if (dt <= 0) return;
            state.elapsed += dt;
            state.waveLeft -= dt;
            state.eliteDelay = Math.Max(0, state.eliteDelay - dt);
            state.relief = Math.Max(0, state.relief - dt);
            if (Challenge != null && !BossPhase)
            {
                state.progress = Math.Min(1, Elapsed / Stage.Seconds);
                Challenge.Update(Progress, Stage.Seconds);
                while (EliteDue) { state.eliteCursor++; elites++; }
                // Let crowded arenas drain ahead of the break. Clear credit too,
                // or a single kill can immediately refill the whole pack.
                if (Progress < 1 && (Challenge.Resting || Challenge.UntilChange <= 8 && regularAlive > Cap / 2))
                {
                    state.budget = state.waveLeft = 0;
                    return;
                }
            }
            else if (!BossPhase && !state.repeat)
            {
                float released = Math.Min(state.queued, 60 * dt);
                state.queued -= released;
                state.released += released;
                float clock = Elapsed + state.clockOffset;
                float t = clock / Stage.Seconds;
                float raw = .65f * t + (state.released + EliteContribution) / 10000;
                float floor = .65f + (t - 1) * 1.4f;
                float ceiling = clock / (.8f * Stage.Seconds);
                state.progress = clock >= Stage.Seconds * 1.25f ? 1 :
                    Math.Clamp(Math.Min(ceiling, Math.Max(raw, floor)), 0, 1);
                while (EliteDue) { state.eliteCursor++; elites++; }
            }

            if (!BossPhase && (state.repeat ? Elapsed >= state.repeatAt : Progress >= 1 || rules.bossAt <= 0))
            {
                state.progress = 1;
                state.bossIssued = boss = true;
                state.budget = state.queued = 0;
                state.waveLeft = Challenge == null ? Stage.BossInterval : 3 * Stage.BossInterval;
                state.rewardsLeft = (int)(60 / Stage.BossInterval) * Stage.BossBatch;
                elites = 0;
                return;
            }

            if (!BossPhase && regularAlive < Cap)
            {
                float rate = trial ? catalog.Adventure[MapRoute.Length].BudgetEnd :
                    Stage.BudgetStart + (Stage.BudgetEnd - Stage.BudgetStart) * Progress;
                float multiplier = Challenge?.Rate ?? (trial ? 1 : catalog.Adventure.Phase(Progress).budget);
                state.budget = Math.Min(Stage.Bank, state.budget + dt * rate * multiplier * (state.relief > 0 ? .7f : 1));
            }
            if (state.waveLeft > 0 || rules.endCount <= 0) return;
            state.waveLeft = Interval;
            int count = BossPhase ? Stage.BossBatch : Math.Min(trial ? rules.endCount : Stage.Batch, (int)(Budget / 7));
            regular = Math.Min(count, Math.Max(0, Cap - regularAlive));
        }
    }
}
