using System;
using System.Collections.Generic;
using UnityEngine;

namespace S.UI
{
    internal sealed class MenuDisplaySettings
    {
        const string Prefix = "Menu.Display.";
        public static readonly int[] FrameRates = { 30, 60, 140, -1 };
        public bool VSync;
        public readonly List<Vector2Int> Sizes = new List<Vector2Int>();
        public readonly List<FullScreenMode> Modes = new List<FullScreenMode> {
            FullScreenMode.Windowed, FullScreenMode.FullScreenWindow
        };
        public int FrameIndex, SizeIndex, ModeIndex;

        public MenuDisplaySettings(bool defaults = false)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            Modes.Insert(1, FullScreenMode.ExclusiveFullScreen);
#endif
            int fps = defaults ? -1 : PlayerPrefs.GetInt(Prefix + "FPS", Application.targetFrameRate);
            VSync = !defaults && PlayerPrefs.GetInt(Prefix + "VSync",
                PlayerPrefs.HasKey(Prefix + "FPS") ? (fps == 0 ? 1 : 0) : QualitySettings.vSyncCount) > 0;
            FrameIndex = Array.IndexOf(FrameRates, fps);
            if (FrameIndex < 0) FrameIndex = fps >= 100 ? 2 : 1;
            var desired = defaults ? new Vector2Int(1920, 1080) :
                new Vector2Int(PlayerPrefs.GetInt(Prefix + "Width", 1920), PlayerPrefs.GetInt(Prefix + "Height", 1080));
            var mode = defaults ? FullScreenMode.Windowed :
                (FullScreenMode)PlayerPrefs.GetInt(Prefix + "Mode", (int)Screen.fullScreenMode);
            ModeIndex = Modes.IndexOf(mode);
            if (ModeIndex < 0) ModeIndex = Modes.IndexOf(FullScreenMode.FullScreenWindow);
            LoadSizes(desired);
        }

        public void ChangeMode(int delta)
        {
            var selected = Sizes[SizeIndex];
            ModeIndex = (ModeIndex + Modes.Count + delta) % Modes.Count;
            LoadSizes(selected);
        }

        void LoadSizes(Vector2Int desired)
        {
            Sizes.Clear();
            foreach (var resolution in Screen.resolutions)
                AddSize(resolution.width, resolution.height);
            var native = Screen.currentResolution;
            bool exclusive = Modes[ModeIndex] == FullScreenMode.ExclusiveFullScreen;
            if (!exclusive || Sizes.Count == 0)
            {
                int maxWidth = Mathf.Max(native.width, Display.main.systemWidth);
                int maxHeight = Mathf.Max(native.height, Display.main.systemHeight);
                foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1600, 900), new Vector2Int(1920, 1080) })
                    if (size.x <= maxWidth && size.y <= maxHeight) AddSize(size.x, size.y);
                if (desired.x <= maxWidth && desired.y <= maxHeight) AddSize(desired.x, desired.y);
                AddSize(native.width, native.height);
            }
            if (Sizes.Count == 0) AddSize(Mathf.Max(Screen.width, 1), Mathf.Max(Screen.height, 1));
            Sizes.Sort((a, b) => a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
            SizeIndex = Sizes.IndexOf(desired);
            if (SizeIndex < 0) SizeIndex = Mathf.Max(0, Sizes.IndexOf(new Vector2Int(native.width, native.height)));
        }

        void AddSize(int width, int height)
        {
            var size = new Vector2Int(width, height);
            if (width > 0 && height > 0 && !Sizes.Contains(size)) Sizes.Add(size);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Restore()
        {
            if (PlayerPrefs.HasKey(Prefix + "FPS")) new MenuDisplaySettings().Apply(false);
#if UNITY_STANDALONE && !UNITY_EDITOR
            else
            {
                var args = Environment.GetCommandLineArgs();
                if (Array.IndexOf(args, "-screen-width") >= 0 || Array.IndexOf(args, "-screen-height") >= 0) return;
                var settings = new MenuDisplaySettings();
                var size = settings.Sizes[settings.SizeIndex];
                if (Screen.width != size.x || Screen.height != size.y)
                    Screen.SetResolution(size.x, size.y, Screen.fullScreenMode);
            }
#endif
        }

        public void Apply(bool save)
        {
            int fps = FrameRates[FrameIndex];
            var size = Sizes[SizeIndex];
            var mode = Modes[ModeIndex];
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = VSync ? -1 : fps;
            if (Screen.width != size.x || Screen.height != size.y || Screen.fullScreenMode != mode)
                Screen.SetResolution(size.x, size.y, mode);
            if (!save) return;
            PlayerPrefs.SetInt(Prefix + "VSync", VSync ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "FPS", fps);
            PlayerPrefs.SetInt(Prefix + "Width", size.x);
            PlayerPrefs.SetInt(Prefix + "Height", size.y);
            PlayerPrefs.SetInt(Prefix + "Mode", (int)mode);
            PlayerPrefs.Save();
        }
    }
}
