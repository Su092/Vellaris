using S.Battle;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.World
{
    // Only the preview camera reads these colours. The normal day/night materials stay shared.
    [ExecuteAlways, DefaultExecutionOrder(-200), DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class LandscapeTonePreview : MonoBehaviour
    {
        public enum Tone
        {
            [InspectorName("0  原始日景")] Original,
            [InspectorName("1  杏桃玫瑰")] Rose,
            [InspectorName("2  珊瑚麦田")] Coral,
            [InspectorName("3  蜂蜜金")] Honey,
            [InspectorName("4  薰衣草紫")] Lavender,
            [InspectorName("5  晴蓝樱粉")] Blossom,
            [InspectorName("6  薄荷青绿")] Mint
        }

        [System.Serializable]
        struct Palette
        {
            public Color zenith, horizon, cloud;
            public Color farHills, cliffLight, cliffShade;
            public Color nearLight, nearShade, farLight, farShade;
            public Color groundLight, groundShade, foregroundShade;
            [ColorUsage(false, true)] public Color porcelainTint;
            [Range(0f, 1f)] public float inkGreenBlend;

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

        [Tooltip("编辑时预览固定机位，播放时直接战斗。F1–F6 换色，F7 原始日景。")]
        [SerializeField] Tone tone = Tone.Rose;
        [SerializeField, InspectorName("1  杏桃玫瑰")] Palette rose;
        [SerializeField, InspectorName("2  珊瑚麦田")] Palette coral;
        [SerializeField, InspectorName("3  蜂蜜金")] Palette honey;
        [SerializeField, InspectorName("4  薰衣草紫")] Palette lavender;
        [SerializeField, InspectorName("5  晴蓝樱粉")] Palette blossom;
        [SerializeField, InspectorName("6  薄荷青绿")] Palette mint;

        [Header("场景内的明暗对照模型")]
        [SerializeField] Renderer porcelainSample, inkSample;
        MaterialPropertyBlock sampleColours;

        const string Preview = "_ArenaTonePreview";
        Camera view;
        CommandBuffer begin, end;
        bool dirty;
        BattleSession battle;

        public Tone Selection
        {
            get => tone;
            set { tone = value; dirty = true; }
        }

        Palette SelectedPalette => tone switch
        {
            Tone.Coral => coral,
            Tone.Honey => honey,
            Tone.Lavender => lavender,
            Tone.Blossom => blossom,
            Tone.Mint => mint,
            _ => rose
        };

        // The daylight UI echoes the rose foreground, not the paler floor or sky.
        internal Color LiquidAccent
        {
            get
            {
                if (!isActiveAndEnabled || tone == Tone.Original) return Color.clear;
                var palette = SelectedPalette;
                return Color.Lerp(palette.nearShade, palette.nearLight, .5f);
            }
        }

        void Awake()
        {
            if (!Application.IsPlaying(gameObject)) return;
            battle = GetComponentInParent<BattleSession>();
            if (!battle) return;

            // Preserve the editor's comparison shot. Match the combat rig before BattlePlayerView reads its eye position.
            transform.SetLocalPositionAndRotation(Vector3.up * 1.106f, Quaternion.Euler(5f, 0f, 0f));
            GetComponent<Camera>().fieldOfView = 65f;
#if UNITY_EDITOR
            // These two reference models are tagged EditorOnly and stripped from player builds.
            if (porcelainSample) porcelainSample.transform.root.gameObject.SetActive(false);
            if (inkSample) inkSample.transform.root.gameObject.SetActive(false);
#endif
        }

        void OnEnable()
        {
            view = GetComponent<Camera>();
            begin = new CommandBuffer { name = "Apply landscape preview colours" };
            end = new CommandBuffer { name = "End landscape preview" };
            end.SetGlobalFloat(Preview, 0f);
            view.AddCommandBuffer(CameraEvent.BeforeForwardOpaque, begin);
            view.AddCommandBuffer(CameraEvent.AfterEverything, end);
            dirty = true;
        }

        void OnValidate() => dirty = true;

        void OnPreCull()
        {
            if (!dirty) return;
            dirty = false;
            begin.Clear();
            if (tone == Tone.Original)
            {
                ClearSamples();
                return;
            }
            var palette = SelectedPalette;
            palette.Bind(begin);
            begin.SetGlobalFloat(Preview, 1f);

            if (Application.IsPlaying(gameObject)) return;
            // Never override hit flashes on the live player or enemies.
            sampleColours ??= new MaterialPropertyBlock();
            sampleColours.Clear();
            sampleColours.SetVector("_ImpactTint", palette.porcelainTint);
            if (porcelainSample) porcelainSample.SetPropertyBlock(sampleColours);
            sampleColours.Clear();
            sampleColours.SetFloat("_ArenaGreenBlend", palette.inkGreenBlend);
            if (inkSample) inkSample.SetPropertyBlock(sampleColours);
        }

        void ClearSamples()
        {
            if (porcelainSample) porcelainSample.SetPropertyBlock(null);
            if (inkSample) inkSample.SetPropertyBlock(null);
        }

        void OnDisable()
        {
            ClearSamples();
            if (view)
            {
                view.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque, begin);
                view.RemoveCommandBuffer(CameraEvent.AfterEverything, end);
            }
            begin?.Release();
            end?.Release();
        }

        void Update()
        {
            if (!Application.IsPlaying(gameObject) || !battle || battle.Screen == ScreenState.Loading) return;
            for (int index = 1; index <= 7; index++)
            {
                var key = KeyCode.F1 + (index - 1);
                if (!Input.GetKeyDown(key) || System.Array.IndexOf(GameSettings.Current.keys, key) >= 0) continue;
                if (battle.Hud && battle.Hud.GetComponentInChildren<S.UI.MenuSettingsPanel>() is { Listening: true }) return;
                Selection = index == 7 ? Tone.Original : (Tone)index;
                break;
            }
        }
    }
}
