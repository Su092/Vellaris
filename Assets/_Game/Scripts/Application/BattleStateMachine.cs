using S.Battle;
using S.Battle.UI;
using S.UI;
using UnityEngine;

namespace S.AppServices
{
    internal sealed class BattleStateMachine
    {
        public ScreenState Current { get; private set; } = ScreenState.Playing;
        public bool IsPlaying => Current == ScreenState.Playing;

        public void TransitionTo(
            ScreenState next,
            BattleSession session,
            BattleHudView hud,
            BattleMenus menus,
            bool uiPointerHeld)
        {
            var change = new ScreenTransition(Current, next);
            if (change.Changed) MenuNavigation.Open();
            if (change.ClearShop) session.ClearActiveShop();

            Current = next;
            session.Sounds.Transition(next);
            bool playing = change.Playing;
            Time.timeScale = playing ? 1f : 0f;
            // Enabling menus can show rewards immediately, including consecutive Upgrade screens.
            if (!playing && next != ScreenState.Loading) BattleLiquidPreview.BeforeOpen(hud);
            menus.enabled = !playing;
            hud.SetPlaying(playing, keepHealthFeedback: next == ScreenState.Defeat);
            SetPointer(!playing || uiPointerHeld);

            if (next == ScreenState.Pause) menus.OpenPause();
            else menus.HidePause();
            menus.SetStationOpen(next == ScreenState.Bag);
            menus.SetShopOpen(next == ScreenState.Shop);
            if (change.EnteringResult) menus.OpenSettlement();
        }

        public static void SetPointer(bool visible)
        {
            Cursor.lockState = visible ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = visible;
        }
    }
}
