using System;
using S.AppServices;
using UnityEngine;

namespace S.Player
{
    public sealed class PlayerRoster : ScriptableObject
    {
        [Serializable]
        public struct Points
        {
            [Tooltip("第三人称使用各自的右手挂点偏移，第一人称统一使用青瓷的值。单位为米。")]
            public Vector3 gripOffset;
            [Tooltip("相对脚底的视线点，单位为米。第一人称取 Y 高度，零值沿用场景。")]
            public Vector3 sightPoint;

            internal Vector3 FirstPersonEye(Vector3 sceneEye, float feetY)
            {
                if (sightPoint.y > 0f) sceneEye.y = feetY + sightPoint.y;
                return sceneEye;
            }
        }

        [Serializable]
        public sealed class Character
        {
            public string id;
            public string displayName;
            public GameObject model;
            [Min(.1f), Tooltip("角色相对标准体型的倍率，适用于玩家、酒馆客人及其碰撞体。")]
            public float bodyScale = 1f;
            [Tooltip("普通新局和首次进入靶场时的武器。未指定时沿用场景默认武器。")]
            public S.Battle.BattleHeldWeapon initialWeapon;
            public string greeting;
            [Tooltip("第一人称统一使用青瓷的手部显示补偿，不移动武器或发射点。")]
            public Vector3 handViewOffset;
            public Points points;
        }

        const string Preference = "S.Player.Character";
        static string testSelection;
        [SerializeField] Character[] characters;

        internal static PlayerRoster Load() => Resources.Load<PlayerRoster>("PlayerRoster");
        internal Character[] Characters => characters;
        internal Character Default => characters[0];
        internal Character Qingci => Array.Find(characters, c => c != null && c.id == "Qingci" && c.model)
            ?? throw new InvalidOperationException("PlayerRoster 缺少青瓷模型。");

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
