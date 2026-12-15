using S.UI;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    internal sealed class PracticeRangeHud
    {
        readonly BattleSession game;
        readonly PracticeRange range;
        readonly RectTransform root;
        readonly Text current, record, weapon, shortcuts;
        GameSettings shownSettings;
        readonly Text[] labels;
        readonly double[] values;
        double lastPeak = -1, lastTotal = -1, lastCurrent = -1;
        S.Core.GunRuntime shownGun;
        static readonly Color32 Mint = new(165, 234, 208, 255);
        static readonly Color32 Panel = new(61, 30, 52, 212);

        internal PracticeRangeHud(RectTransform parent, BattleSession owner, PracticeRange practice)
        {
            game = owner;
            range = practice;
            root = MenuSettingsPanel.Place(parent, "靶场统计", 0, 0, 0, 0);
            MenuSettingsPanel.Fill(root);
            var panel = MenuSettingsPanel.Place(root, "全场", -112, -28, 390, 198);
            panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.one;
            Background(panel);
            weapon = Label(panel, "", 0, 68, 350, 24);
            current = Label(panel, "", 0, 21, 364, 38);
            current.color = Mint;
            record = Label(panel, "", 0, -26, 366, 23);
            shortcuts = Label(panel, "", 0, -69, 354, 23);
            labels = new Text[range.Targets.Length];
            values = new double[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                var plate = MenuSettingsPanel.Place(root, "单靶 " + (i + 1), 0, 0, 176, 42);
                Background(plate);
                labels[i] = Label(plate, "秒伤  0", 0, 0, 166, 24);
            }
        }

        static void Background(RectTransform rect)
        {
            var fill = rect.gameObject.AddComponent<Image>();
            fill.color = Panel;
            fill.raycastTarget = false;
        }

        Text Label(Transform parent, string caption, int x, int y, int width, int size)
        {
            var label = MenuSettingsPanel.Place(parent, "Label", x, y, width, size + 12).gameObject.AddComponent<Text>();
            label.font = game.Menus.LocalizedFont;
            label.fontSize = size;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 14;
            label.resizeTextMaxSize = size;
            label.color = PartVisualLibrary.IvoryInk;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            label.text = caption;
            return label;
        }

        internal void SetVisible(bool visible) => root.gameObject.SetActive(visible);

        internal void Refresh()
        {
            if (!game.Playing) return;
            if (shownSettings != GameSettings.Current)
            {
                shownSettings = GameSettings.Current;
                shortcuts.text = $"{GameSettings.Caption(GameAction.Bag)} 装配     {GameSettings.Caption(GameAction.Cycle)} 换枪     {GameSettings.Caption(GameAction.ResetStats)} 清零";
            }
            if (shownGun != game.Gun)
            {
                shownGun = game.Gun;
                weapon.text = "靶场   /   " + BattlePauseView.WeaponName(game.EquippedPattern);
            }
            double now = Time.timeAsDouble;
            var all = range.Combined;
            all.Advance(now);
            if (lastCurrent != all.Current)
            {
                lastCurrent = all.Current;
                current.text = $"总秒伤   {lastCurrent:0.#}";
            }
            if (lastPeak != all.Peak || lastTotal != all.Total)
            {
                lastPeak = all.Peak;
                lastTotal = all.Total;
                record.text = $"峰值  {lastPeak:0.#}     累计  {lastTotal:0.#}";
            }

            for (int i = 0; i < labels.Length; i++)
            {
                var target = range.Targets[i];
                var meter = target.Meter;
                meter.Advance(now);
                var pos = game.eyes.WorldToViewportPoint(target.transform.position + Vector3.up * 2.52f);
                var plate = (RectTransform)labels[i].transform.parent;
                bool visible = pos.z > 0 && pos.z < 20 && pos.x > 0 && pos.x < 1 && pos.y > 0 && pos.y < 1;
                if (plate.gameObject.activeSelf != visible) plate.gameObject.SetActive(visible);
                if (!visible) continue;
                plate.localScale = Vector3.one * Mathf.Clamp(10f / pos.z, .55f, 1f);
                plate.anchoredPosition = Vector2.Scale(root.rect.size, new Vector2(pos.x - .5f, pos.y - .5f));
                if (values[i] == meter.Current) continue;
                values[i] = meter.Current;
                labels[i].color = values[i] > 0 ? Mint : PartVisualLibrary.IvoryInk;
                labels[i].text = $"秒伤  {values[i]:0.#}";
            }
        }
    }
}
