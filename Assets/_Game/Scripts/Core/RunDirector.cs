using System;
using S.Core.Spawning;
using S.Core.Balance;

namespace S.Core
{
    [Serializable]
    public sealed class SpawnRules
    {
        public const string DefaultMapId = "Map01";
        [NonSerialized] public string MapId = DefaultMapId;

        public void Apply(in SpawnRuleRow row)
        {
            MapId = row.MapId;
            EliteTarget = row.BossEliteKills;
            BossLimit = row.BossMaxCount;
            RepeatSeconds = row.BossRepeatSeconds;
            startCount = row.StartCount;
            endCount = row.EndCount;
            startCap = row.StartCap;
            endCap = row.EndCap;
            startInterval = row.StartInterval;
            endInterval = row.EndInterval;
            rampSeconds = row.RampSeconds;
            firstElite = row.FirstElite;
            eliteInterval = row.EliteInterval;
            bossAt = row.BossAt;
            nearRadius = row.NearRadius;
            farRadius = row.FarRadius;
        }

        [NonSerialized] public int EliteTarget, BossLimit = 1;
        [NonSerialized] public float RepeatSeconds;
        public int startCount = 2, endCount = 7;
        public int startCap = 14, endCap = 72;
        public float startInterval = 2.4f, endInterval = 1.0f;
        public float rampSeconds = 480f, firstElite = 240f, eliteInterval = 90f, bossAt = 480f;
        public const float MinimumSpawnRadius = 20f;
        public float nearRadius = MinimumSpawnRadius, farRadius = 21f;
    }

    public sealed class RunDirector
    {
        readonly WaveTimeline timeline;

        internal WaveTimeline.Snapshot Capture() => timeline.Capture();
        internal void Restore(WaveTimeline.Snapshot state) => timeline.Restore(state);

        public int EliteKills => timeline.EliteKills;
        internal WaveTimeline Timeline => timeline;
        public float Progress => timeline.Progress;
        public bool BossPhase => timeline.BossPhase;
        public void RecordElite() => timeline.RecordElite();
        public void StartNextRound() => timeline.StartNextRound();
        public float Elapsed => timeline.Elapsed;
        public float Pressure => timeline.Pressure;
        public int Cap => timeline.Cap;
        public int WaveSize => timeline.WaveSize;
        public float Interval => timeline.Interval;

        public RunDirector(SpawnRules rules, bool trial = false, int stage = 1, bool challenge = false)
        {
            timeline = new WaveTimeline(rules, trial, stage, challenge);
        }

        public float SpawnHealth(bool boss, bool elite, bool bomber) =>
            timeline.SpawnHealth(boss, elite, bomber);

        public float SpawnHealth(bool boss, bool elite, bool bomber, string modelName) =>
            timeline.SpawnHealth(boss, elite, bomber, modelName);

        public void Tick(float dt, int regularAlive, out int regular, out int elites, out bool boss) =>
            timeline.Tick(dt, regularAlive, out regular, out elites, out boss);
    }
}
