using System;
using System.Collections.Generic;
using S.Battle;
using S.Core;
using S.Core.Balance;
using S.Core.Spawning;
using S.Core.Progression;
using S.Infrastructure.Flow;
using UnityEngine;

namespace S.AppServices
{
    // Only a pending transfer survives scene destruction. Never carry Unity objects to another map.
    internal sealed class RunContext
    {
        static RunContext pending;
        static MapRoute opening;
        internal static RunContext Unclaimed => pending;
        public readonly MapRoute Route;
        public readonly int Index;
        public readonly RunState State;
        public readonly Dictionary<Part, ChainItem[]> Racks;
        public readonly Part Active;
        public readonly int Kills, UnopenedChests;
        public readonly float Elapsed, Hp;
        public readonly ShieldPool.Layer[] ShieldLayers;
        public readonly double TimeUntilRegen;
        public readonly DamageLedger Ledger;
        public readonly TrialLoadout Trial;
        public readonly BattleSession.RangeLoadout ChallengeLoadout;
        public readonly string ChallengeNickname;
        public readonly bool IsMapTest;
        public readonly Preparation Setup;
        public string MapId => Route[Index];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void Reset() { pending = null; opening = null; }

        RunContext(MapRoute route, TrialLoadout trial, bool isMapTest = false, BattleSession.RangeLoadout challenge = null, string nickname = null)
        {
            Route = route;
            IsMapTest = isMapTest;
            Trial = trial;
            ChallengeLoadout = challenge;
            ChallengeNickname = nickname;
            // A challenge keeps the exact equipment assembled at the range.
            Setup = challenge == null ? PreparationStore.Load() : new Preparation();
        }

        internal readonly BattleSession.Snapshot Resume;

        internal RunContext(BattleSession.Snapshot saved, TrialLoadout trial, Preparation setup)
        {
            Route = MapRoute.Restore(saved.maps, saved.seed);
            Index = saved.index;
            foreach (string id in saved.maps)
                if (!Application.CanStreamedLevelBeLoaded(SceneFlowService.ArenaName(id)))
                    throw new InvalidOperationException("地图不可用 " + id);
            if ((uint)Index >= MapRoute.Length || saved.level < 1 || saved.level > RunState.MaxLevel)
                throw new InvalidOperationException("关卡或等级无效");

            Setup = setup;
            Trial = trial;
            Hp = saved.hp;
            ShieldLayers = saved.shieldLayers;
            TimeUntilRegen = saved.regen;
            Kills = saved.kills;
            Elapsed = saved.previousElapsed;
            Ledger = new DamageLedger();
            foreach (var item in saved.damage) Ledger.Record(item.frame, item.total);
            State = new RunState(Environment.TickCount, startingLevel: trial == null ? saved.level : RunState.MaxLevel, setup: setup);
            State.RestoreProgress(saved.xp, saved.pending, saved.water, saved.fusion, saved.attempts);
            BattleSession.Item.RestoreBag(saved.bag, State.Bag);
            Active = saved.active;
            Racks = new Dictionary<Part, ChainItem[]>();
            foreach (var weapon in saved.weapons)
            {
                var rack = new ChainItem[State.Equipment.Length];
                BattleSession.Item.Restore(weapon.rack, rack);
                Racks.Add(weapon.frame, State.RestoreRack(rack, weapon.frame));
            }
            if (!Racks.ContainsKey(Active)) throw new InvalidOperationException("装备无效");
            Resume = saved;
        }

        internal RunContext(RunContext previous, BattleSession game, Dictionary<Part, ChainItem[]> racks,
            Part active, DamageLedger ledger, string destination)
        {
            Index = previous.Index + 1;
            if (Index >= MapRoute.Length) throw new InvalidOperationException("已到达最终关");
            Route = previous.Route.Choose(Index, destination);
            State = game.Run;
            Hp = game.Hp;
            ShieldLayers = game.Shields.Capture();
            TimeUntilRegen = game.TimeUntilRegen;
            Kills = game.Kills;
            UnopenedChests = game.UnopenedChests;
            Elapsed = game.TotalElapsed;
            Racks = racks;
            Active = active;
            Ledger = ledger;
            Trial = previous.Trial;
            Setup = previous.Setup;
        }

        internal static List<string> AvailableMaps()
        {
            var available = new List<string>();
            foreach (var id in GameDataCatalog.Current.MapPool)
                if (Application.CanStreamedLevelBeLoaded(SceneFlowService.ArenaName(id))) available.Add(id);
            return available;
        }

        // Carry test mode through the same loading and retry path, without starting a saved adventure.
        internal static void BeginMapTest(string mapId)
        {
            var route = new MapRoute(AvailableMaps(), 0, mapId);
            new RunContext(route, BattleSession.StartingLoadout, isMapTest: true).Load();
        }

        internal static void BeginChallenge(string mapId, BattleSession.RangeLoadout loadout, string nickname)
        {
            if (loadout == null) throw new ArgumentNullException(nameof(loadout));
            if (!ChallengeScores.Valid(nickname)) throw new ArgumentException(nameof(nickname));
            var route = new MapRoute(AvailableMaps(), Guid.NewGuid().GetHashCode(), mapId);
            new RunContext(route, null, challenge: loadout, nickname: nickname.Trim()).Load();
        }

        internal static void Begin(bool restart = false)
        {
            if (restart) Reset();
            if (opening == null)
            {
                int seed = Guid.NewGuid().GetHashCode();
#if UNITY_EDITOR
                seed = TestSeed ?? seed;
                TestSeed = null;
#endif
                opening = new MapRoute(AvailableMaps(), seed);
                Debug.Log($"本局地图种子 {opening.Seed}  {opening[0]} → {opening[1]} → {opening[2]} → {opening[3]}");
            }
            new RunContext(opening, BattleSession.StartingLoadout).Load();
            // A resume or map transfer does not start another adventure.
            if (SaveSlots.Current != null) SaveSlots.Current.adventures++;
        }

        internal void Load()
        {
            if (pending != null && pending != this) throw new InvalidOperationException("已有待接收的地图");
            var before = pending;
            pending = this;
            try { SceneFlowService.LoadArena(MapId); }
            catch { pending = before; throw; }
        }

        internal static RunContext Receive(string id)
        {
            if (pending != null)
            {
                if (pending.MapId != id) throw new InvalidOperationException($"目标地图 {pending.MapId} 与场景 {id} 不匹配");
                return pending;
            }
            // Direct scene play in the editor keeps the selected map first.
            var pool = GameDataCatalog.Current.MapPool;
            var route = new MapRoute(pool, 0, id);
            return new RunContext(route, BattleSession.StartingLoadout);
        }

#if UNITY_EDITOR
        internal RunContext AsFinalStage() => new RunContext(this);
        RunContext(RunContext source)
        {
            Route = source.Route;
            Index = MapRoute.Length - 1;
            Trial = source.Trial;
            Setup = source.Setup;
        }
#endif

#if UNITY_EDITOR
        internal static int? TestSeed;
        internal static bool SimulateFailedArrival;
#endif
        internal void Accept()
        {
#if UNITY_EDITOR
            if (SimulateFailedArrival && pending == this)
            {
                SimulateFailedArrival = false;
                return;
            }
#endif
            if (pending == this) Reset();
        }
    }
}
