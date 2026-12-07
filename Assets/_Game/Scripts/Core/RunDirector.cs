using System;

namespace S.Core
{
    [Serializable]
    public sealed class SpawnRules
    {
        public int startCount = 2, endCount = 7;
        public int startCap = 14, endCap = 72;
        public float startInterval = 2.4f, endInterval = 1.0f;
        public float rampSeconds = 480f, firstElite = 240f, eliteInterval = 90f, bossAt = 480f;
        public const float MinimumSpawnRadius = 20f;
        public float nearRadius = MinimumSpawnRadius, farRadius = 21f;
    }

    public sealed class RunDirector
    {
        readonly SpawnRules rules;
        readonly bool trial;
        float waveLeft, nextElite;
        bool bossIssued;
        public float Elapsed { get; private set; }
        public float Pressure => Math.Min(1f, Elapsed / Math.Max(1f, rules.rampSeconds));
        float WavePressure => trial ? 1f : Pressure;
        float EliteInterval => Math.Max(1f, rules.eliteInterval * (trial ? .5f : 1f));
        public int Cap => BlendCount(rules.startCap, rules.endCap);
        public int WaveSize => BlendCount(rules.startCount, rules.endCount);
        public float Interval => Math.Max(.1f, rules.startInterval + (rules.endInterval - rules.startInterval) * WavePressure);
        public float SpawnHealth(bool boss, bool elite, bool bomber)
        {
            float baseHealth = boss ? 1250f : elite ? 145f : bomber ? 64f : 84f;
            return baseHealth * (1f + .8f * Pressure) * (trial ? 2f : 1f);
        }

        public RunDirector(SpawnRules rules, bool trial = false)
        {
            this.rules = rules;
            this.trial = trial;
            nextElite = trial ? Math.Min(rules.firstElite, EliteInterval) : rules.firstElite;
        }
        int BlendCount(int a, int b) => Math.Max(1, (int)Math.Round(a + (b - a) * WavePressure));
        public void Tick(float dt, int regularAlive, out int regular, out int elites, out bool boss)
        {
            regular = elites = 0;
            boss = false;
            if (dt <= 0) return;
            Elapsed += dt;
            while (nextElite < rules.bossAt && nextElite <= Elapsed)
            {
                elites++;
                nextElite += EliteInterval;
            }
            if (!bossIssued && Elapsed >= rules.bossAt) boss = bossIssued = true;
            waveLeft -= dt;
            if (waveLeft > 0) return;
            regular = Math.Min(WaveSize, Math.Max(0, Cap - regularAlive));
            waveLeft = Interval;
        }
    }
}
