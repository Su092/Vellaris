using S.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.World
{
    // Only the preview camera reads these colours. The normal day/night materials stay shared.
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(Camera))]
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

        [Tooltip("在 Game 视图预览。播放时按 0–6 对比色调，Tab 在固定机位与行走之间切换。")]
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
        LandscapeWalkTest.Snapshot home;

        public Tone Selection
        {
            get => tone;
            set { tone = value; dirty = true; }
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
            var palette = tone switch
            {
                Tone.Coral => coral,
                Tone.Honey => honey,
                Tone.Lavender => lavender,
                Tone.Blossom => blossom,
                Tone.Mint => mint,
                _ => rose
            };
            palette.Bind(begin);
            begin.SetGlobalFloat(Preview, 1f);

            // Only these two stationary samples receive a tint, never the player or enemy assets.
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
            if (!Application.IsPlaying(gameObject)) return;
            for (int index = 0; index <= (int)Tone.Mint; ++index)
                if (Input.GetKeyDown(KeyCode.Alpha0 + index) || Input.GetKeyDown(KeyCode.Keypad0 + index))
                    Selection = (Tone)index;

            if (Input.GetKeyDown(KeyCode.Tab)) ToggleWalk();
        }

        void ToggleWalk()
        {
            var walker = GetComponentInParent<LandscapeWalkTest>();
            if (!walker) return;
            if (walker.enabled)
            {
                walker.enabled = false;
                walker.Restore(home);
            }
            else
            {
                home = walker.Capture();
                walker.enabled = true;
                LandscapeWalkTest.SetCursor(true);
            }
        }
    }
}
