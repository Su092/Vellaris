using S.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace S.Infrastructure.Flow
{
    public enum SceneId { StartMenu, StartRoom, ArenaMap01, WalkTest }

    public static class SceneFlowService
    {
        public const string StartMenuName = "Arena_Scene_StartMenu";
        public const string StartRoomName = "StartRoom_Scene_Interior";
        public const string ArenaMap01Name = "Arena_Scene_Map01";
        public const string WalkTestName = "Arena_Scene_WalkTest";

        public static string NameOf(SceneId id) => id switch
        {
            SceneId.StartMenu => StartMenuName,
            SceneId.StartRoom => StartRoomName,
            SceneId.ArenaMap01 => ArenaMap01Name,
            SceneId.WalkTest => WalkTestName,
            _ => StartMenuName
        };

        public static AsyncOperation Load(SceneId id) => SceneLoadingView.Load(NameOf(id));
        public static AsyncOperation Reload(Scene scene) => SceneLoadingView.Reload(scene);
    }

    public readonly struct BattleInputSnapshot
    {
        public readonly bool EscapeDown, BagToggleDown, QuickSwapWeaponDown;
        public readonly bool AltHeld, AltToggled, InteractDown, ReloadDown;
        public readonly bool FirePressed, FireHeld, SwitchViewDown;

        public BattleInputSnapshot(bool escapeDown, bool bagToggleDown, bool quickSwapWeaponDown,
            bool altHeld, bool altToggled, bool interactDown, bool reloadDown,
            bool firePressed, bool fireHeld, bool switchViewDown)
        {
            EscapeDown = escapeDown; BagToggleDown = bagToggleDown; QuickSwapWeaponDown = quickSwapWeaponDown;
            AltHeld = altHeld; AltToggled = altToggled; InteractDown = interactDown; ReloadDown = reloadDown;
            FirePressed = firePressed; FireHeld = fireHeld; SwitchViewDown = switchViewDown;
        }

        static int sampledFrame = -1;
        static BattleInputSnapshot current;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => sampledFrame = -1;

        public static BattleInputSnapshot Sample()
        {
            if (sampledFrame == Time.frameCount) return current;
            sampledFrame = Time.frameCount;
            current = ReadFrame();
            return current;
        }

        static BattleInputSnapshot ReadFrame() => new BattleInputSnapshot(
            escapeDown: Input.GetKeyDown(KeyCode.Escape),
            bagToggleDown: Input.GetKeyDown(KeyCode.B),
            quickSwapWeaponDown: Input.GetKeyDown(KeyCode.Q),
            altHeld: Input.GetKey(KeyCode.LeftAlt),
            altToggled: Input.GetKeyDown(KeyCode.LeftAlt) || Input.GetKeyUp(KeyCode.LeftAlt),
            interactDown: Input.GetKeyDown(KeyCode.F),
            reloadDown: Input.GetKeyDown(KeyCode.R),
            firePressed: Input.GetMouseButtonDown(0),
            fireHeld: Input.GetMouseButton(0),
            switchViewDown: Input.GetKeyDown(KeyCode.V));
    }
}
