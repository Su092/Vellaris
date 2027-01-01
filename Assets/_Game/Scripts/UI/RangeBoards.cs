using System.Collections.Generic;
using S.AppServices;
using S.Battle;
using S.Battle.UI;
using S.Player;
using UnityEngine;
using UnityEngine.UI;
using static S.UI.RangeBoardUI;

namespace S.UI
{
    public sealed class RangeBoards : MonoBehaviour
    {
        internal enum Page { None, Builds, Ranking }

        [SerializeField] Transform builds, ranking;
        [SerializeField] Art art;
        [SerializeField, Min(.1f)] float reach = 3f;

        // In the panel prefab's local space +Z points out of the wall.
        static readonly Vector3 Face = new(0, .813f, .14f);
        static readonly Color32 Apricot = new(255, 185, 128, 255);
        static readonly Color32 Mint = new(132, 235, 229, 255);
        static readonly Color32 Chalk = new(241, 235, 255, 255);
        const int Places = 5;
        readonly Text[] names = new Text[Places], times = new Text[Places];
        readonly GameObject[] places = new GameObject[Places];
        Text[] choices;
        Image[] markers;
        Image activeMark;
        GameObject empty;
        BattleSession range;
        RangeBoardPanel panel;
        RangeBuild equipped;
        bool crayon;

        internal void Bind(BattleSession game)
        {
            range = game;
            art.digits = game.Hud.CounterFont;
            var left = Surface(builds, "board.builds", Apricot);
            choices = new Text[RangeBuild.All.Length];
            markers = new Image[choices.Length * 2];
            for (int i = 0; i < choices.Length; i++)
            {
                float y = 136 - i * 70;
                choices[i] = Label(left, "Build " + i, 104, y, 350, 69, 49, Chalk, TextAnchor.MiddleLeft,
                    "board." + RangeBuild.All[i].Id);
                markers[i * 2] = Picture(left, "Primary", -209, y, 72, null);
                markers[i * 2 + 1] = Picture(left, "Secondary", -134, y, 72, null);
            }
            activeMark = Picture(left, "Equipped", 245, 0, 38, art.star);
            activeMark.color = Apricot;
            var right = Surface(ranking, "board.scores", Mint);
            for (int i = 0; i < Places; i++)
            {
                var row = Box(right, "Place " + (i + 1), 0, 124 - i * 81, 566, 72);
                places[i] = row.gameObject;
                art.Counter(row, "Rank", -251, 0, 55, 65, 43, i == 0 ? Apricot : Mint).text = (i + 1).ToString();
                names[i] = Label(row, "Name", -93, 0, 250, 61, 43, Chalk, TextAnchor.MiddleLeft);
                times[i] = art.Counter(row, "Time", 158, 0, 233, 66, 44, i == 0 ? Apricot : Chalk, TextAnchor.MiddleRight);
            }
            empty = Box(right, "Empty", 0, -31, 550, 370).gameObject;
            art.Tide(empty.transform, 52, 207);
            Label(empty.transform, "Empty label", 0, -112, 540, 66, 41, Chalk, key: "challenge.empty");
            RefreshBuilds();
            ShowScores(ChallengeScores.Read());
        }

        RectTransform Surface(Transform anchor, string title, Color ink)
        {
            var root = Box(anchor, "Board summary", 0, 0, 620, 580);
            root.localPosition = Face;
            root.localRotation = Quaternion.Euler(0, 180, 0);
            root.localScale = Vector3.one * .002f;
            var canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = range.eyes;
            canvas.scaleFactor = .65f;
            Label(root, "Heading", 0, 220, 480, 84, 57, ink, key: title);
            var star = art.star;
            Picture(root, "Star L", -245, 220, 46, star).color = ink;
            Picture(root, "Star R", 245, 220, 46, star).color = ink;
            return root;
        }

        void RefreshBuilds()
        {
            crayon = PartVisualLibrary.CrayonIcons;
            activeMark.enabled = equipped != null;
            var library = range.Menus.PartVisuals;
            for (int i = 0; i < choices.Length; i++)
            {
                var build = RangeBuild.All[i];
                PartVisualLibrary.BindIcon(markers[i * 2], library, build.Primary.Cores[0]);
                PartVisualLibrary.BindIcon(markers[i * 2 + 1], library, build.Secondary.Cores[0]);
                choices[i].color = build == equipped ? Apricot : Chalk;
                if (build == equipped) activeMark.rectTransform.anchoredPosition =
                    new Vector2(245, choices[i].rectTransform.anchoredPosition.y);
            }
        }

        void ShowScores(List<ChallengeScores.Entry> scores)
        {
            empty.SetActive(scores.Count == 0);
            for (int i = 0; i < Places; i++)
            {
                places[i].SetActive(i < scores.Count);
                if (i >= scores.Count) continue;
                var score = scores[i];
                var name = new System.Globalization.StringInfo(score.nickname);
                names[i].text = name.LengthInTextElements > 6 ? name.SubstringByTextElements(0, 5) + "…" : score.nickname;
                SetCounter(times[i], ChallengeScores.Format(score.centiseconds));
            }
        }

        // Aim from the camera (including the shoulder offset), but measure reach and
        // occlusion from the player. Both the hint and the actual key use this test.
        internal Page AimedAt(Vector3 eye, Camera view)
        {
            if (!isActiveAndEnabled || !view || SceneLoadingView.IsLoading) return Page.None;
            var ray = view.ViewportPointToRay(new Vector3(.5f, .5f));
            var best = Page.None;
            float nearest = 1.02f;
            Test(builds, Page.Builds);
            Test(ranking, Page.Ranking);
            return best;

            void Test(Transform anchor, Page page)
            {
                var center = anchor.TransformPoint(Face);
                var delta = eye - center;
                if (delta.x * delta.x + delta.z * delta.z > reach * reach || Mathf.Abs(delta.y) > 1.6f ||
                    Vector3.Dot(delta, anchor.forward) <= 0f || Vector3.Dot(ray.direction, anchor.forward) > -.34f)
                    return;
                if (!new Plane(anchor.forward, center).Raycast(ray, out float distance)) return;
                Vector3 local = anchor.InverseTransformPoint(ray.GetPoint(distance)) - Face;
                if (Mathf.Abs(local.y) > 1.12f || Mathf.Abs(local.x) >= nearest) return;
                if (Physics.Linecast(eye, center, out var hit, BattleSession.MapMask, QueryTriggerInteraction.Ignore)
                    && !hit.transform.IsChildOf(anchor)) return;
                best = page;
                nearest = Mathf.Abs(local.x);
            }
        }

        internal void Open(Page page, LandscapeWalkTest walker)
        {
            panel ??= new RangeBoardPanel(walker, range, art);
            if (page == Page.Builds) panel.OpenBuilds();
            else
            {
                var scores = ChallengeScores.Read();
                ShowScores(scores);
                panel.OpenScores(scores);
            }
        }

        void LateUpdate()
        {
            if (!range) return;
            if (panel?.IsOpen == true) panel.InputStep();
            var current = RangeBuild.Equipped(range);
            if (current == equipped && crayon == PartVisualLibrary.CrayonIcons) return;
            equipped = current;
            RefreshBuilds();
        }

        void OnDisable() => panel?.Close();
    }
}
