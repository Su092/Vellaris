using System;
using System.Collections.Generic;
using S.AppServices;
using S.Battle;
using S.Battle.UI;
using S.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Rack = S.UI.RangeWeaponView.Rack;
using static S.UI.RangeBoardUI;

namespace S.UI
{
    internal sealed class RangeRankingView
    {
        const int Rows = 6;
        const float RankX = -510, NameX = -239, MapX = 102, TimeX = 403;
        readonly RectTransform root, details;
        readonly GameObject empty, table, pages;
        readonly Button previous, next, close, back;
        readonly Text count, player, map, time, place, missing;
        readonly RangeScorePreview preview;
        readonly RangeWeaponView weapons;
        readonly BattleSession range;
        readonly Row[] rows = new Row[Rows];
        List<ChallengeScores.Entry> results;
        int page;
        Row selected, hovered;

        static string MapName(string id) =>
            id != null && id.Length == 5 && id.StartsWith("Map0", StringComparison.Ordinal)
                && id[4] >= '1' && id[4] <= '8' ? Loc.T($"challenge.map{id[4]}") : "—";

        sealed class Row
        {
            readonly Text place, nickname, map, time;
            readonly Image medal;
            internal readonly Button Button;
            internal readonly CanvasGroup Group;
            internal readonly float Y;
            internal ChallengeScores.Entry Score;
            internal Rack Primary, Secondary;
            internal int Rank;

            internal Row(RangeRankingView view, int index, Art art)
            {
                Y = 122 - 61 * index;
                var line = Box(view.table.transform, "Score " + index, 0, Y, 1190, 58);
                var ink = PartVisualLibrary.PlumInk;
                Group = line.gameObject.AddComponent<CanvasGroup>();
                var background = line.gameObject.AddComponent<Image>();
                background.sprite = art.tray;
                Button = line.gameObject.AddComponent<Button>();
                Button.targetGraphic = background;
                var colors = Button.colors;
                colors.normalColor = new Color(1, 1, 1, index % 2 == 0 ? .78f : 0f);
                colors.highlightedColor = colors.selectedColor = new Color32(255, 193, 207, 255);
                colors.pressedColor = new Color32(244, 163, 183, 255);
                colors.fadeDuration = .07f;
                Button.colors = colors;
                Button.onClick.AddListener(() => view.Inspect(this));
                var events = line.gameObject.AddComponent<EventTrigger>();
                void Listen(EventTriggerType type, bool show)
                {
                    var entry = new EventTrigger.Entry { eventID = type };
                    entry.callback.AddListener(_ => view.Hover(this, show));
                    events.triggers.Add(entry);
                }
                Listen(EventTriggerType.PointerEnter, true);
                Listen(EventTriggerType.PointerExit, false);
                Listen(EventTriggerType.Select, true);
                Listen(EventTriggerType.Deselect, false);

                medal = Picture(line, "Medal", -563, 0, 36, art.star);
                place = art.Counter(line, "Rank", RankX, 0, 85, 53, 31, ink);
                nickname = Label(line, "Name", NameX, 0, 390, 50, 28, ink);
                map = Label(line, "Map", MapX, 0, 262, 50, 26, ink);
                time = art.Counter(line, "Time", TimeX, 0, 248, 50, 31, ink);
                Label(line, "Open", 551, 0, 45, 46, 24, PartVisualLibrary.RoseInk).text = ">";
            }

            internal void Bind(int index, ChallengeScores.Entry score, BattleSession game)
            {
                Score = score;
                Button.gameObject.SetActive(score != null);
                Primary = Secondary = default;
                if (score == null) return;
                medal.enabled = index < 3;
                medal.color = index == 0 ? new Color32(255, 185, 64, 255) :
                    index == 1 ? new Color32(174, 198, 233, 255) : new Color32(229, 141, 99, 255);
                Rank = index + 1;
                SetCounter(place, Rank.ToString());
                nickname.text = score.nickname;
                SetCounter(time, ChallengeScores.Format(score.centiseconds));
                map.text = MapName(score.mapId);

                // Old scores have no snapshot. Never substitute the player's current build.
                if (score.weapons == null) return;
                foreach (var weapon in score.weapons)
                {
                    var saved = weapon.rack;
                    if (saved == null || saved.Length == 0 || saved.Length > game.Run.Equipment.Length ||
                        !Array.Exists(game.Menus.WeaponChoices, w => w && w.Frame == weapon.frame) ||
                        Array.Exists(saved, item => item.level < 0 || item.level > ItemFusion.MaxLevel ||
                            item.inheritedLevel < 0 || item.inheritedLevel > ItemFusion.MaxLevel ||
                            item.inherited != default && item.inheritedLevel == 0)) continue;
                    var copy = new ChainItem[saved.Length];
                    try { BattleSession.Item.Restore(saved, copy); }
                    catch (InvalidOperationException) { continue; }
                    if (Primary.Items == null) Primary = new Rack(weapon.frame, copy);
                    else { Secondary = new Rack(weapon.frame, copy); break; }
                }
            }
        }

        internal RangeRankingView(Transform parent, Button template, Art art, Button close, BattleSession game)
        {
            this.close = close;
            range = game;
            root = Box(parent, "Ranking", 0, 0, 1420, 800);
            root.gameObject.SetActive(false);
            var ink = PartVisualLibrary.PlumInk;
            var accent = PartVisualLibrary.RoseInk;
            Label(root, "Title", -404, 286, 395, 64, 42, ink, TextAnchor.MiddleLeft, "board.scores");
            empty = Box(root, "Empty", 0, -10, 1110, 460).gameObject;
            art.Tide(empty.transform, 88, 220);
            Label(empty.transform, "Message", 0, -89, 930, 64, 38, ink, key: "challenge.empty");
            Label(empty.transform, "How to play", 0, -155, 1050, 56, 26, accent, key: "board.first");
            table = Box(root, "Table", 0, 0, 1200, 490).gameObject;
            void Heading(float x, string key) =>
                Label(table.transform, key, x, 190, 254, 47, 25, accent, key: key);
            Heading(RankX, "board.rank");
            Heading(NameX, "challenge.nickname");
            Heading(MapX, "board.map");
            Heading(TimeX, "challenge.time");
            for (int i = 0; i < Rows; i++) rows[i] = new Row(this, i, art);
            pages = Box(root, "Pages", 0, -272, 850, 80).gameObject;
            previous = Action(pages.transform, template, "Previous", "common.previous", -215, 0, .91f);
            next = Action(pages.transform, template, "Next", "common.next", 215, 0, .91f);
            count = art.Counter(pages.transform, "Page", 0, 0, 212, 50, 26, ink);
            previous.onClick.AddListener(() => Show(page - 1));
            next.onClick.AddListener(() => Show(page + 1));
            preview = new RangeScorePreview(root, game, art);

            details = Box(parent, "Score details", 0, 0, 1420, 800);
            details.gameObject.SetActive(false);
            Label(details, "Title", -488, 286, 232, 65, 40, ink, TextAnchor.MiddleLeft, "board.gear");
            Label(details, "Place", -340, 285, 91, 56, 24, accent, key: "board.rank");
            place = art.Counter(details, "Rank", -257, 285, 74, 56, 29, ink);
            player = Label(details, "Name", -61, 285, 295, 57, 32, ink);
            map = Label(details, "Map", 201, 285, 200, 56, 25, accent);
            time = art.Counter(details, "Time", 427, 285, 222, 56, 29, ink);
            missing = Label(details, "Empty", 0, 0, 900, 65, 35, accent, key: "board.noGear");
            back = Action(details, template, "Back", "common.back", 0, -268, 1.02f);
            back.onClick.AddListener(() => Back());
            weapons = new RangeWeaponView(details, game, art, 0, 118, -96, 1.22f);
        }

        internal void Open(List<ChallengeScores.Entry> scores)
        {
            results = scores;
            root.gameObject.SetActive(true);
            empty.SetActive(results.Count == 0);
            table.SetActive(results.Count > 0);
            pages.SetActive(results.Count > Rows);
            Show(0);
        }

        void Show(int index)
        {
            HidePreview();
            int last = Mathf.Max(0, (results.Count - 1) / Rows);
            page = Mathf.Clamp(index, 0, last);
            previous.interactable = page > 0;
            next.interactable = page < last;
            SetCounter(count, $"{page + 1} / {last + 1}");
            for (int i = 0; i < Rows; i++)
            {
                int rank = page * Rows + i;
                rows[i].Bind(rank, rank < results.Count ? results[rank] : null, range);
            }
            MenuNavigation.Open(results.Count > 0 ? rows[0].Button : close);
        }

        void Hover(Row row, bool show)
        {
            if (show && row.Score != null && root.gameObject.activeInHierarchy)
            {
                hovered = row;
                preview.Show(row.Y, row.Primary, row.Secondary);
                // Keep hit areas in place, but do not leave clipped medals at the rounded corners.
                foreach (var line in rows) line.Group.alpha = preview.Covers(line.Y) ? 0f : 1f;
            }
            else if (hovered == row) HidePreview();
        }

        void HidePreview()
        {
            hovered = null;
            preview.Hide();
            foreach (var line in rows) line.Group.alpha = 1f;
        }

        void Inspect(Row row)
        {
            if (!root.gameObject.activeInHierarchy || row.Score == null) return;
            selected = row;
            HidePreview();
            root.gameObject.SetActive(false);
            SetCounter(place, row.Rank.ToString());
            player.text = row.Score.nickname;
            map.text = MapName(row.Score.mapId);
            SetCounter(time, ChallengeScores.Format(row.Score.centiseconds));
            bool saved = row.Primary.Items != null;
            missing.gameObject.SetActive(!saved);
            details.gameObject.SetActive(true);
            weapons.Show(row.Primary, row.Secondary);
            MenuNavigation.Open(back);
        }

        internal bool Back()
        {
            if (!details.gameObject.activeSelf) return false;
            details.gameObject.SetActive(false);
            root.gameObject.SetActive(true);
            MenuNavigation.Open(selected.Button);
            return true;
        }

        internal void Hide()
        {
            HidePreview();
            selected = null;
            details.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
            results = null;
        }
    }
}
