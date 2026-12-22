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
            var bold = AssetDatabase.LoadAssetAtPath<Font>(FontDir+"Common_Font_Baloo2Bold.ttf");
            var extra = AssetDatabase.LoadAssetAtPath<Font>(FontDir+"Common_Font_Baloo2ExtraBold.ttf");
            var labels = hud.GetComponentsInChildren<Text>();
            Require(labels.Length == 5 && bold && extra, "Expected five labels and both Baloo faces");
            foreach (var label in labels)
            {
                Require(label.font == (label == hud.PauseButton.targetGraphic ? bold : extra) &&
                        label.color == Color.white && label.GetComponent<Shadow>(),
                        "Unexpected typography on "+label.name);
            }
            Require(labels.Any(t=>t.text=="02:46") && labels.Any(t=>t.text=="76 / 100") &&
                    labels.Any(t=>t.text=="Lv. 3") && labels.Any(t=>t.text=="23 / 30"), "HUD value bindings");
            var bars = hud.GetComponentsInChildren<BattleHudBar>();
            Require(bars.Length == 3, "Expected three bars");
            foreach (var bar in bars)
            {
                var rt = (RectTransform)bar.transform;
                var track = bar.GetComponent<Image>();
                var mask = (RectTransform)rt.Find("Fill Mask");
                var fill = mask.Find("Fill").GetComponent<Image>();
                Require(mask.offsetMin == Vector2.zero && mask.offsetMax == Vector2.zero &&
                        fill.sprite == track.sprite && fill.material == track.material &&
                        ((Color32)track.color).Equals(new Color32(223,211,230,144)) &&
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
