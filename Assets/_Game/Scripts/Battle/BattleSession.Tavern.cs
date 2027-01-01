using System;
using S.Core;
using S.Player;
using S.UI;
using S.World;
using UnityEngine;

namespace S.Battle
{
    public sealed partial class BattleSession
    {
        RangeWeaponRack roomRack;
        S.UI.ChallengePortal roomChallenge;
        RangeBoards roomBoards;
        LandscapeWalkTest roomWalker;
        internal bool InRoomRange => roomWalker != null;
        internal float RackFocus => roomRack ? roomRack.FocusAmount : 0f;
        internal RangeWeaponRack RoomRack => roomRack && roomRack.isActiveAndEnabled ? roomRack : null;
        internal bool AtWeaponRack => RoomRack && roomRack.Engaged;
        internal Vector2 RackGaze => AtWeaponRack ? roomRack.Gaze : Vector2.zero;

        internal bool CanUseRoomStation => RoomRack && isActiveAndEnabled && Playing &&
            roomWalker.isActiveAndEnabled && roomRack.InStationReach(transform) && !IsRolling && !UIPointer;

        bool CanUseRoomChallenge => roomChallenge && isActiveAndEnabled && Playing &&
            roomWalker.isActiveAndEnabled && !AtWeaponRack && !IsRolling && !UIPointer &&
            roomChallenge.InReach(playerView.EyePosition, eyes);

        RangeBoards.Page AimedBoard => roomBoards && isActiveAndEnabled && Playing &&
            roomWalker.isActiveAndEnabled && !AtWeaponRack && !IsRolling && !UIPointer
                ? roomBoards.AimedAt(playerView.EyePosition, eyes) : RangeBoards.Page.None;

        internal string BoardHint => AimedBoard switch
        {
            RangeBoards.Page.Builds => Loc.T("board.pick"),
            RangeBoards.Page.Ranking => Loc.T("board.view"),
            _ => null
        };

        (GameLanguage language, KeyCode key) roomBinding;
        string roomPrompt;
        internal bool ChallengePromptVisible { get; private set; }
        string RoomInteractionPrompt
        {
            get
            {
                // StartRoomKeyPrompt handles the station using the tavern keycap.
                ChallengePromptVisible = !CanUseRoomStation && CanUseRoomChallenge;
                if (!ChallengePromptVisible) return RoomRack ? roomRack.Prompt : null;
                var key = GameSettings.Key(GameAction.Interact);
                if (roomPrompt == null || roomBinding != (Loc.Current, key))
                {
                    roomBinding = (Loc.Current, key);
                    roomPrompt = $"[{GameSettings.Caption(key)}]";
                }
                return roomPrompt;
            }
        }

        // The workbench and weapon rack own their existing interaction zones.
        internal bool TryOpenRoomInteraction()
        {
            if (TryOpenRoomStation()) return true;
            var page = AimedBoard;
            if (page != RangeBoards.Page.None)
            {
                waitForAttackRelease = true;
                roomBoards.Open(page, roomWalker);
                return true;
            }
            if (!CanUseRoomChallenge) return false;
            waitForAttackRelease = true;
            roomChallenge.Open(roomWalker);
            return true;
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

        // Resolve both weapons and compile both chains before changing the live range.
        // A normal adventure has its own RunState and never visits this path.
        internal void ApplyRoomBuild(RangeBuild build)
        {
            if (!InRoomRange || roomWalker.ActiveBattle != this || !Playing || !enabled) return;
            (BattleHeldWeapon prefab, ChainItem[] rack, GunRuntime gun) Prepare(RangeBuild.Weapon spec)
            {
                var prefab = Array.Find(menus.WeaponChoices, w => w && w.Frame == spec.Frame);
                if (!prefab) throw new InvalidOperationException("缺少靶场武器 " + spec.Frame);
                var rack = spec.CreateRack(Run.Equipment.Length, build.Level);
                return (prefab, rack, new GunRuntime(rack, spec.Frame));
            }

            var first = Prepare(build.Primary);
            var second = Prepare(build.Secondary);
            second.gun.Stow();
            StopRangeFire();
            storedPracticeGuns.Clear();
            weaponConfigs.Clear();
            rangeSlots[0] = first.prefab;
            rangeSlots[1] = second.prefab;
            weaponConfigs.Add(first.prefab.Frame, (first.rack, first.gun));
            weaponConfigs.Add(second.prefab.Frame, (second.rack, second.gun));
            playerView.EquipWeapon(first.prefab);
            Run.EquipRack(first.rack, first.prefab.Frame);
            Gun = first.gun;
            roomRack.SetEquipped(first.prefab.Frame, second.prefab.Frame);
            Range.Reset();
        }

        // Copy only the carried slots. The range bag is an unlimited parts catalogue.
        // Value snapshots keep a retry independent of edits made during combat.
        internal sealed class RangeLoadout
        {
            readonly (Part frame, Item[] rack)[] slots;
            readonly int active;

            internal RangeLoadout(BattleSession range)
            {
                if (!range || !range.InRoomRange || range.rangeSlots == null)
                    throw new InvalidOperationException("靶场配装尚未就绪");
                slots = new (Part, Item[])[range.rangeSlots.Length];
                active = Array.FindIndex(range.rangeSlots, w => w && w.Frame == range.EquippedFrame);
                if (active < 0) throw new InvalidOperationException("未找到当前靶场武器");
                for (int i = 0; i < slots.Length; i++)
                {
                    var weapon = range.rangeSlots[i];
                    if (!weapon) continue;
                    slots[i] = (weapon.Frame, Item.Capture(range.RackFor(weapon)));
                }
            }

            internal void Equip(BattleSession game)
            {
                var choices = game.hudPrefab.GetComponent<BattleMenus>().WeaponChoices;
                game.rangeSlots = new BattleHeldWeapon[slots.Length];
                for (int i = 0; i < slots.Length; i++)
                {
                    var slot = slots[i];
                    if (slot.rack == null) continue;
                    var weapon = Array.Find(choices, w => w.Frame == slot.frame);
                    if (!weapon) throw new InvalidOperationException("缺少靶场武器 " + slot.frame);
                    var rack = new ChainItem[slot.rack.Length];
                    Item.Restore(slot.rack, rack);
                    var gun = new GunRuntime(rack, slot.frame);
                    if (i != active) gun.Stow();
                    game.weaponConfigs.Add(slot.frame, (rack, gun));
                    game.rangeSlots[i] = weapon;
                }
                var selected = game.rangeSlots[active];
                if (game.InRoomRange)
                {
                    game.storedPracticeGuns = new();
                    game.playerView.SetRangeWeapon(game, selected);
                    game.roomRack.SetEquipped(game.rangeSlots[0].Frame, game.rangeSlots[1]?.Frame);
                }
                else if (selected != game.playerView.WeaponPrefab) game.playerView.EquipWeapon(selected);
                game.Run.EquipRack(game.RackFor(selected), selected.Frame);
                game.Gun = game.GunFor(selected);
            }
        }

        internal void ReturnFromChallenge() => S.UI.ChallengePortal.ReturnToRoom(context.ChallengeLoadout);

        internal void PrepareRoomRange(RangeWeaponRack rack, WaterDropRound drop, Mesh pearl,
            CapsuleCollider[] targets)
        {
            enabled = false;
            roomWalker = GetComponent<LandscapeWalkTest>();
            roomRack = rack;
            roomChallenge = FindAnyObjectByType<S.UI.ChallengePortal>();
            practiceRange = true;
            waterDrop = drop;
            dewPearlMesh = pearl;
            InitializeSession();
            Range = new PracticeRange(this, targets);
            foreach (var target in Range.Targets) target.enabled = false;
            Hud.BindRange(Range);
            roomBoards = FindAnyObjectByType<RangeBoards>();
            if (roomBoards) roomBoards.Bind(this);
            Hud.gameObject.SetActive(false);
        }

        internal void EnterRoomRange(BattleHeldWeapon fallback)
        {
            // The player can change characters after loading. Commit the first loadout only here.
            if (Gun == null)
            {
                gameObject.layer = PlayerLayer;
                if (roomChallenge && roomChallenge.ReturnedLoadout != null)
                {
                    roomChallenge.ReturnedLoadout.Equip(this);
                    roomChallenge.ReturnedLoadout = null;
                }
                else
                {
                    var first = playerView.Character.initialWeapon;
                    playerView.SetRangeWeapon(this, first ? first : fallback);
                    InitializeLoadout(null);
                }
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

        void StopRangeFire()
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
        }

        internal void LeaveRoomRange()
        {
            StopRangeFire();
            Sounds.End();
            // Combat stops now. The HUD finishes fading independently before deactivating.
            roomWalker.BindBattle(null);
            playerView.SetRangeWeapon(null, playerView.WeaponPrefab);
            enabled = false;
            LandscapeWalkTest.SetCursor(true);
        }

        internal BattleHeldWeapon PracticeWeaponAt(int index) => rangeSlots[index];

        internal void TakeFromRack(Part frame, int index)
        {
            if (!InRoomRange || !enabled || !Playing || UIPointer || IsRolling ||
                index < 0 || index >= rangeSlots.Length || weaponConfigs.ContainsKey(frame) ||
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
