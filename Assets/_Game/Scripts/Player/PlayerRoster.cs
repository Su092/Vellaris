using System;
using S.AppServices;
using UnityEngine;

namespace S.Player
{
    public sealed class PlayerRoster : ScriptableObject
    {
        [Serializable]
        public sealed class Character
        {
            public string id;
            public string displayName;
            public GameObject model;
            public string greeting;
            public Vector3 handViewOffset;
        }

        const string Preference = "S.Player.Character";
        static string testSelection;
        [SerializeField] Character[] characters;

        internal static PlayerRoster Load() => Resources.Load<PlayerRoster>("PlayerRoster");
        internal Character[] Characters => characters;
        internal Character Default => characters[0];

        internal Character Selected
        {
            get
            {
                var id = SaveSlots.Current?.character ??
                    (Application.isBatchMode ? testSelection : PlayerPrefs.GetString(Preference));
                foreach (var character in characters)
                    if (character.id == id && character.model) return character;
                return Default;
            }
        }

        internal void Select(Character character)
        {
            if (SaveSlots.Current != null)
            {
                SaveSlots.Current.character = character.id;
                SaveSlots.Save();
                return;
            }
            if (Application.isBatchMode) { testSelection = character.id; return; }
            PlayerPrefs.SetString(Preference, character.id);
            PlayerPrefs.Save();
        }
    }
}
