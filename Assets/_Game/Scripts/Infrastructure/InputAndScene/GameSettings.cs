using System;
using UnityEngine;

namespace S
{
    internal enum GameAction
    {
        Fire, Forward, Backward, Left, Right, Jump, Interact, Roll, Cycle,
        Slot1, Slot2, Slot3, UseItem, CycleItem, Reload, View, Bag, Pointer, ResetStats
    }

    [Serializable]
    internal sealed class GameSettings
    {
        const string Pref = "Menu.Options.v1";
        public GameLanguage language;
        public bool immersive, followPlayer, eyeCare, muteInBackground, invertX, invertY;
        public int damageSize, gamma, assist;
        public int effects = 100, textSize = 100;
        public int master = 100, sound = 100, music = 100;
        public int sensitivity = 100, horizontal = 100, vertical = 100;
        public KeyCode[] keys = {
            KeyCode.Mouse0, KeyCode.W, KeyCode.S, KeyCode.A, KeyCode.D,
            KeyCode.Space, KeyCode.F, KeyCode.LeftShift, KeyCode.Q, KeyCode.Alpha1,
            KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.E, KeyCode.Tab, KeyCode.R,
            KeyCode.V, KeyCode.B, KeyCode.LeftAlt, KeyCode.T
        };

        internal static GameSettings Current { get; private set; } = new GameSettings();
        internal static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Restore()
        {
            Changed = null;
            Current = Load();
            Loc.Restore(Current.language);
            SettingsRuntime.Startup();
        }

        internal static GameSettings Load()
        {
            var result = new GameSettings();
            if (!PlayerPrefs.HasKey(Pref)) return result;
            try { JsonUtility.FromJsonOverwrite(PlayerPrefs.GetString(Pref), result); }
            catch (ArgumentException) { return new GameSettings(); }
            if (!Enum.IsDefined(typeof(GameLanguage), result.language))
                result.language = GameLanguage.System;
            result.gamma = Mathf.Clamp(result.gamma, -100, 100);
            result.textSize = Mathf.Clamp(result.textSize, 50, 200);
            result.effects = Mathf.Clamp(result.effects, 0, 100);
            result.damageSize = Mathf.Clamp(result.damageSize, 0, 2);
            result.assist = Mathf.Clamp(result.assist, 0, 3);
            result.master = Mathf.Clamp(result.master, 0, 100);
            result.sound = Mathf.Clamp(result.sound, 0, 100);
            result.music = Mathf.Clamp(result.music, 0, 100);
            result.sensitivity = Mathf.Clamp(result.sensitivity, 1, 200);
            result.horizontal = Mathf.Clamp(result.horizontal, 1, 200);
            result.vertical = Mathf.Clamp(result.vertical, 1, 200);
            var defaults = new GameSettings();
            // The original 20-key layout reserved index 1 for a now removed action.
            if (result.keys?.Length == defaults.keys.Length + 1)
            {
                Array.Copy(result.keys, 2, result.keys, 1, defaults.keys.Length - 1);
                Array.Resize(ref result.keys, defaults.keys.Length);
            }
            if (result.keys == null || result.keys.Length != defaults.keys.Length)
                result.keys = defaults.keys;
            for (int i = 0; i < result.keys.Length; i++)
                if (!Allowed(result.keys[i]) || Array.IndexOf(result.keys, result.keys[i]) != i)
                {
                    result.keys = defaults.keys;
                    break;
                }
            return result;
        }

        internal void Save()
        {
            PlayerPrefs.SetString(Pref, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
            Current = this;
            Loc.Apply(language);
            Changed?.Invoke();
        }

        internal static bool Allowed(KeyCode key) =>
            key != KeyCode.None && key != KeyCode.Escape && (int)key <= (int)KeyCode.Mouse6 &&
            Enum.IsDefined(typeof(KeyCode), key);

        internal void Bind(int index, KeyCode key)
        {
            if (!Allowed(key)) return;
            int other = Array.IndexOf(keys, key);
            if (other >= 0) keys[other] = keys[index];
            keys[index] = key;
        }

        internal static KeyCode Key(GameAction action) => Current.keys[(int)action];
        internal static bool Down(GameAction action) => Input.GetKeyDown(Key(action));
        internal static bool Held(GameAction action) => Input.GetKey(Key(action));
        internal static string Caption(GameAction action) => Caption(Key(action));
        internal static string Caption(KeyCode key) => Caption(key, Loc.Current);
        internal static string Caption(KeyCode key, GameLanguage language) => key switch
        {
            >= KeyCode.Mouse0 and <= KeyCode.Mouse6 or KeyCode.LeftShift or KeyCode.RightShift or
            KeyCode.LeftAlt or KeyCode.RightAlt or KeyCode.LeftControl or KeyCode.RightControl or
            KeyCode.Space or KeyCode.Return => Loc.T("key." + key, language),
            >= KeyCode.Alpha0 and <= KeyCode.Alpha9 => ((int)key - (int)KeyCode.Alpha0).ToString(),
            _ => key.ToString()
        };
    }
}
