using S.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace S.Infrastructure.Flow
{
    public enum SceneId { StartMenu, StartRoom, ArenaMap01, WalkTest, PracticeRange }

    public static class SceneFlowService
    {
        public const string StartMenuName = "Arena_Scene_StartMenu";
        public const string StartRoomName = "StartRoom_Scene_Interior";
        public const string ArenaMap01Name = "Arena_Scene_Map01";
        public const string PracticeRangeName = "Arena_Scene_PracticeRange";
        public const string WalkTestName = "Arena_Scene_WalkTest";

        public static string NameOf(SceneId id) => id switch
        {
            SceneId.StartMenu => StartMenuName,
            SceneId.StartRoom => StartRoomName,
            SceneId.ArenaMap01 => ArenaMap01Name,
            SceneId.PracticeRange => PracticeRangeName,
            SceneId.WalkTest => WalkTestName,
            _ => StartMenuName
        };

        public static string ArenaName(string mapId)
        {
            if (string.IsNullOrEmpty(mapId) || !mapId.StartsWith("Map", System.StringComparison.Ordinal) ||
                mapId.Length <= 3 || !System.Array.TrueForAll(mapId.Substring(3).ToCharArray(), char.IsDigit))
                throw new System.ArgumentException("战斗地图 ID 必须为 Map 加数字 " + mapId);
            return "Arena_Scene_" + mapId;
        }

        public static AsyncOperation LoadArena(string mapId)
        {
            string scene = ArenaName(mapId);
            if (!Application.CanStreamedLevelBeLoaded(scene))
                throw new System.InvalidOperationException("战斗场景未加入构建 " + scene);
            if (SceneLoadingView.IsLoading) throw new System.InvalidOperationException("场景正在加载");
            return SceneLoadingView.Load(scene);
        }

        public static AsyncOperation Load(SceneId id) => SceneLoadingView.Load(NameOf(id));
        public static AsyncOperation Reload(Scene scene) => SceneLoadingView.Reload(scene);
    }

    public readonly struct BattleInputSnapshot
    {
        public readonly bool EscapeDown, BagToggleDown, QuickSwapWeaponDown, ResetStatsDown;
        public readonly bool AltHeld, AltToggled, InteractDown, ReloadDown;
        public readonly bool FirePressed, FireHeld, SwitchViewDown, SprintDown, JumpDown;

        public BattleInputSnapshot(bool escapeDown, bool bagToggleDown, bool quickSwapWeaponDown,
            bool altHeld, bool altToggled, bool interactDown, bool reloadDown,
            bool firePressed, bool fireHeld, bool switchViewDown, bool sprintDown = false, bool jumpDown = false,
            bool resetStatsDown = false)
        {
            EscapeDown = escapeDown; BagToggleDown = bagToggleDown; QuickSwapWeaponDown = quickSwapWeaponDown;
            AltHeld = altHeld; AltToggled = altToggled; InteractDown = interactDown; ReloadDown = reloadDown;
            FirePressed = firePressed; FireHeld = fireHeld; SwitchViewDown = switchViewDown;
            SprintDown = sprintDown; JumpDown = jumpDown; ResetStatsDown = resetStatsDown;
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
            switchViewDown: Input.GetKeyDown(KeyCode.V),
            sprintDown: Input.GetKeyDown(KeyCode.LeftShift),
            jumpDown: Input.GetKeyDown(KeyCode.Space),
            resetStatsDown: Input.GetKeyDown(KeyCode.T));
    }
}
