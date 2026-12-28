using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace S.World
{
    // Bind both endpoints before enabling the scene palette in the outdoor shaders.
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

            // Match the map's dominant hue without losing the colour of the ground.
            // Called only when rebuilding the camera command buffer, never per transition step.
            internal void BindMoon(CommandBuffer commands)
            {
                Color.RGBToHSV(nearShade, out float theme, out _, out _);

                Color Moon(Color day, float brightness, float saturation, float themeWeight = .65f)
                {
                    Color.RGBToHSV(day, out float hue, out _, out _);
                    // Interpolate across the hue seam on red maps.
                    hue = Mathf.Repeat(Mathf.LerpAngle(hue * 360f, theme * 360f, themeWeight) / 360f, 1f);
                    Color tint = Color.HSVToRGB(hue, saturation, 1f);
                    // Compensate for the lower perceived brightness of saturated blues.
                    float value = brightness / Mathf.Lerp(tint.grayscale, 1f, .48f);
                    return Color.HSVToRGB(hue, saturation, Mathf.Clamp01(value));
                }

                commands.SetGlobalVector("_MoonZenith", Moon(zenith, .20f, .80f));
                commands.SetGlobalVector("_MoonHorizon", Moon(horizon, .415f, .52f));
                commands.SetGlobalVector("_MoonCloud", Moon(cloud, .54f, .32f));
                commands.SetGlobalVector("_MoonFarHills", Moon(farHills, .345f, .61f));
                commands.SetGlobalVector("_MoonCliffLight", Moon(cliffLight, .30f, .66f));
                commands.SetGlobalVector("_MoonCliffShade", Moon(cliffShade, .255f, .72f));
                commands.SetGlobalVector("_MoonNearLight", Moon(nearLight, .25f, .77f));
                commands.SetGlobalVector("_MoonNearShade", Moon(nearShade, .16f, .84f));
                commands.SetGlobalVector("_MoonFarLight", Moon(farLight, .39f, .58f));
                commands.SetGlobalVector("_MoonFarShade", Moon(farShade, .305f, .71f));

                Color.RGBToHSV(groundLight, out _, out float groundSaturation, out _);
                float saturation = Mathf.Min(.65f, groundSaturation + .22f);
                commands.SetGlobalVector("_MoonGroundLight", Moon(groundLight, .495f, saturation, .36f));
                commands.SetGlobalVector("_MoonGroundShade", Moon(groundShade, .45f, saturation, .36f));
                commands.SetGlobalVector("_MoonForegroundShade", Moon(foregroundShade, .425f, saturation, .36f));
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
                colours.BindMoon(apply);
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
