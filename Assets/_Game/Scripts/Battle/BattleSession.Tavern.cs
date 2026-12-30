using S.Core;
using S.Player;
using S.World;
using UnityEngine;

namespace S.Battle
{
    public sealed partial class BattleSession
    {
        RangeWeaponRack roomRack;
        LandscapeWalkTest roomWalker;
        internal bool InRoomRange => roomWalker != null;
        internal float RackFocus => roomRack ? roomRack.FocusAmount : 0f;
        internal RangeWeaponRack RoomRack => roomRack && roomRack.isActiveAndEnabled ? roomRack : null;
        internal bool AtWeaponRack => RoomRack && roomRack.Engaged;
        internal Vector2 RackGaze => AtWeaponRack ? roomRack.Gaze : Vector2.zero;

        bool CanUseRoomStation => RoomRack && isActiveAndEnabled && Playing &&
            roomWalker.isActiveAndEnabled && roomRack.InStationReach(transform) && !IsRolling && !UIPointer;

        (GameLanguage language, KeyCode key) stationBinding;
        string stationPrompt;
        string RoomInteractionPrompt
        {
            get
            {
                if (!CanUseRoomStation) return RoomRack ? roomRack.Prompt : null;
                var key = GameSettings.Key(GameAction.Interact);
                if (stationPrompt == null || stationBinding != (Loc.Current, key))
                {
                    stationBinding = (Loc.Current, key);
                    stationPrompt = GameSettings.Caption(key) + "  " + Loc.T("battle.station");
                }
                return stationPrompt;
            }
        }

        internal bool TryOpenRoomStation()
        {
            if (!CanUseRoomStation) return false;
            OpenStationLoadout();
            return true;
        }

        internal bool TryMoveRackGaze(float yaw, float up)
        {
            if (!AtWeaponRack || !Playing || UIPointer || IsRolling || !roomRack.InReach(transform.position))
                return false;
            roomRack.MoveGaze(yaw, up);
            return true;
        }

        internal bool TryDismissRack()
        {
            if (!AtWeaponRack) return false;
            roomRack.Dismiss();
            return true;
        }

        internal void PrepareRoomRange(RangeWeaponRack rack, WaterDropRound drop, Mesh pearl,
            CapsuleCollider[] targets)
        {
            enabled = false;
            roomWalker = GetComponent<LandscapeWalkTest>();
            roomRack = rack;
            practiceRange = true;
            waterDrop = drop;
            dewPearlMesh = pearl;
            InitializeSession();
            Range = new PracticeRange(this, targets);
            foreach (var target in Range.Targets) target.enabled = false;
            Hud.BindRange(Range);
            Hud.gameObject.SetActive(false);
        }

        internal void EnterRoomRange(BattleHeldWeapon fallback)
        {
            // The player can change characters after loading. Commit the first loadout only here.
            if (Gun == null)
            {
                gameObject.layer = PlayerLayer;
                var first = playerView.Character.initialWeapon;
                playerView.SetRangeWeapon(this, first ? first : fallback);
                InitializeLoadout(null);
                foreach (var target in Range.Targets) target.enabled = true;
            }
            else
            {
                playerView.SetRangeWeapon(this, playerView.WeaponPrefab);
                Gun.Draw();
            }
            roomWalker.BindBattle(this);
            enabled = true;
            Hud.gameObject.SetActive(true);
            Sounds.Prepare();
            Sounds.Begin(gameObject.scene, true, Screen);
            Show(ScreenState.Playing);
        }

        internal void LeaveRoomRange()
        {
            waitForAttackRelease = true;
            Gun.CancelCharge();
            specialAmmo.CancelChannel();
            Gun.Stow();
            StopBeam();
            Scheduler.Clear();
            Summons.Clear();
            HideCompanion();
            DrawStoredShots(0);
            AmmoArt.UpdateCharge(0f, Vector3.zero, Vector3.forward);
            Sounds.End();
            // Combat stops now. The HUD finishes fading independently before deactivating.
            roomWalker.BindBattle(null);
            playerView.SetRangeWeapon(null, playerView.WeaponPrefab);
            enabled = false;
            LandscapeWalkTest.SetCursor(true);
        }

        internal BattleHeldWeapon PracticeWeaponAt(int index) => practiceSlots[index];

        internal void TakeFromRack(Part frame, int index)
        {
            if (!InRoomRange || !enabled || !Playing || UIPointer || IsRolling ||
                index < 0 || index >= practiceSlots.Length || weaponConfigs.ContainsKey(frame) ||
                !RoomRack || !roomRack.Focused || roomRack.Turning || roomRack.InspectedFrame != frame ||
                !roomRack.InReach(transform.position)) return;
            foreach (var choice in menus.WeaponChoices)
            {
                if (choice.Frame != frame) continue;
                EquipAvailable(choice, index);
                return;
            }
        }
    }
}
