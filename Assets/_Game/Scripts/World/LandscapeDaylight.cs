using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace S.World
{
    // A scene's authored daylight replaces only the daytime endpoint of the combat cycle.
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(LandscapeDayNight))]
    public sealed class LandscapeDaylight : MonoBehaviour
    {
        [System.Serializable]
        public class Colours
        {
            public Color zenith, horizon, cloud;
            public Color farHills, cliffLight, cliffShade;
            public Color nearLight, nearShade, farLight, farShade;
            public Color groundLight, groundShade, foregroundShade;

            internal Color LiquidAccent => Color.Lerp(nearShade, nearLight, .5f);

            // The outdoor shaders work in sRGB until their final output conversion.
            public void Bind(CommandBuffer commands)
            {
                commands.SetGlobalVector("_ToneZenith", zenith);
                commands.SetGlobalVector("_ToneHorizon", horizon);
                commands.SetGlobalVector("_ToneCloud", cloud);
                commands.SetGlobalVector("_ToneFarHills", farHills);
                commands.SetGlobalVector("_ToneCliffLight", cliffLight);
                commands.SetGlobalVector("_ToneCliffShade", cliffShade);
                commands.SetGlobalVector("_ToneNearLight", nearLight);
                commands.SetGlobalVector("_ToneNearShade", nearShade);
                commands.SetGlobalVector("_ToneFarLight", farLight);
                commands.SetGlobalVector("_ToneFarShade", farShade);
                commands.SetGlobalVector("_ToneGroundLight", groundLight);
                commands.SetGlobalVector("_ToneGroundShade", groundShade);
                commands.SetGlobalVector("_ToneForegroundShade", foregroundShade);
            }
        }

        [SerializeField] Colours colours = new Colours();

        // Match ObstacleColour's default nearDay in Arena_Shader_Palette.cginc (Map01).
        static readonly Color DefaultAccent = Color.Lerp(
            new Color32(210, 62, 101, 255), new Color32(212, 74, 116, 255), .5f);

        // BattleSession binds the HUD in Awake, possibly before this component's OnEnable.
        internal static Color LiquidAccentFor(LandscapeDaylight daylight) =>
            daylight && daylight.enabled && daylight.gameObject.activeInHierarchy
                ? daylight.colours.LiquidAccent : DefaultAccent;

        static readonly int Daylight = Shader.PropertyToID("_ArenaDaylight");
        CommandBuffer apply;
        bool dirty;

        void OnEnable()
        {
            apply = new CommandBuffer { name = "Arena daylight colours" };
            dirty = true;
            Camera.onPreRender += Apply;
            Camera.onPostRender += Clear;
        }

        void OnValidate() => dirty = true;

        void Apply(Camera view)
        {
            if (view.cameraType == CameraType.Preview || SceneManager.GetActiveScene() != gameObject.scene) return;
            if (dirty)
            {
                apply.Clear();
                colours.Bind(apply);
                apply.SetGlobalFloat(Daylight, 1f);
                dirty = false;
            }
            Graphics.ExecuteCommandBuffer(apply);
        }

        void Clear(Camera view) => Shader.SetGlobalFloat(Daylight, 0f);

        void OnDisable()
        {
            Camera.onPreRender -= Apply;
            Camera.onPostRender -= Clear;
            apply?.Release();
            Shader.SetGlobalFloat(Daylight, 0f);
        }
    }
}
