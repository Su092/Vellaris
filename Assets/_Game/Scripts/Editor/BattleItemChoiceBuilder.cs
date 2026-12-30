using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using S.Battle;
using S.Battle.UI;
using S.Core;
using S.UI;

[InitializeOnLoad]
public static class BattleItemChoiceBuilder
{
    const string CardTexPath = "Assets/_Game/Res/UI/Common/com_board_Card.png";
    const string BarTexPath = "Assets/_Game/Res/UI/Common/com_bar_Rarity.png";
    const string CircleTexPath = "Assets/_Game/Res/UI/Common/com_board_Circle.png";
    const string WashMatPath = "Assets/_Game/Res/UI/Common/com_mat_Wash.mat";
    const string FontCnPath = "Assets/_Game/Res/Font/Common/Common_Font_HowsenLiuFangrunBold.ttf";
    const string FontLatinPath = "Assets/_Game/Res/Font/Common/Common_Font_Baloo2ExtraBold.ttf";
    const string PrefabPath = "Assets/_Game/Res/UI/Prefabs/Battle_Prefab_ItemChoice.prefab";
    const string HudPrefabPath = "Assets/_Game/Res/UI/Prefabs/Battle_Prefab_ArenaHud.prefab";
    internal const string IconDir = "Assets/_Game/Res/UI/Common/Icon/";

    internal static string PartIconPath(string key, bool crayon = false) =>
        IconDir + (crayon ? "Crayon/" : "") + key + ".png";

    // Rebuild only the icon references, leaving layout and animation overrides intact.
    [MenuItem("Tools/UI/Sync Item Choice Icons")]
    public static void SyncIcons()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        SyncImportedIcons();
    }

    internal static void SyncImportedIcons()
    {
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var so = new SerializedObject(root.GetComponent<BattleItemChoiceView>());
            BindIcons(so);
            if (so.ApplyModifiedPropertiesWithoutUndo())
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static void BindIcons(SerializedObject so)
    {
        var db = S.Core.Balance.GameDataCatalog.Current;
        var icons = so.FindProperty("iconBindings");
        icons.arraySize = db.AvailableParts.Count;
        for (int i = 0; i < icons.arraySize; ++i)
        {
            var part = db.AvailableParts[i];
            string key = db.GetPart(part).IconKey;
            var entry = icons.GetArrayElementAtIndex(i);
            entry.FindPropertyRelative("part").intValue = (int)part;
            entry.FindPropertyRelative("icon").objectReferenceValue = LoadPartIcon(key, false);
            entry.FindPropertyRelative("crayonIcon").objectReferenceValue = LoadPartIcon(key, true);
        }
    }

    static Sprite LoadPartIcon(string key, bool crayon)
    {
        string path = PartIconPath(key, crayon);
        if (!File.Exists(path)) return null;
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!importer) throw new InvalidOperationException($"Cannot import {path}");
        if (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single)
            ConfigureSprite(path, Vector4.zero);
        var sprite = LoadSprite(path);
        if (!sprite || sprite.name != key) throw new InvalidOperationException($"Expected a single sprite named {key} at {path}");
        return sprite;
    }

    static BattleItemChoiceBuilder()
    {
        if (Application.isBatchMode) return;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!File.Exists(PrefabPath))
                BuildAndWire();
        };
    }

    [MenuItem("Tools/UI/Build Item Choice Prefab")]
    public static void BuildAndWire()
    {
        // The authored screen carries serialized links which the legacy generator cannot reconstruct.
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath))
        {
            AssetDatabase.OpenAsset(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            return;
        }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        ConfigureSprite(CardTexPath, new Vector4(80, 80, 80, 80));
        ConfigureSprite(BarTexPath, new Vector4(22, 0, 22, 0));
        ConfigureSprite(CircleTexPath, Vector4.zero);

        var cardSprite = LoadSprite(CardTexPath);
        var barSprite = LoadSprite(BarTexPath);
        var ranks = (PartRarity[])Enum.GetValues(typeof(PartRarity));
        var frames = Array.ConvertAll(ranks, rank => LoadSprite($"Assets/_Game/Res/UI/Common/com_board_FrameCrescent{rank}.png"));
        var star = LoadSprite(IconDir + "com_icon_ItemSpark.png");
        var crystal = LoadSprite(IconDir + "com_icon_AmmoCrystal.png");
        var weaponMark = LoadSprite(IconDir + "com_icon_WeaponMark.png");
        var circleSprite = LoadSprite(CircleTexPath);
        var washMat = AssetDatabase.LoadAssetAtPath<Material>(WashMatPath);
        var fontCn = AssetDatabase.LoadAssetAtPath<Font>(FontCnPath);
        var fontLatin = AssetDatabase.LoadAssetAtPath<Font>(FontLatinPath);

        if (!cardSprite || !barSprite || Array.Exists(frames, frame => !frame) || !star || !crystal || !weaponMark || !circleSprite || !washMat || !fontCn || !fontLatin)
            throw new InvalidOperationException("Missing required UI assets for Battle_Prefab_ItemChoice.");

        var root = new GameObject("Battle_Prefab_ItemChoice", typeof(RectTransform), typeof(BattleItemChoiceView));
        var rootRt = root.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;
        rootRt.pivot = new Vector2(0.5f, 0.5f);

        float[] cardXs = { -424f, 0f, 424f };
        const float cardY = 54f;
        const float cardW = 344f;
        const float cardH = 510f;

        var dim = CreateRect("Backdrop", root.transform, Vector2.zero, Vector2.zero).AddComponent<Image>();
        dim.rectTransform.anchorMin = Vector2.zero;
        dim.rectTransform.anchorMax = Vector2.one;
        dim.rectTransform.sizeDelta = Vector2.zero;
        dim.color = new Color32(48, 27, 48, 86);

        var title = CreateRect("Title", root.transform, new Vector2(0, 374), new Vector2(560, 76)).AddComponent<Text>();
        title.font = fontCn;
        title.fontSize = 44;
        title.text = "选择一项升级";
        title.alignment = TextAnchor.MiddleCenter;
        title.color = BattleItemChoiceView.IvoryInk;
        title.raycastTarget = false;
        AddShadow(title, new Color32(70, 34, 63, 160), 3f);

        var cards = new BattleItemChoiceView.CardSlot[3];
        for (int i = 0; i < 3; i++)
        {
            cards[i] = BuildCard(root.transform, $"Card_{i}", new Vector2(cardXs[i], cardY),
                new Vector2(cardW, cardH), cardSprite, frames[(int)PartRarity.Rare], star, circleSprite, washMat, fontCn, fontLatin);
        }

        // Bag full notice
        var bagFullGo = CreateRect("BagFullNotice", root.transform, new Vector2(0f, -264f), new Vector2(460f, 36f));
        var bagFullText = bagFullGo.AddComponent<Text>();
        bagFullText.font = fontCn;
        bagFullText.fontSize = 22;
        bagFullText.alignment = TextAnchor.MiddleCenter;
        bagFullText.color = BattleItemChoiceView.IvoryInk;
        int bagCapacity = S.Core.Balance.GameDataCatalog.Current.Economy.BagCapacity;
        bagFullText.text = $"背包已满（{bagCapacity}/{bagCapacity}）";
        bagFullText.raycastTarget = false;
        bagFullGo.SetActive(false);

        // Skip button (styled with same 9-slice pill & HP wash)
        var skipGo = CreateRect("SkipButton", root.transform, new Vector2(0f, -314f), new Vector2(200f, 54f));
        var skipImg = skipGo.AddComponent<StartMenuButtonSurface>();
        skipImg.sprite = barSprite;
        skipImg.type = Image.Type.Sliced;
        skipImg.pixelsPerUnitMultiplier = 1f;
        skipImg.material = washMat;
        skipImg.color = new Color32(255, 239, 229, 245);
        AddShadow(skipImg, new Color32(74, 40, 65, 90), 3f);
        var skipBtn = skipGo.AddComponent<WaveButton>();
        skipBtn.targetGraphic = skipImg;
        var skipColors = skipBtn.colors;
        skipColors.normalColor = Color.white;
        skipColors.highlightedColor = new Color(1.06f, 1.06f, 1.06f, 1f);
        skipColors.pressedColor = new Color(0.9f, 0.88f, 0.94f, 1f);
        skipBtn.colors = skipColors;

        var skipLabelGo = CreateRect("Label", skipGo.transform, Vector2.zero, new Vector2(160f, 40f));
        var skipLabel = skipLabelGo.AddComponent<Text>();
        skipLabel.font = fontCn;
        skipLabel.fontSize = 24;
        skipLabel.alignment = TextAnchor.MiddleCenter;
        skipLabel.color = BattleItemChoiceView.PlumInk;
        skipLabel.text = "跳过";
        skipLabel.raycastTarget = false;

        // Legacy dynamic Text rasterizes at fontSize * canvas.scaleFactor. Sample twice
        // as many glyph pixels while keeping the same layout and screen-space size.
        const int sampling = PartCardBinder.TextSampling;
        foreach (var label in root.GetComponentsInChildren<Text>(true))
        {
            label.fontSize *= sampling;
            if (label.resizeTextForBestFit)
            {
                label.resizeTextMaxSize *= sampling;
                label.resizeTextMinSize *= sampling;
            }
            label.rectTransform.sizeDelta *= sampling;
            label.rectTransform.localScale /= sampling;
            foreach (var shadow in label.GetComponents<Shadow>())
                shadow.effectDistance *= sampling;
        }
        // Bind serialized fields on BattleItemChoiceView
        var view = root.GetComponent<BattleItemChoiceView>();
        var so = new SerializedObject(view);
        var cardsProp = so.FindProperty("cards");
        cardsProp.arraySize = 3;
        for (int i = 0; i < 3; i++)
        {
            var el = cardsProp.GetArrayElementAtIndex(i);
            el.FindPropertyRelative("root").objectReferenceValue = cards[i].root;
            el.FindPropertyRelative("button").objectReferenceValue = cards[i].button;
            el.FindPropertyRelative("cardBase").objectReferenceValue = cards[i].cardBase;
            var marks = el.FindPropertyRelative("rarityMarks");
            marks.arraySize = cards[i].rarityMarks.Length;
            for (int m = 0; m < marks.arraySize; m++)
                marks.GetArrayElementAtIndex(m).objectReferenceValue = cards[i].rarityMarks[m];
            el.FindPropertyRelative("iconFrame").objectReferenceValue = cards[i].iconFrame;
            el.FindPropertyRelative("iconImage").objectReferenceValue = cards[i].iconImage;
            el.FindPropertyRelative("levelText").objectReferenceValue = cards[i].levelText;
            el.FindPropertyRelative("nameText").objectReferenceValue = cards[i].nameText;
            var dotsProp = el.FindPropertyRelative("scopeDots");
            dotsProp.arraySize = cards[i].scopeDots.Length;
            for (int d = 0; d < cards[i].scopeDots.Length; d++)
                dotsProp.GetArrayElementAtIndex(d).objectReferenceValue = cards[i].scopeDots[d];
            el.FindPropertyRelative("tagText").objectReferenceValue = cards[i].tagText;
            el.FindPropertyRelative("descText").objectReferenceValue = cards[i].descText;
        }
        so.FindProperty("bagFullText").objectReferenceValue = bagFullText;
        so.FindProperty("skipButton").objectReferenceValue = skipBtn;

        var frameProp = so.FindProperty("rarityFrames");
        frameProp.arraySize = frames.Length;
        for (int i = 0; i < frames.Length; i++)
            frameProp.GetArrayElementAtIndex(i).objectReferenceValue = frames[i];
        so.FindProperty("starMark").objectReferenceValue = star;
        so.FindProperty("ammoMark").objectReferenceValue = crystal;
        so.FindProperty("weaponMark").objectReferenceValue = weaponMark;

        BindIcons(so);
        so.ApplyModifiedPropertiesWithoutUndo();

        var savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        UnityEngine.Object.DestroyImmediate(root);
        if (!savedPrefab) throw new InvalidOperationException("Failed to save " + PrefabPath);

        // Wire nested prefab into Battle_Prefab_ArenaHud.prefab
        var hudRoot = PrefabUtility.LoadPrefabContents(HudPrefabPath);
        try
        {
            var existing = hudRoot.transform.Find("Battle_Prefab_ItemChoice");
            if (existing) UnityEngine.Object.DestroyImmediate(existing.gameObject);

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(savedPrefab, hudRoot.transform);
            inst.name = "Battle_Prefab_ItemChoice";
            inst.transform.SetAsLastSibling();
            inst.SetActive(false);

            var menus = hudRoot.GetComponent<BattleMenus>();
            if (!menus) throw new InvalidOperationException("BattleMenus missing on Battle_Prefab_ArenaHud.");
            var menusSo = new SerializedObject(menus);
            menusSo.FindProperty("itemChoice").objectReferenceValue = inst.GetComponent<BattleItemChoiceView>();
            menusSo.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(hudRoot, HudPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(hudRoot);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Debug.Log("ITEM CHOICE PREFAB BUILD PASS");
    }

    static BattleItemChoiceView.CardSlot BuildCard(Transform parent, string name, Vector2 pos, Vector2 size,
        Sprite cardSprite, Sprite frameSprite, Sprite star, Sprite circleSprite,
        Material washMat, Font fontCn, Font fontLatin)
    {
        var cardGo = CreateRect(name, parent, pos, size);
        var cardBase = cardGo.AddComponent<StartMenuButtonSurface>();
        cardBase.sprite = cardSprite;
        cardBase.type = Image.Type.Sliced;
        cardBase.pixelsPerUnitMultiplier = 2f;
        cardBase.material = washMat;
        cardBase.color = BattleItemChoiceView.CardBaseColor;

        AddShadow(cardBase, new Color32(77, 40, 65, 70), 5f);

        var button = cardGo.AddComponent<WaveButton>();
        button.targetGraphic = cardBase;
        var colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.06f, 1.06f, 1.06f, 1f);
        colors.pressedColor = new Color(0.92f, 0.9f, 0.96f, 1f);
        colors.disabledColor = new Color(0.8f, 0.8f, 0.8f, 0.65f);
        button.colors = colors;

        // Original painted crescent frame
        var frameGo = CreateRect("IconFrame", cardGo.transform, new Vector2(0f, 148f), new Vector2(166f, 166f));
        var iconFrame = frameGo.AddComponent<Image>();
        iconFrame.sprite = frameSprite;
        iconFrame.color = BattleItemChoiceView.FrameTint(PartRarity.Rare);
        iconFrame.raycastTarget = false;

        // Part icon
        var iconGo = CreateRect("Icon", cardGo.transform, new Vector2(0f, 148f), new Vector2(128f, 128f));
        var iconImage = iconGo.AddComponent<Image>();
        iconImage.preserveAspect = true;
        iconImage.raycastTarget = false;

        // Level Roman numeral overlapping bottom of circle
        var lvlGo = CreateRect("Level", cardGo.transform, new Vector2(0f, 72f), new Vector2(120f, 54f));
        var levelText = lvlGo.AddComponent<Text>();
        levelText.font = fontLatin;
        levelText.fontSize = 32;
        levelText.alignment = TextAnchor.MiddleCenter;
        levelText.color = BattleItemChoiceView.PlumInk;
        levelText.text = "I";
        levelText.raycastTarget = false;
        var lvlOutline = lvlGo.AddComponent<Outline>();
        lvlOutline.effectColor = BattleItemChoiceView.IvoryInk;
        lvlOutline.effectDistance = new Vector2(2f, -2f);

        // Part name
        var nameGo = CreateRect("Name", cardGo.transform, new Vector2(0f, 22f), new Vector2(280f, 48f));
        var nameText = nameGo.AddComponent<Text>();
        nameText.font = fontCn;
        nameText.fontSize = 34;
        nameText.alignment = TextAnchor.MiddleCenter;
        nameText.color = BattleItemChoiceView.PlumInk;
        nameText.text = "配件名称";
        nameText.raycastTarget = false;

        // Scope dots container (HorizontalLayoutGroup centered)
        var dotsGo = CreateRect("ScopeDots", cardGo.transform, new Vector2(0f, -22f), new Vector2(160f, 24f));
        var hlg = dotsGo.AddComponent<HorizontalLayoutGroup>();
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.spacing = 9f;
        hlg.childControlWidth = false;
        hlg.childControlHeight = false;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        var dots = new Image[5];
        for (int d = 0; d < 5; d++)
        {
            var dotGo = CreateRect($"Dot_{d}", dotsGo.transform, Vector2.zero, new Vector2(12f, 12f));
            var dotImg = dotGo.AddComponent<Image>();
            dotImg.sprite = circleSprite;
            dotImg.color = d == 2 ? (Color)BattleItemChoiceView.PlumInk : (Color)BattleItemChoiceView.DotActiveColor;
            dotImg.raycastTarget = false;
            dots[d] = dotImg;
        }

        // Tag
        var tagGo = CreateRect("Tag", cardGo.transform, new Vector2(0f, -49f), new Vector2(280f, 36f));
        var tagText = tagGo.AddComponent<Text>();
        tagText.font = fontCn;
        tagText.fontSize = 21;
        tagText.alignment = TextAnchor.MiddleCenter;
        tagText.color = BattleItemChoiceView.RoseInk;
        tagText.text = "范围 · 强化";
        tagText.raycastTarget = false;

        // Description (left-aligned)
        var descGo = CreateRect("Description", cardGo.transform, new Vector2(0f, -139f), new Vector2(292f, 136f));
        var descText = descGo.AddComponent<Text>();
        descText.font = fontCn;
        descText.fontSize = 23;
        descText.lineSpacing = 1.08f;
        descText.alignment = TextAnchor.UpperLeft;
        descText.horizontalOverflow = HorizontalWrapMode.Wrap;
        descText.verticalOverflow = VerticalWrapMode.Overflow;
        descText.color = BattleItemChoiceView.PlumInk;
        descText.text = "效果描述";
        descText.raycastTarget = false;

        var effect = UnityEngine.Object.Instantiate(descText, cardGo.transform, false);
        effect.name = "Weapon Effect";
        effect.rectTransform.anchoredPosition = new Vector2(0f, -184f);
        effect.rectTransform.sizeDelta = new Vector2(324f, 82f);
        effect.alignment = TextAnchor.MiddleCenter;
        effect.resizeTextForBestFit = true;
        effect.resizeTextMinSize = 14;
        effect.resizeTextMaxSize = effect.fontSize = 22;
        effect.gameObject.SetActive(false);

        var badge = CreateRect("RarityBadge", cardGo.transform, new Vector2(0f, -221f), new Vector2(104f, 32f));
        var marks = new Image[4];
        for (int i = 0; i < marks.Length; i++)
        {
            var mark = CreateRect($"Mark_{i}", badge.transform, new Vector2((i - 1) * 22f, 0f),
                new Vector2(20f, 20f)).AddComponent<Image>();
            mark.sprite = star;
            mark.material = washMat;
            mark.preserveAspect = true;
            mark.raycastTarget = false;
            mark.color = BattleItemChoiceView.RarityColor(PartRarity.Rare);
            mark.gameObject.SetActive(i < 3);
            marks[i] = mark;
        }

        return new BattleItemChoiceView.CardSlot
        {
            root = cardGo,
            button = button,
            cardBase = cardBase,
            rarityMarks = marks,
            iconFrame = iconFrame,
            iconImage = iconImage,
            levelText = levelText,
            nameText = nameText,
            scopeDots = dots,
            tagText = tagText,
            descText = descText,
            weaponEffect = effect,
        };
    }

    static void AddShadow(Graphic graphic, Color color, float distance)
    {
        var shadow = graphic.gameObject.AddComponent<Shadow>();
        shadow.effectColor = color;
        shadow.effectDistance = new Vector2(0f, -distance);
    }

    static GameObject CreateRect(string name, Transform parent, Vector2 anchoredPos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
        return go;
    }

    static void ConfigureSprite(string path, Vector4 border)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (!importer) throw new InvalidOperationException("TextureImporter not found: " + path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.spriteBorder = border;
        importer.SaveAndReimport();
    }

    static Sprite LoadSprite(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(path);

    internal static bool ShowsNoIcon(Image image)
    {
        return !image || (!image.enabled && !image.sprite && !image.transform.Find("Part ID"));
    }

    internal static bool ShowsIcon(Image image, Part part)
    {
        if (!image || image.transform.Find("Part ID")) return false;
        string key = S.Core.Balance.GameDataCatalog.Current.GetPart(part).IconKey;
        string path = PartIconPath(key, PartVisualLibrary.CrayonIcons);
        if (!File.Exists(path)) path = PartIconPath(key, !PartVisualLibrary.CrayonIcons);
        if (!File.Exists(path)) return image.enabled && image.sprite &&
            image.sprite == LoadSprite("Assets/_Game/Res/UI/Lettering/Bloom.png");
        return image.enabled && image.sprite && image.sprite.name == key && image.sprite == LoadSprite(path);
    }

    // Play-mode verification entry point (survives domain reload via SessionState)
    const string ScenePath = "Assets/_Game/Res/Scene/Arena/Arena_Scene_Map01.unity";
    const string VerifyArmed = "BattleItemChoiceBuilder.VerifyRunning";
    static IEnumerator routine;
    static double deadline;

    public static void VerifyPlayMode()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(VerifyArmed, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void RegisterVerify() => EditorApplication.update += VerifyTick;

    static void VerifyTick()
    {
        if (!SessionState.GetBool(VerifyArmed, false) || !Application.isPlaying) return;
        try
        {
            if (routine == null)
            {
                deadline = EditorApplication.timeSinceStartup + 30;
                routine = VerifyRoutine();
            }
            Require(EditorApplication.timeSinceStartup < deadline, "Timed out waiting for ItemChoice verification");
            if (routine.MoveNext()) return;
            Debug.Log("ITEM CHOICE PLAY PASS");
            SessionState.SetBool(VerifyArmed, false);
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            SessionState.SetBool(VerifyArmed, false);
            EditorApplication.Exit(1);
        }
    }

    static IEnumerator VerifyRoutine()
    {
        // Sample the short card entrance at a fixed frame interval, even on a busy build host.
        Time.captureDeltaTime = 1f / 60f;
        yield return null;
        BattleSession game = null;
        while (!(game = UnityEngine.Object.FindAnyObjectByType<BattleSession>())) yield return null;
        BattleHudView hud = null;
        while (!(hud = UnityEngine.Object.FindAnyObjectByType<BattleHudView>())) yield return null;

        var choice = hud.GetComponentInChildren<BattleItemChoiceView>(true);
        Require(choice != null, "BattleItemChoiceView missing on ArenaHud instance");
        Require(!choice.Showing, "ItemChoice should be hidden during gameplay");

        var card0 = (RectTransform)choice.transform.Find("Card_0");
        var card1 = (RectTransform)choice.transform.Find("Card_1");
        var card2 = (RectTransform)choice.transform.Find("Card_2");
        Require(card0 && card1 && card2, "All 3 card transforms must exist");
        Vector3 home0 = card0.anchoredPosition3D;
        Vector3 home1 = card1.anchoredPosition3D;
        Vector3 home2 = card2.anchoredPosition3D;
        var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        var skipBtn = choice.transform.Find("SkipButton").GetComponent<Button>();
        int storedBefore = Array.FindAll(game.Run.Bag, item => item != null).Length;

        game.Collect(game.Run.Need);
        yield return null;
        Require(game.Screen == ScreenState.Upgrade && choice.Showing, "ItemChoice did not open on level-up");
        Require(Time.timeScale == 0f, "Reward motion must run with gameplay paused");
        Require(card0.gameObject.activeSelf && card1.gameObject.activeSelf && card2.gameObject.activeSelf,
            "All 3 cards should be active");
        Require(card0.anchoredPosition.y < home0.y && card0.anchoredPosition.x > home0.x
            && card2.anchoredPosition.x < home2.x, "Cards must enter from the bottom center");
        Require(!card0.GetComponent<CanvasGroup>().blocksRaycasts, "Entrance should block card clicks");
        ExecuteEvents.Execute(card0.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        Require(game.Run.Pending == 1 && !game.Playing, "Entrance click must not commit a reward");

        var badge = card0.Find("RarityBadge");
        var rank = BattleItemChoiceView.GetInfo(game.Offers[0]).Rarity;
        int markCount = rank == PartRarity.Ammo ? 1 : (int)rank + 1;
        Require(badge && badge.GetComponentsInChildren<Image>().Length == markCount, "Wrong rarity marks");
        Require(card0.Find("IconFrame").GetComponent<Image>().sprite.name.Contains(rank.ToString()), "Wrong crescent frame");
        var iconImg = card0.Find("Icon").GetComponent<Image>();
        Require(ShowsIcon(iconImg, game.Offers[0]), "Card_0 part art does not match its offer");
        while (!card2.GetComponent<CanvasGroup>().blocksRaycasts) yield return null;
        var glass = card0.GetComponent<Button>().image;
        var floatStart = card0.anchoredPosition3D;
        var liquid = card0.Find("Liquid").GetComponent<Image>();
        Require(glass.sprite.name.StartsWith("com_panel_xuanzhe_1") &&
            liquid.sprite.name.StartsWith("com_panel_xuanzhe_2") && !liquid.raycastTarget,
            "Choice card needs separate glass and liquid");
        Canvas.ForceUpdateCanvases();
        Vector3[] Vertices(Image image) => image.canvasRenderer.GetMesh().vertices;
        var glassStart = Vertices(glass);
        var liquidStart = Vertices(liquid);
        // The whole card moves, but the glass mesh must stay rigid in local space.
        void CheckGlass()
        {
            Canvas.ForceUpdateCanvases();
            Require(glassStart.Length == 4 && glassStart.SequenceEqual(Vertices(glass)),
                "Only the liquid should ripple inside the moving card");
        }
        float until = Time.unscaledTime + 0.25f;
        var heights = new HashSet<float>();
        while (Time.unscaledTime < until)
        {
            heights.Add(card0.anchoredPosition.y);
            yield return null;
        }
        Require(heights.Count >= 10, $"Expected smooth subpixel float, got {heights.Count} distinct heights in 0.25s");
        CheckGlass();
        Require(Mathf.Abs(floatStart.y - card0.anchoredPosition.y) > 0.1f &&
                Mathf.Approximately(card0.anchoredPosition.x, home0.x) &&
                Vector3.Distance(home0, card0.anchoredPosition3D) < 15f,
            "Idle cards should float vertically while paused");
        Require(liquidStart.Length > 4 && !liquidStart.SequenceEqual(Vertices(liquid)),
            "Choice liquid should flow while paused");
        var liquidNow = Vertices(liquid);
        for (int i = 0; i < liquidStart.Length; i += 2)
            Require(liquidNow[i] == liquidStart[i], "Card liquid base must stay anchored");
        ExecuteEvents.Execute(card0.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
        yield return null;
        CheckGlass();

        var icon = iconImg.rectTransform;
        var droplet = (RectTransform)card0.Find("Droplet");
        Require(liquid.depth < glass.depth && droplet.GetComponent<Image>().depth < glass.depth &&
            glass.depth < iconImg.depth, "Card glass must draw above the liquid and droplet, below the icon");
        int notchBase = 2 * (liquidNow.Length / 8); // Bottom/top pair nearest the first quarter.
        Require(droplet.localPosition.x < -liquid.rectTransform.rect.width * .28f &&
            liquidNow[notchBase + 1].x < liquidNow[notchBase].x - 20f,
            "The loose drop and surface notch should sit to the left of the icon");
        var iconHome = icon.localPosition;
        var dropletHome = droplet.localPosition;
        var start0 = card0.anchoredPosition;
        var start1 = card1.anchoredPosition;
        var start2 = card2.anchoredPosition;
        Vector3 IconInView() => choice.transform.InverseTransformPoint(icon.position);
        var launch = IconInView();
        float clicked = Time.unscaledTime;
        Part picked = game.Offers[0];
        ExecuteEvents.Execute(card0.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        // Bypass UI raycast filtering to also exercise the duplicate-submit guard.
        card1.GetComponent<Button>().onClick.Invoke();
        skipBtn.onClick.Invoke();
        Require(!game.Playing && game.Run.Pending == 1, "Choice must wait for visual feedback before committing");
        Require(!skipBtn.interactable && !card0.GetComponent<CanvasGroup>().blocksRaycasts,
            "Choice must lock further interaction");
        until = Time.unscaledTime + 0.25f;
        while (Time.unscaledTime < until) yield return null;
        Require(!game.Playing, "Choice feedback should remain visible before commit");
        CheckGlass();
        Require(card0.anchoredPosition == start0 && card0.localScale == Vector3.one,
            "Selected glass should hold still while the liquid is being drawn in");
        var fall1 = card1.anchoredPosition - start1;
        var fall2 = card2.anchoredPosition - start2;
        Require(fall1.y < -300f && Mathf.Abs(fall1.y - fall2.y) < 16f && fall1.x == 0f && fall2.x == 0f,
            "Unselected cards should drop together without drifting sideways");
        var stream = Vertices(liquid);
        Require(stream.Length > liquidStart.Length && stream.Min(v => v.y) > liquidStart.Min(v => v.y) &&
            stream.Max(v => v.x) - stream.Min(v => v.x) < liquid.rectTransform.rect.width * .95f,
            "The liquid should narrow and lift away from its base");
        while (Time.unscaledTime < clicked + .56f) yield return null;
        CheckGlass();
        Require(Vertices(liquid).Length > 0 && card0.anchoredPosition == start0 &&
            Vector3.Distance(IconInView(), launch) < 1f, "The icon must wait for the 0.6s suction");
        while (Time.unscaledTime < clicked + .65f) yield return null;
        CheckGlass();
        Require(Vertices(liquid).Length == 0 && droplet.localScale == Vector3.zero &&
            card0.Find("Name").GetComponent<CanvasRenderer>().GetAlpha() == 0f &&
            card0.anchoredPosition.y < start0.y && IconInView().x > launch.x,
            "Empty glass should drop as the icon takes off");
        while (Time.unscaledTime < clicked + .91f) yield return null;
        var panel = ((RectTransform)choice.transform).rect;
        var arrival = IconInView();
        Require(!game.Playing && panel.Contains(arrival) && arrival.x > panel.xMax - 210f &&
            arrival.y < panel.yMin + 240f && card0.GetComponent<CanvasGroup>().alpha > 0f,
            "Icon must reach the lower right before the reward is committed");
        while (!game.Playing) yield return null;
        Require(!choice.Showing, "Choosing should hide the view after the feedback");
        Require(Array.FindAll(game.Run.Bag, item => item != null).Length == storedBefore + 1
            && Array.Exists(game.Run.Bag, item => item != null && item.Kind == picked),
            "Repeated clicks must award exactly the originally selected part");
        Require(Vector3.Distance(card0.anchoredPosition3D, home0) < 0.01f
            && Vector3.Distance(card1.anchoredPosition3D, home1) < 0.01f
            && card0.localScale == Vector3.one && card1.localRotation == Quaternion.identity,
            "Hiding must restore the original card poses");
        Require(icon.localPosition == iconHome && icon.localScale == Vector3.one &&
            droplet.localPosition == dropletHome && droplet.localScale == Vector3.one,
            "Hiding must restore the icon and loose drop");

        // Queue two rewards: skipping during entrance must start the next entrance.
        game.Collect(game.Run.Need);
        game.Collect(game.Run.Need);
        yield return null;
        var previousOffers = game.Offers;
        Require(game.Run.Pending == 2 && choice.Showing, "Two pending rewards should be queued");
        ExecuteEvents.Execute(skipBtn.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        Require(game.Run.Pending == 2, "Skip should also wait for dismissal");
        while (ReferenceEquals(previousOffers, game.Offers)) yield return null;
        yield return null;
        Require(!EventSystem.current.currentSelectedGameObject, "New reward cards must start without focus");
        Require(game.Run.Pending == 1 && choice.Showing && !game.Playing &&
                skipBtn.GetComponent<CanvasGroup>().alpha == 1f,
            "The next pending reward must restore Skip without resuming gameplay");
        Require(card2.anchoredPosition.y < home2.y && !card2.GetComponent<CanvasGroup>().blocksRaycasts,
            "The next reward must replay entrance from a clean pose");
        while (!card2.GetComponent<CanvasGroup>().blocksRaycasts) yield return null;
        ExecuteEvents.Execute(skipBtn.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        while (!game.Playing) yield return null;
        Require(!choice.Showing && game.Run.Pending == 0, "Skipping the last reward should resume gameplay");

        // Exercise cancellation and bag-full input independently of the menu synchronizer.
        Time.timeScale = 0f;
        int callbacks = 0;
        var offers = new[] { Part.Amplifier, Part.Caliber, Part.Scatter };
        Action<int> onChoice = _ => callbacks++;
        choice.Show(offers, false, onChoice);
        until = Time.unscaledTime + 1.2f;
        while (Time.unscaledTime < until)
        {
            choice.Show(offers, false, onChoice);
            yield return null;
        }
        Require(!card0.GetComponent<Button>().interactable && skipBtn.interactable,
            "Full bag should block card selection while allowing skip");
        card0.GetComponent<Button>().onClick.Invoke();
        Require(callbacks == 0, "Full bag must reject even a direct card submit");
        choice.Show(offers, true, onChoice);
        Require(card0.GetComponent<CanvasGroup>().blocksRaycasts,
            "Changing bag capacity must not restart the entrance");
        card0.GetComponent<Button>().onClick.Invoke();
        until = Time.unscaledTime + .75f;
        while (Time.unscaledTime < until) yield return null;
        choice.Hide();
        until = Time.unscaledTime + .4f;
        while (Time.unscaledTime < until) yield return null;
        Require(callbacks == 0, "Hiding during feedback must cancel its callback");
        choice.Show(offers, true, onChoice);
        Require(card0.anchoredPosition.y < home0.y && card0.localScale.x < 0.5f,
            "Reopening the same offers must restart the entrance");
        while (!card2.GetComponent<CanvasGroup>().blocksRaycasts) yield return null;
        CheckGlass();
        Require(Vertices(liquid).Length == liquidStart.Length && icon.localPosition == iconHome &&
            card0.Find("Name").GetComponent<CanvasRenderer>().GetAlpha() == 1f,
            "Reopening after interrupted flight must refill the card and show its contents");
        var row = new[] { card0, card1, card2 };
        var starts = row.Select(card => card.anchoredPosition).ToArray();
        float skippedAt = Time.unscaledTime;
        skipBtn.onClick.Invoke();
        skipBtn.onClick.Invoke();
        while (Time.unscaledTime < skippedAt + .15f) yield return null;
        float drop = starts[0].y - card0.anchoredPosition.y;
        Require(callbacks == 0 && !skipBtn.interactable && drop > 100f,
            "Skip must start falling immediately and lock input until dismissal");
        for (int i = 0; i < row.Length; i++)
        {
            var delta = starts[i] - row[i].anchoredPosition;
            Require(delta.x == 0f && Mathf.Abs(delta.y - drop) < 16f &&
                    row[i].localScale == Vector3.one && row[i].localRotation == Quaternion.identity,
                    "Skip must drop all three cards together without drift, shrinking or flipping");
        }
        while (Time.unscaledTime < skippedAt + .36f) yield return null;
        Require(callbacks == 1 && row.All(card => card.GetComponent<CanvasGroup>().alpha == 0f),
            "Skip should dismiss all cards in 0.3s and invoke the callback once");
        choice.Hide();
        Time.timeScale = 1f;
    }

    static void Require(bool cond, string msg)
    {
        if (!cond) throw new InvalidDataException(msg);
    }
}

// Coalesce a batch of deliveries into a single prefab edit, outside the import callback.
internal sealed class PartIconPostprocessor : AssetPostprocessor
{
    static bool IsPartImage(string path) =>
        path.StartsWith(BattleItemChoiceBuilder.IconDir, StringComparison.Ordinal) &&
        path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) &&
        S.Core.Balance.BalanceValidator.IsPartIconKey(Path.GetFileNameWithoutExtension(path));

    static bool AffectsIcons(string path) =>
        path == S.Core.Balance.GameDataCatalog.DefaultBalanceDirectory + "/Parts.tsv" || IsPartImage(path);

    void OnPreprocessTexture()
    {
        if (!IsPartImage(assetPath)) return;
        var importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        // The same 200px art is also shown in ~30px inventory and HUD slots.
        importer.mipmapEnabled = true;
        importer.filterMode = FilterMode.Trilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
    }

    static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (!Array.Exists(imported, AffectsIcons) && !Array.Exists(deleted, AffectsIcons) &&
            !Array.Exists(moved, AffectsIcons) && !Array.Exists(movedFrom, AffectsIcons)) return;
        EditorApplication.delayCall -= SyncWhenIdle;
        EditorApplication.delayCall += SyncWhenIdle;
    }

    static void SyncWhenIdle()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorApplication.playModeStateChanged -= OnModeChanged;
            EditorApplication.playModeStateChanged += OnModeChanged;
            return;
        }
        BattleItemChoiceBuilder.SyncImportedIcons();
    }

    static void OnModeChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredEditMode) return;
        EditorApplication.playModeStateChanged -= OnModeChanged;
        EditorApplication.delayCall += SyncWhenIdle;
    }
}
