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
        GameLanguage shownLanguage;
        readonly Text[] labels;
        readonly double[] values;
        double lastPeak = -1, lastTotal = -1, lastCurrent = -1;
        S.Core.GunRuntime shownGun;
        static readonly Color32 Mint = new(165, 234, 208, 255);

        internal PracticeRangeHud(RectTransform parent, BattleSession owner, PracticeRange practice, RectTransform prefab)
        {
            game = owner;
            range = practice;
            root = Object.Instantiate(prefab, parent, false);
            root.name = "靶场统计";
            var panel = root.Find("全场");
            weapon = panel.Find("Weapon").GetComponent<Text>();
            current = panel.Find("Current").GetComponent<Text>();
            record = panel.Find("Record").GetComponent<Text>();
            shortcuts = panel.Find("Shortcuts").GetComponent<Text>();
            labels = new Text[range.Targets.Length];
            values = new double[labels.Length];
            var template = root.Find("Target");
            for (int i = 0; i < labels.Length; i++)
            {
                var plate = Object.Instantiate(template, root, false);
                plate.name = "单靶 " + (i + 1);
                labels[i] = plate.GetComponentInChildren<Text>(true);
            }
        }

        internal void SetVisible(bool visible) => root.gameObject.SetActive(visible);

        internal void Refresh()
        {
            if (!game.Playing) return;
            if (shownLanguage != Loc.Current)
            {
                shownLanguage = Loc.Current;
                shownGun = null;
                shownSettings = null;
                lastCurrent = lastTotal = lastPeak = -1;
                LanguageFonts.Apply(shortcuts);
                LanguageFonts.Apply(weapon);
                LanguageFonts.Apply(current);
                LanguageFonts.Apply(record);
                for (int i = 0; i < labels.Length; i++)
                {
                    LanguageFonts.Apply(labels[i]);
                    values[i] = -1;
                }
            }
            if (shownSettings != GameSettings.Current)
            {
                shownSettings = GameSettings.Current;
                shortcuts.text = Loc.Format("practice.keys", GameSettings.Caption(GameAction.Bag),
                    GameSettings.Caption(GameAction.Cycle), GameSettings.Caption(GameAction.ResetStats));
            }
            if (shownGun != game.Gun)
            {
                shownGun = game.Gun;
                weapon.text = Loc.Format("practice.weapon", BattlePauseView.WeaponName(game.EquippedFrame));
            }
            double now = Time.timeAsDouble;
            var all = range.Combined;
            all.Advance(now);
            if (lastCurrent != all.Current)
            {
                lastCurrent = all.Current;
                current.text = Loc.Format("practice.total", lastCurrent);
            }
            if (lastPeak != all.Peak || lastTotal != all.Total)
            {
                lastPeak = all.Peak;
                lastTotal = all.Total;
                record.text = Loc.Format("practice.record", lastPeak, lastTotal);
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
                labels[i].text = Loc.Format("practice.dps", values[i]);
            }
        }
    }
}
