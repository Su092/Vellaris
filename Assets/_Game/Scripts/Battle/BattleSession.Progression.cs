using System;
using System.Collections.Generic;
using S.AppServices;
using S.Core;
using S.Core.Spawning;
using UnityEngine;

namespace S.Battle
{
    public sealed partial class BattleSession
    {
        RunContext context;
        internal string MapId => mapId;
        internal bool IsChallenge => context?.ChallengeLoadout != null;
        internal string ChallengeNickname => context?.ChallengeNickname;
        internal int Stage => IsChallenge ? MapRoute.Length : (context?.Index ?? 0) + 1;
#if UNITY_EDITOR
        internal void TestFinalStage() => context = context.AsFinalStage();
#endif
        public float TotalElapsed => (context?.Elapsed ?? 0f) + Director.Elapsed;

        internal enum MapPhase { Fighting, Clearing, Reward, Ready, Loading, Won }
        MapPhase phase;
        int defeatedBosses;
        bool cleaned, bossRetired;
        internal bool Safe => phase != MapPhase.Fighting;
        internal bool Clearing => phase == MapPhase.Clearing;
        internal bool FinalStage => testBattle || Stage == MapRoute.Length;
        internal bool CanExit => Playing && ExitPortal && defeatedBosses > 0 &&
            !pendingBoss && !Boss && (phase == MapPhase.Ready || phase == MapPhase.Fighting) &&
            Offers == null && Run.Pending == 0 && !worldRewards.Opening;
        internal Transform ExitPortal => worldRewards.Exit;
        internal Transform AlternatePortal => worldRewards.Alternate;
        internal string NextMap => FinalStage ? S.Infrastructure.Flow.SceneFlowService.StartRoomName : context.Route[Stage];

        internal bool CanOfferAlternate(string id) =>
            context.Route.CanOffer(Stage, id) && RunContext.AvailableMaps().Contains(id);

        internal string RollAlternate()
        {
            if (FinalStage || UnityEngine.Random.Range(0, 5) != 0) return null;
            var choices = RunContext.AvailableMaps();
            choices.RemoveAll(id => !context.Route.CanOffer(Stage, id));
            return choices.Count == 0 ? null : choices[UnityEngine.Random.Range(0, choices.Count)];
        }
#if UNITY_EDITOR
        internal void InteractNearby() => worldRewards.Tick(0f, true);
#endif
        internal int Round => defeatedBosses;
        internal bool ReplacingParts { get; private set; }

        void BossDefeated(Vector3 position)
        {
            if (!Playing || Safe) return;
            defeatedBosses++;
            Run.GrantFusion();
            pendingRegular = pendingElites = 0;
            pendingBoss = false;
            worldRewards.MarkBossDeath(position);
            phase = MapPhase.Clearing;
            cleaned = bossRetired = false;
            saveRequested = true;
        }

        // Wait until the hit callback has unwound before returning projectiles to their pools.
        void AdvanceClear()
        {
            if (!cleaned)
            {
                cleaned = true;
                Scheduler.Clear();
                Gun.CancelCharge();
                StopBeam();
                specialAmmo.CancelChannel();
                enemyRegistry.ClearSurvivors();
                foreach (var shot in FindObjectsByType<BattleProjectile>()) shot.Retire();
                foreach (var shot in FindObjectsByType<InstrumentProjectile>()) InstrumentShots.Release(shot);
                foreach (var shot in FindObjectsByType<WaterGrenade>()) Grenades.Release(shot);
            }
            if (!bossRetired) return;
            if (FinalStage)
            {
                worldRewards.OpenExit();
                phase = MapPhase.Ready;
                saveRequested = true;
                return;
            }
            phase = MapPhase.Reward;
            BeginReward(RewardSource.MapBoss);
        }

        internal bool TryFuseParts(int primary, int donor)
        {
            if (Screen != ScreenState.Bag || !Run.TryFuse(primary, donor)) return false;
            Gun.Refresh();
            return true;
        }

        internal void CancelPartReplacement() => ReplacingParts = false;
        internal void ArrangeBossBag()
        {
            if (Screen != ScreenState.Upgrade || Reward != RewardSource.MapBoss) return;
            ReplacingParts = false;
            Show(ScreenState.Bag);
        }

        internal void ConfirmBoss(BagReplacement[] slots)
        {
            if (phase != MapPhase.Reward || Screen != ScreenState.Upgrade ||
                Reward != RewardSource.MapBoss || ChestPicks != 2) return;
            if (Run.FreeBagSlots < 2 && !ReplacingParts)
            {
                ReplacingParts = true;
                return;
            }
            if (!rewards.CommitBoss(slots)) return;
            ReplacingParts = false;
            FinishReward();
        }

        void UnlockExit()
        {
            if (phase != MapPhase.Reward || Offers != null || worldRewards.Opening) return;
            worldRewards.OpenExit();
            if (defeatedBosses < waves.BossLimit)
            {
                Director.StartNextRound();
                phase = MapPhase.Fighting;
            }
            else phase = MapPhase.Ready;
        }


        internal bool Travel(bool alternate = false)
        {
            var portal = alternate ? AlternatePortal : ExitPortal;
            if (!CanExit || !portal || S.UI.SceneLoadingView.IsLoading) return false;
            if (FinalStage)
            {
                try
                {
                    // Use the tavern portal transition for both modes. A challenge can
                    // also restart from its report, so wait to load the chosen scene.
                    if (IsChallenge) S.UI.SceneLoadingView.PrepareOverlay();
                    else S.UI.StartMenuPlay.LoadStartRoom();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning(ex.Message);
                    return false;
                }
                phase = MapPhase.Won;
                if (IsChallenge)
                    ChallengeScores.Record(ChallengeNickname, TotalElapsed, context.MapId, this);
                S.UI.SceneLoadingView.FromPortal(portal, eyes);
                Show(ScreenState.Victory);
                return true;
            }
            string destination = alternate ? worldRewards.AlternateMap : NextMap;
            SaveProgress();
            phase = MapPhase.Loading;
            var racks = new Dictionary<Part, ChainItem[]>();
            foreach (var entry in weaponConfigs) racks.Add(entry.Key, entry.Value.rack);
            try
            {
                new RunContext(context, this, racks, playerView.WeaponPrefab.Frame, damageLedger, destination).Load();
                S.UI.SceneLoadingView.FromPortal(portal, eyes);
                Show(ScreenState.Loading);
                return true;
            }
            catch (Exception ex)
            {
                phase = defeatedBosses < waves.BossLimit ? MapPhase.Fighting : MapPhase.Ready;
                Debug.LogWarning(ex.Message);
                return false;
            }
        }

        void RestoreRun()
        {
            Hp = context.Hp;
            Shields.Restore(context.ShieldLayers, context.Resume?.shield ?? 0f);
            TimeUntilRegen = context.TimeUntilRegen;
            damageLedger = context.Ledger;
            Kills = context.Kills;
            var choices = hudPrefab.GetComponent<BattleMenus>().WeaponChoices;
            foreach (var pair in context.Racks)
            {
                var gun = new GunRuntime(pair.Value, pair.Key);
                weaponConfigs.Add(pair.Key, (pair.Value, gun));
            }
            var weapon = Array.Find(choices, w => w.Frame == context.Active);
            if (!weapon) throw new InvalidOperationException("缺少已装备武器 " + context.Active);
            if (weapon != playerView.WeaponPrefab) playerView.EquipWeapon(weapon);
            var equipped = weaponConfigs[context.Active];
            Run.EquipRack(equipped.rack, context.Active);
            Gun = equipped.gun;
        }
    }
}
