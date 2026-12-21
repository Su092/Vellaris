using System;
using S.Core.Balance;

namespace S.Core.Spawning
{
    internal sealed class WaveTimeline
    {
        readonly SpawnRules rules;
        readonly bool trial;
        readonly IGameDataCatalog catalog;
        readonly SpawnRuleRow map;
        float waveLeft, nextElite;
        bool bossIssued, repeat;
        float repeatAt;
        public int EliteKills { get; private set; }
        public float BossRemaining => bossIssued ? 0f : Math.Max(0f, (repeat ? repeatAt : rules.bossAt) - Elapsed);
        [Serializable]
        internal struct Snapshot
        {
            public float elapsed, waveLeft, nextElite, repeatAt;
            public int eliteKills;
            public bool bossIssued, repeat;
        }

        internal Snapshot Capture() => new Snapshot
        {
            elapsed = Elapsed, waveLeft = waveLeft, nextElite = nextElite, repeatAt = repeatAt,
            eliteKills = EliteKills, bossIssued = bossIssued, repeat = repeat
        };

        internal void Restore(Snapshot state)
        {
            Elapsed = state.elapsed;
            waveLeft = state.waveLeft;
            nextElite = state.nextElite;
            repeatAt = state.repeatAt;
            EliteKills = state.eliteKills;
            bossIssued = state.bossIssued;
            repeat = state.repeat;
        }

        public void RecordElite()
        {
            if (!bossIssued && !repeat) EliteKills++;
        }

        public void StartNextRound()
        {
            repeat = true;
            bossIssued = false;
            repeatAt = Elapsed + rules.RepeatSeconds;
        }

        public float Elapsed { get; private set; }
        public float Pressure => Math.Min(1f, Elapsed / Math.Max(1f, rules.rampSeconds));
        float WavePressure => trial ? 1f : Pressure;

        float EliteInterval
        {
            get
            {
                float trialMul = trial ? map.TrialEliteIntervalMul : 1f;
                return Math.Max(1f, rules.eliteInterval * trialMul);
            }
        }

        public int Cap => BlendCount(rules.startCap, rules.endCap);
        public int WaveSize => BlendCount(rules.startCount, rules.endCount);
        public float Interval => Math.Max(.1f, rules.startInterval + (rules.endInterval - rules.startInterval) * WavePressure);

        public WaveTimeline(SpawnRules rules, bool trial = false)
        {
            this.rules = rules;
            catalog = GameDataCatalog.Current;
            map = catalog.GetSpawnRule(rules.MapId);
            this.trial = trial;
            nextElite = trial ? Math.Min(rules.firstElite, EliteInterval) : rules.firstElite;
        }

        public float SpawnHealth(bool boss, bool elite, bool bomber, string modelName = null)
        {
            var role = bomber ? EnemyArchetypeRole.Bomber : EnemyArchetypeRole.Melee;
            ref readonly var enemy = ref catalog.GetEnemyStats(modelName, role, elite, boss);
            float trialMul = trial ? map.TrialHpMul : 1f;
            return enemy.BaseHp * (1f + map.HpThreatBonus * Pressure) * trialMul;
        }

        int BlendCount(int a, int b) => Math.Max(1, (int)Math.Round(a + (b - a) * WavePressure));

        public void Tick(float dt, int regularAlive, out int regular, out int elites, out bool boss)
        {
            regular = elites = 0;
            boss = false;
            if (dt <= 0f) return;
            Elapsed += dt;
            while (!repeat && !bossIssued && nextElite < rules.bossAt && nextElite <= Elapsed)
            {
                elites++;
                nextElite += EliteInterval;
            }
            if (!bossIssued && (BossRemaining <= 0f ||
                (!repeat && rules.EliteTarget > 0 && EliteKills >= rules.EliteTarget)))
            {
                boss = bossIssued = true;
                elites = 0; // A long frame may have crossed an elite time and the finale together.
            }
            waveLeft -= dt;
            if (waveLeft > 0f) return;
            regular = Math.Min(WaveSize, Math.Max(0, Cap - regularAlive));
            waveLeft = Interval;
        }
    }
}
