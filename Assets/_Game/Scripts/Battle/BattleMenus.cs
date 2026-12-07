using System.Collections.Generic;
using S.UI;
using UnityEngine;
using S.Core;
using S.Battle.UI;

namespace S.Battle
{
    public sealed class BattleMenus : MonoBehaviour
    {
        BattleSession game;
        GUIStyle label, title, cell, panel;
        GUIStyle localLabel, localTitle, localCell;
        readonly Dictionary<Rect, ButtonFocusWave> buttonWaves = new Dictionary<Rect, ButtonFocusWave>();
        GUIStyle buttonCaption;
        readonly GUIContent measure = new GUIContent();
        [SerializeField] Font textFont;
        [SerializeField] Font headingFont;
        [SerializeField] Font localizedFont;
        [SerializeField] BattleItemChoiceView itemChoice;
        [SerializeField] BattlePauseView pausePrefab;
        [SerializeField] RectTransform settlementPrefab;
        BattlePauseView pause;
        EliteChestView chest;
        internal BattleHeldWeapon[] WeaponChoices => stationPrefab.weaponChoices;
        [SerializeField] UpgradeStationView stationPrefab;
        UpgradeStationView station;
        [SerializeField] Sprite shopPlatform, refreshArt, roundButton;
        [SerializeField] PartDetailView shopDetail;
        ShopView shop;

        internal void SetShopOpen(bool open)
        {
            if (!open)
            {
                if (shop) shop.gameObject.SetActive(false);
                return;
            }
            if (!shop)
                shop = ShopView.Create(transform, game, itemChoice, localizedFont, shopPlatform, refreshArt, roundButton, shopDetail);
            shop.Open();
        }


        internal void SetStationOpen(bool open)
        {
            if (open)
            {
                if (!station) station = Instantiate(stationPrefab,transform,false);
                station.Open(game,itemChoice,game.GetComponent<BattlePlayerView>().WeaponPrefab);
            }
            else if (station) station.gameObject.SetActive(false);
        }


        internal void OpenSettlement()
        {
            var overlay = new GameObject("Settlement", typeof(RectTransform));
            overlay.transform.SetParent(transform, false);
            var settlement = overlay.AddComponent<BattleSettlementView>();
            settlement.Open(settlementPrefab, game, WeaponChoices, itemChoice, shopDetail);
        }

        internal void OpenPause()
        {
            if (!pause) pause = Instantiate(pausePrefab, transform, false);
            pause.Open(game, itemChoice);
        }

        internal void HidePause() { if (pause) pause.gameObject.SetActive(false); }
        internal void PauseEscape() => pause.Escape();

        bool ShouldShowItemChoice => game && !game.Playing && game.Screen == ScreenState.Upgrade
            && game.Offers != null && itemChoice != null;

        public void Bind(BattleSession session)
        {
            game = session;
            SyncItemChoice();
        }
        void OnEnable() => SyncItemChoice();
        void OnDisable()
        {
            if (chest) chest.gameObject.SetActive(false);
            buttonWaves.Clear();
            if (itemChoice) itemChoice.Hide();
        }
        void LateUpdate() => SyncItemChoice();

        void SyncItemChoice()
        {
            if (!itemChoice) return;
            if (ShouldShowItemChoice && game.Reward == RewardSource.EliteChest)
            {
                itemChoice.Hide();
                if (!chest) chest = EliteChestView.Create(transform, localizedFont, itemChoice);
                chest.Show(game, WeaponChoices);
                return;
            }
            if (chest) chest.gameObject.SetActive(false);
            if (ShouldShowItemChoice)
            {
                bool room = System.Array.IndexOf(game.Run.Bag, null) >= 0;
                itemChoice.Show(game.Offers, room, game.Choose);
            }
            else
            {
                itemChoice.Hide();
            }
        }

        void Prepare()
        {
            label = new GUIStyle(GUI.skin.label) { font=textFont, fontSize=17, alignment=TextAnchor.MiddleLeft };
            title = new GUIStyle(label) { font=headingFont, fontSize=23, alignment=TextAnchor.MiddleCenter };
            cell = new GUIStyle(GUI.skin.button) { font=textFont, fontSize=16 };
            localLabel = new GUIStyle(label) { font = localizedFont };
            localTitle = new GUIStyle(title) { font = localizedFont };
            localCell = new GUIStyle(cell) { font = localizedFont };
            buttonCaption = new GUIStyle(localCell);
            foreach (var state in new[] { buttonCaption.normal, buttonCaption.hover, buttonCaption.active,
                                          buttonCaption.focused })
            {
                state.background = null;
#if UNITY_EDITOR
                state.scaledBackgrounds = null;
#endif
            }
            panel = new GUIStyle(GUI.skin.box);

        }
        bool Button(float x, float y, float w, float h, string text)
        {
            var rect = new Rect(x, y, w, h);
            GUIStyle style = localCell;
            if (Event.current.type == EventType.Repaint)
            {
                bool hover = GUI.enabled && rect.Contains(Event.current.mousePosition);
                buttonWaves.TryGetValue(rect, out var wave);
                bool focused = GUI.enabled && GUI.GetNameOfFocusedControl() == text;
                wave.SetFocus(hover || focused);
                wave.Advance();
                buttonWaves[rect] = wave;
                if (wave.IsVisible)
                {
                    DrawButtonBackground(rect, wave, hover);
                    style = buttonCaption;
                }
            }
            GUI.SetNextControlName(text);
            return GUI.Button(rect, text, style);
        }

        // IMGUI has no deformable Graphic. Clip the skin's background into the
        // same narrow strips, and let GUI.Button draw the caption and handle input.
        void DrawButtonBackground(Rect rect, ButtonFocusWave wave, bool hover)
        {
            int spans = Mathf.CeilToInt(rect.width / 8f);
            for (int i = 0; i < spans; i++)
            {
                float t = (float)i / spans;
                float left = Mathf.Lerp(rect.xMin, rect.xMax, t);
                float right = Mathf.Lerp(rect.xMin, rect.xMax, (i + 1f) / spans);
                Vector2 a = wave.Deform(new Vector2(left, rect.yMin), rect);
                Vector2 b = wave.Deform(new Vector2(right, rect.yMax), rect);
                var strip = Rect.MinMaxRect(a.x, a.y, b.x, b.y);
                float width = strip.width * spans;
                GUI.BeginClip(strip);
                localCell.Draw(new Rect(-t * width, 0, width, strip.height), GUIContent.none,
                    hover, hover && Input.GetMouseButton(0), false, false);
                GUI.EndClip();
            }
        }

        // Use the actual face for each part of a mixed caption. IMGUI can resolve
        // fallback text differently from Font.RequestCharactersInTexture.
        void MixedLabel(Rect rect, GUIStyle latin, GUIStyle local, string prefix, string caption, string suffix)
        {
            if (Event.current.type != EventType.Repaint) return;
            const float gap = 4f;
            float a = Width(prefix, latin), b = Width(caption, local), c = Width(suffix, latin);
            float total = a + b + c + (a > 0 ? gap : 0) + (c > 0 ? gap : 0);
            float x = latin.alignment == TextAnchor.MiddleCenter ? Mathf.Max(0, (rect.width-total)*.5f) : 0;
            GUI.BeginClip(rect);
            DrawPart(prefix, latin, a);
            DrawPart(caption, local, b);
            DrawPart(suffix, latin, c);
            GUI.EndClip();

            void DrawPart(string value, GUIStyle style, float width)
            {
                if (width <= 0) return;
                measure.text = value;
                style.Draw(new Rect(x, 0, width, rect.height), measure, false, false, false, false);
                x += width + gap;
            }
        }

        float Width(string value, GUIStyle style)
        {
            if (string.IsNullOrEmpty(value)) return 0;
            measure.text = value;
            return Mathf.Ceil(style.CalcSize(measure).x);
        }
        void OnGUI()
        {
            if (SceneLoadingView.IsLoading || !game || game.Screen == ScreenState.Defeat || game.Screen == ScreenState.Victory) return;
            if (ShouldShowItemChoice || game.Screen == ScreenState.Shop || game.Screen == ScreenState.Pause || game.Screen == ScreenState.Bag) return;
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.HudGUI);
#endif
            if (label == null) Prepare();
            float scale=Mathf.Min(Screen.width/960f,Screen.height/540f);
            var previous=GUI.matrix;
            GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-960*scale)/2,(Screen.height-540*scale)/2,0),Quaternion.identity,Vector3.one*scale);
            DrawMenu();
            GUI.matrix=previous;
        }

        void DrawMenu()
        {
            if (game.Playing)
            {
                if (game.InteractionPrompt != null)
                    GUI.Label(new Rect(280, 320, 400, 40), game.InteractionPrompt, localTitle);
                return;
            }
            GUI.Box(new Rect(210,175,540,190),"",panel);
            if(game.Screen==ScreenState.Upgrade)
            {
                string heading = game.Reward == RewardSource.EliteChest ? "精英宝箱" : "升级";
                MixedLabel(new Rect(225,188,510,34), title, localTitle, null, heading,
                    game.Reward == RewardSource.Level ? $"Lv.{game.Run.Level}" : null);
                bool room = System.Array.IndexOf(game.Run.Bag, null) >= 0;
                float spacing = 495f / game.Offers.Length;
                for (int i = 0; i < game.Offers.Length; i++)
                {
                    GUI.enabled = room;
                    if (Button(235 + i * spacing,243,spacing - 8,50,Parts.Name(game.Offers[i])))
                    {
                        game.Choose(i);
                        break;
                    }
                }
                GUI.enabled = true;
                if (!room) GUI.Label(new Rect(245,303,470,32),"背包已满（15/15）",localTitle);
                if (Button(395,344,170,30,"跳过")) game.Choose(-1);
                return;
            }

        }
    }
}
