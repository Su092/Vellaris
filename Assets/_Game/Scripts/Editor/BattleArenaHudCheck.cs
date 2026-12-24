using System;
using System.IO;
using System.Linq;
using S.Battle.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class BattleArenaHudCheck
{
    const string Root = "Assets/_Game/Res/UI/Prefabs/Battle_Prefab_ArenaHud.prefab";
    const string FontDir = "Assets/_Game/Res/Font/Common/";

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    static void CheckAimArcs(Image aim)
    {
        // Read the source alpha without enabling Read/Write on the shipped sprite.
        var texture = new Texture2D(2, 2);
        try
        {
            var bytes = File.ReadAllBytes(AssetDatabase.GetAssetPath(aim.sprite));
            Require(texture.LoadImage(bytes), "Could not decode the aim sprite");
            var pixels = texture.GetPixels32();
            int w = texture.width, h = texture.height;
            Require(aim.type == Image.Type.Sliced && aim.sprite.border.x > 0 && aim.sprite.border.z > 0,
                    "Arc spacing requires two fixed-width sprite edges");
            float pixelsPerUnit = aim.pixelsPerUnit * aim.pixelsPerUnitMultiplier;
            for (int side = 0; side < 2; side++)
            {
                int bottom = h, top = -1, middleInk = 0;
                for (int y = 0; y < h; y++)
                for (int x = side * w / 2; x < (side + 1) * w / 2; x++)
                {
                    if (pixels[y * w + x].a < 128) continue;
                    bottom = Mathf.Min(bottom, y);
                    top = Mathf.Max(top, y);
                    float fromEdge = Mathf.Min(x + .5f, w - x - .5f);
                    Require(fromEdge < (side == 0 ? aim.sprite.border.x : aim.sprite.border.z),
                            "Arc ink reached the stretchable center");
                    Require(aim.rectTransform.rect.width * .5f - fromEdge / pixelsPerUnit >= 23f,
                            "Side arcs should leave a wide central opening");
                    if (y == h / 2) middleInk++;
                }
                float height = (top - bottom + 1) * aim.rectTransform.rect.height / h;
                float thickness = middleInk / pixelsPerUnit;
                Require(height >= 15 && height <= 22 && thickness >= 1.5f && thickness <= 4f,
                        "Expected two short, thin side arcs");
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(texture); }
    }

    [MenuItem("Tools/Validation/Battle Arena HUD")]
    public static void Run()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root);
        Require(prefab, "Arena HUD prefab missing");
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            var hud = instance.GetComponent<BattleHudView>();
            Require(hud && !hud.BossBar.gameObject.activeSelf, "Boss bar should start hidden");
            var reticle = hud.transform.Find("Reticle").GetComponent<Image>();
            CheckAimArcs(reticle);
            var bindings = new SerializedObject(hud);
            var slots = bindings.FindProperty("slotIcons");
            Require(slots.arraySize == 3, "Expected three equipment slots");
            for (int i = 0; i < slots.arraySize; i++)
                Require(slots.GetArrayElementAtIndex(i).objectReferenceValue is Image, "Missing slot image " + i);
            var markers = bindings.FindProperty("markerTemplates");
            Require(markers.arraySize == 3, "Expected enemy, chest and upgrade markers");
            for (int i = 0; i < markers.arraySize; i++)
            {
                var marker = markers.GetArrayElementAtIndex(i).objectReferenceValue as Image;
                Require(marker && marker.sprite, "Missing minimap marker artwork at index " + i);
            }
            foreach (Transform stroke in reticle.transform)
                Require(stroke.GetComponent<Image>().sprite, "Missing hit marker artwork: " + stroke.name);
            hud.SetTime(166);
            hud.SetHealth(76, 100);
            hud.SetExperience(38, 100, 3);
            hud.SetAmmo(23, 30);
            hud.SetBoss(26, 100);
            Canvas.ForceUpdateCanvases();
            var face = AssetDatabase.LoadAssetAtPath<Font>(FontDir+"VellarisDigits.fontsettings");
            var labels = hud.GetComponentsInChildren<Text>();
            var pause = hud.PauseButton.image;
            var liquid = hud.PauseButton.transform.Find("Liquid").GetComponent<Image>();
            var glyph = hud.PauseButton.transform.Find("Glyph").GetComponent<Image>();
            Require(face && pause.sprite.name == "com_panel_start_4_0" &&
                    liquid.sprite.name == "com_panel_start_3_0" && !liquid.raycastTarget &&
                    glyph && glyph.sprite.name == "com_panel_start_2_0" && !glyph.raycastTarget,
                    "Missing HUD pause layers");
            Require(pause.transform.parent == hud.PauseButton.transform &&
                    liquid.transform.GetSiblingIndex() < pause.transform.GetSiblingIndex() &&
                    pause.transform.GetSiblingIndex() < glyph.transform.GetSiblingIndex(),
                    "Pause glass must draw between the liquid and glyph");
            foreach (string field in new[]{"timerText","healthText","bossText","levelText","ammoText","waterLabel"})
            {
                var label = bindings.FindProperty(field).objectReferenceValue as Text;
                Require(label && label.font == face && label.color == Color.white,
                        "Unexpected typography on " + field);
            }
            Require(labels.Any(t=>t.text=="02:46") && labels.Any(t=>t.text=="76 / 100") &&
                    labels.Any(t=>t.text=="Lv.3") && labels.Any(t=>t.text=="23/30"), "HUD value bindings");
            var boss = hud.BossBar.transform;
            var bossText = bindings.FindProperty("bossText").objectReferenceValue as Text;
            Require(bossText.transform.IsChildOf(boss) && bossText.text == "26 / 100", "Boss health value");
            var portraitMask = boss.Find("Portrait Mask").GetComponent<Image>();
            var portrait = portraitMask.transform.Find("Portrait").GetComponent<Image>();
            var frame = portraitMask.transform.Find("Frame").GetComponent<Image>();
            Require(portrait.sprite && !portrait.raycastTarget && !frame.raycastTarget &&
                    AssetDatabase.GetAssetPath(frame.sprite) == "Assets/_Game/Res/UI/inside/com_panel_touxiangkuang.png" &&
                    portraitMask.sprite == frame.sprite && !portraitMask.GetComponent<Mask>().showMaskGraphic &&
                    portraitMask.rectTransform.anchoredPosition.x + portraitMask.rectTransform.rect.xMax <= 0,
                    "Expected a framed portrait to the left of boss HP");
            var bars = hud.GetComponentsInChildren<BattleHudBar>();
            Require(bars.Length == 3, "Expected three bars");
            foreach (var bar in bars)
            {
                var rt = (RectTransform)bar.transform;
                var track = bar.GetComponent<Image>();
                var mask = (RectTransform)rt.Find("Fill Mask");
                var fill = mask.Find("Fill").GetComponent<Image>();
                Require(mask.offsetMin == Vector2.zero && mask.offsetMax == Vector2.zero &&
                        track.sprite.name == "com_loading_1_0" && mask.GetComponent<Image>().sprite == track.sprite &&
                        fill is BattleHudLiquid && fill.type == Image.Type.Sliced &&
                        fill.sprite.name == (bar.name.Contains("XPBar") ? "com_loading_2_0" : "com_loading_3_0") &&
                        !mask.GetComponent<Mask>().showMaskGraphic,
                        "Track and fill should have the same edge: "+bar.name);
                foreach (float value in new[]{0f,.01f,.5f,1f})
                {
                    bar.SetValue(value);
                    Require(fill.enabled == (value > 0) && (!fill.enabled ||
                            Mathf.Abs(fill.rectTransform.anchoredPosition.x - rt.rect.width*value)<.1f),
                            "Fill width mismatch on "+bar.name);
                }
            }
            hud.SetBoss(0,100);
            Require(!hud.BossBar.gameObject.activeSelf, "Defeated boss should hide");
            Require(!hud.GetComponentInChildren<RawImage>(true), "Review background in gameplay prefab");
            Debug.Log("BATTLE ARENA HUD PASS");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
