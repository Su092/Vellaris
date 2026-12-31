using System;
using System.Collections;
using System.IO;
using S.Battle;
using S.Battle.UI;
using S.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class BattleHudPlayCheck
{
    const string Armed = "BattleHudPlayCheck.Running";
    static IEnumerator steps;
    static double deadline;

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use workspace/tools/test.ps1 -Suite ArenaHudPlay");
        EditorSceneManager.OpenScene("Assets/_Game/Res/Scene/Arena/Arena_Scene_Map01.unity");
        SessionState.SetBool(Armed, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Tick;

    static void Tick()
    {
        if (!SessionState.GetBool(Armed,false) || !Application.isPlaying) return;
        try
        {
            if (steps == null)
            {
                deadline = EditorApplication.timeSinceStartup + 40;
                steps = Exercise();
            }
            Require(EditorApplication.timeSinceStartup < deadline, "Timed out waiting for gameplay");
            if (steps.MoveNext()) return;
            Debug.Log("BATTLE HUD PLAY PASS");
            SessionState.SetBool(Armed,false);
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            SessionState.SetBool(Armed,false);
            EditorApplication.Exit(1);
        }
    }

    static IEnumerator Exercise()
    {
        var game = Object.FindAnyObjectByType<BattleSession>();
        var views = Object.FindObjectsByType<BattleHudView>(FindObjectsSortMode.None);
        Require(game && views.Length == 1 && EventSystem.current, "Expected one live HUD and event system");
        var hud = views[0];
        var reticle = hud.transform.Find("Reticle").GetComponent<Image>();
        var idle = reticle.sprite;
        var ne = reticle.transform.Find("Hit NE").GetComponent<Image>();
        var se = reticle.transform.Find("Hit SE").GetComponent<Image>();
        Require(!ne.enabled && !se.enabled, "Hit overlay should start hidden");
        Require(reticle.rectTransform.rect.height <= 50f && reticle.rectTransform.rect.width >= 70f,
                "Idle arcs should leave room for the hit marks");
        var menus = hud.GetComponent<BattleMenus>();
        var map = hud.transform.Find("Minimap");
        var health = hud.transform.Find("Battle_Prefab_HPBar/Health Value").GetComponent<Text>();
        var ammo = hud.transform.Find("Ammo").GetComponent<Text>();
        Require(menus && !menus.enabled && idle && health.text=="100 / 100", "Initial HUD setup");
        var loadout = new SerializedObject(hud).FindProperty("slotIcons");
        var firstIcon = (Image)loadout.GetArrayElementAtIndex(0).objectReferenceValue;
        Require(BattleItemChoiceBuilder.ShowsIcon(firstIcon, game.Run.Equipment[0].Kind), "HUD starting core");
        // Check health before the uncontrolled wave can damage the player or drop healing.
        var healthBar = health.GetComponentInParent<BattleHudBar>();
        var fill = healthBar.transform.Find("Fill Mask/Fill").GetComponent<Image>();
        var edge = hud.GetComponentInChildren<BattleDamageVignette>();
        // Let the initial scene render finish before measuring the short damage animation.
        int firstFrame = Time.frameCount;
        while (Time.frameCount == firstFrame) yield return null;
        foreach (var step in CheckHealth(game, health, healthBar, fill, edge)) yield return step;

        game.DamagePlayer(5);
        Require(game.Hp==95 && health.text=="95 / 100" && edge.enabled,"Second accepted hit did not refresh feedback");
        game.Pause();
        Require(!edge.enabled && !fill.transform.parent.Find("Damage Trail").GetComponent<Image>().enabled,
                "Pause left injury graphics visible");
        game.Resume();
        var enemy = Object.FindAnyObjectByType<BattleEnemy>();
        while (!enemy) { yield return null; enemy = Object.FindAnyObjectByType<BattleEnemy>(); }
        game.enabled = false; // Hold the director steady while checking individual marker lifetimes.
        int marked = ActiveEnemyMarkers(map);
        Require(marked > 0, "Spawned enemies are not on the map");
        var miss = new Shot { Damage=5, Speed=80, Radius=.04f, Range=1 };
        BattleProjectile.Launch(game, game.transform.position + Vector3.up*40, Vector3.up, miss,true);
        float until = Time.realtimeSinceStartup + .2f;
        while (Time.realtimeSinceStartup < until) { Require(reticle.sprite==idle && !ne.enabled && !se.enabled,"Miss confirmed as hit"); yield return null; }

        // Fixed frame steps keep successive projectiles inside the same burst on any test machine.
        Time.captureDeltaTime = 1f / 60f;
        float hp = enemy.Hp;
        float initialEnemyHp = hp;
        ShootAt(game,enemy,5,Part.SeedCore);
        while (enemy.Hp == hp) yield return null;
        Require(enemy.Hp==hp-5 && reticle.sprite==idle && ne.enabled && se.enabled &&
                ne.color.g > .9f, "First hit must add light strokes over the original reticle");
        foreach (Transform arm in reticle.transform)
        {
            var image = arm.GetComponent<Image>();
            var rt = image.rectTransform;
            Require(image.enabled && image.GetComponent<Outline>() && rt.rect.width >= 21f && rt.rect.height >= 6f,
                    "Confirmed hits require four broad, outlined strokes");
            float innerTip = rt.anchoredPosition.magnitude - rt.rect.width * .5f;
            Require(innerTip >= 8.5f && innerTip <= 13.5f,
                    "The normal hit tips should gather close to the open aiming center");
        }
        for (int shot = 0; shot < 4; shot++)
        {
            hp = enemy.Hp;
            ShootAt(game, enemy, 1);
            while (enemy.Hp == hp) yield return null;
            bool neEmphasized = ne.rectTransform.sizeDelta.x > se.rectTransform.sizeDelta.x;
            Require(ne.enabled && se.enabled && neEmphasized == (shot % 2 == 1) && reticle.sprite == idle,
                    "Rapid shots should alternate diagonal emphasis over the fixed aim");
        }
        while (ne.enabled) yield return null;
        Require(!se.enabled && reticle.enabled && reticle.sprite==idle, "Burst did not return to idle");
        int kills = game.Kills;
        marked = ActiveEnemyMarkers(map);
        ShootAt(game,enemy,enemy.Hp+1);
        while (game.Kills==kills) yield return null;
        Require(reticle.sprite==idle && ne.enabled && ne.color.g < .5f,
                "Lethal shot should show coral strokes over the original aim");
        float killTip = ne.rectTransform.anchoredPosition.magnitude - ne.rectTransform.rect.width * .5f;
        Require(killTip >= 10.5f && killTip <= 15.5f, "Kill strokes should also contract toward the center");
        hud.ConfirmHit(true);
        hud.ConfirmHit();
        Require(ne.color.g < .5f, "A same-frame hit masked the kill confirmation");
        Time.captureDeltaTime = 0f;
        Require(ActiveEnemyMarkers(map)==marked-1,$"Enemy still marked after death: {marked} -> {ActiveEnemyMarkers(map)}");
        Require(game.Gun.TryFire(out _), "Unable to spend ammunition");
        while (ammo.text!=$"{game.Gun.Ammo}/{game.Gun.Capacity}") yield return null;
        game.Gun.StartReload();
        while (ammo.text != S.Loc.T("battle.reload")) yield return null;
        var reload = (RectTransform)ammo.transform.Find("Reload track/Reload progress");
        Require(reload.gameObject.activeInHierarchy && Mathf.Abs(reload.anchorMax.x -
                (1f - game.Gun.ReloadLeft / game.Gun.ReloadDuration)) < .02f, "Reload progress mismatch");
        var pointer = new PointerEventData(EventSystem.current) { button=PointerEventData.InputButton.Left };
        ExecuteEvents.Execute(hud.PauseButton.gameObject,pointer,ExecuteEvents.pointerClickHandler);
        Require(game.Screen==ScreenState.Pause && menus.enabled && Time.timeScale==0,"Pause action");
        Require(!ne.enabled && !se.enabled && !reticle.enabled, "Pause left aiming graphics on screen");
        game.Resume();
        Require(reticle.enabled && reticle.sprite == idle && !ne.enabled, "Resume left stale hit feedback");
        var glyph = hud.PauseButton.transform.Find("Glyph").GetComponent<Image>();
        var pauseArt = glyph.sprite;
        var rect = glyph.rectTransform;
        var anchorMin = rect.anchorMin;
        var anchorMax = rect.anchorMax;
        var home = rect.localPosition;
        var size = rect.rect.size;
        for (int pass = 0; pass < 2; pass++)
        {
            game.OpenStationLoadout();
            yield return null;
            var station = Object.FindAnyObjectByType<UpgradeStationView>();
            Require(game.Screen == ScreenState.Bag && station && !hud.PauseButton.gameObject.activeInHierarchy,
                    "The loadout must hide the underlying HUD pause button");
            Require(!station.layout.Find("Catalogue") && station.bag.Length == 20,
                    "Normal loadout must show a single 20-slot bag without practice controls");
            for (int i = 0; i < station.bag.Length; i++)
                Require(station.bag[i].root.gameObject.activeInHierarchy &&
                        station.bag[i].target.Index == game.Run.Equipment.Length + i, "Missing bag slot " + i);
            var reference = station.bag[0].icon.rectTransform;
            var iconSize = reference.TransformVector(reference.rect.size);
            for (int i = 0; i < game.Run.ActiveSlots; i++)
            {
                var icon = station.equipment[i].icon.rectTransform;
                Require(Vector3.Distance(icon.TransformVector(icon.rect.size), iconSize) < .01f,
                        "Equipment and bag icons must have the same displayed size");
            }
            var resume = station.layout.Find("Resume").GetComponent<Button>();
            var resumeGlyph = resume.transform.Find("Face/Glyph").GetComponent<Image>();
            Require(resume.isActiveAndEnabled && resume.IsInteractable() && resumeGlyph.isActiveAndEnabled &&
                    resumeGlyph.sprite.name == "com_panel_start_1_0" && resumeGlyph.rectTransform.rect.width > 0,
                    "The loadout needs a visible, clickable resume button");
            if (Screen.safeArea == new Rect(0, 0, Screen.width, Screen.height))
                Require(Vector3.Distance(resume.transform.position, hud.PauseButton.transform.position) < 1f,
                        "Resume must occupy the HUD pause position across aspect ratios");
            if (pass == 0) game.Resume();
            else ExecuteEvents.Execute(resume.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            yield return null;
            Require(game.Playing && !resume.isActiveAndEnabled && hud.PauseButton.isActiveAndEnabled &&
                    hud.PauseButton.IsInteractable() && glyph.sprite == pauseArt && rect.localPosition == home &&
                    rect.rect.size == size && rect.anchorMin == anchorMin && rect.anchorMax == anchorMax,
                    "Leaving the loadout must restore the original pause glyph layout");
        }
        game.Collect(game.Run.Need);
        Require(game.Screen==ScreenState.Upgrade && menus.enabled,"Upgrade menu");
        game.Choose(-1);
        Require(game.Playing && !menus.enabled && Time.timeScale==1,"Return to gameplay");
        while(hud.transform.Find("Battle_Prefab_XPBar/Level").GetComponent<Text>().text!="Lv.2") yield return null;
        game.TestFinalStage();
        game.waves.bossAt = 0;
        game.enabled = true;
        while (!game.Boss || !hud.BossBar.gameObject.activeSelf) yield return null;
        Require(hud.BossBar.Value == 1f,"Boss health bar did not initialize");
        Require(game.Contours.TracksBoss(game.Boss.BodyRenderer), "Boss contour registration");
        var bossInk = hud.BossBar.GetComponent<CanvasGroup>();
        Require(bossInk && bossInk.alpha > 0, "Boss entrance should show actual health immediately");
        while (bossInk.alpha < 1) yield return null;
        float expectedDamage = initialEnemyHp - 5 + game.Boss.Hp;
        var bossText = hud.BossBar.transform.Find("Health Value").GetComponent<Text>();
        ShootAt(game, game.Boss, game.Boss.MaxHp * .25f);
        while (hud.BossBar.Value == 1f) yield return null;
        var bossTrail = hud.BossBar.transform.Find("Fill Mask/Damage Trail").GetComponent<BattleHudLiquid>();
        Require(Mathf.Approximately(hud.BossBar.Value, .75f) && bossTrail && bossTrail.enabled &&
                bossText.text == $"{Mathf.CeilToInt(game.Boss.Hp)} / {Mathf.CeilToInt(game.Boss.MaxHp)}" &&
                !edge.enabled, "Boss damage should update HP and leave a trail without flashing the player vignette");
        ShootAt(game,game.Boss,game.Boss.MaxHp+1);
        while (!game.CanExit || hud.BossBar.gameObject.activeSelf) yield return null;
        Require(game.Travel() && game.Screen == ScreenState.Victory, "Missing victory portal");
        var report = Object.FindAnyObjectByType<BattleSettlementView>();
        while (!report.transform.Find("Result cue")) yield return null;
        foreach (var frame in VerifyResultIntro(report.transform.parent, S.Loc.T("stats.win"))) yield return frame;
        var victory = report.layout;
        Require(menus.enabled && victory && victory.Find("Summary/Heading").GetComponent<Text>().text == S.Loc.T("stats.win"),
            "Victory opens the successful settlement");
        Require(victory.Find("Summary/Breakdown/Damage 1 Value").GetComponent<Text>().text == expectedDamage.ToString("0.#") &&
            victory.Find("Summary/Breakdown/Damage 2 Value").GetComponent<Text>().text == "5",
            "Damage stays with the firing weapon, includes the boss and excludes overkill");
        var eliteKind = Array.Find(game.roster, spec => spec.elite && !spec.boss);
        var spawn = typeof(BattleSession).GetMethod("SpawnAt", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var elite = (BattleEnemy)spawn.Invoke(game, new object[]{ eliteKind, false, game.transform.position + Vector3.forward * 8 });
        VerifyEliteContour(elite, eliteKind);

        victory.Find("Return").GetComponent<Button>().onClick.Invoke();
        while (S.UI.SceneLoadingView.IsLoading) yield return null;
        S.AppServices.RunContext.Begin(restart: true);
        while (S.UI.SceneLoadingView.IsLoading) yield return null;
        game = Object.FindAnyObjectByType<BattleSession>();
        pointer = new PointerEventData(EventSystem.current) { button=PointerEventData.InputButton.Left };
        Require(game && game.Hp == 100f, "Restart did not reset player health");
        var newHud = Object.FindAnyObjectByType<BattleHudView>();
        Require(newHud, "Restart did not create a HUD");
        var newEdge = newHud.GetComponentInChildren<BattleDamageVignette>();
        Require(newEdge && !newEdge.enabled, "Restart showed stale damage feedback");
        foreach (var step in CheckEnemyHealth(game, newHud)) yield return step;
        var newBar = newHud.transform.Find("Battle_Prefab_HPBar");
        game.DamagePlayer(100f);
        Require(game.Screen == ScreenState.Defeat && newEdge.enabled &&
                newBar.Find("Health Value").GetComponent<Text>().text == "0 / 100", "Lethal hit lost its feedback");
        foreach (var frame in VerifyResultIntro(newHud.transform, S.Loc.T("stats.loss"))) yield return frame;
        while (newEdge.enabled || newBar.Find("Fill Mask/Damage Trail").GetComponent<Image>().enabled) yield return null;
        Require(!newBar.Find("Fill Mask/Fill").GetComponent<Image>().enabled, "Zero HP still shows a fill");
        var defeat = newHud.transform.Find("Battle_Prefab_Settlement(Clone)/Result");
        Require(defeat && defeat.Find("Summary/Heading").GetComponent<Text>().text == S.Loc.T("stats.loss") && defeat.Find("Return").GetComponent<Button>().interactable &&
            defeat.Find("Summary/Kills/Value").GetComponent<Text>().text == game.Kills.ToString(), "Lethal hit opens settlement");

        game.Restart();
        while (game) yield return null;
        game = Object.FindAnyObjectByType<BattleSession>();
        game.Pause();
        var pause = Object.FindAnyObjectByType<BattlePauseView>();
        while (!pause.actions.interactable) yield return null;
        Require(!EventSystem.current.currentSelectedGameObject, "Pause should open without selection");
        var gunInfo = pause.detail;
        var frameId = game.EquippedFrame;
        Require(pause.weapon.raycastTarget && !pause.secondaryName.raycastTarget, "Only equipped guns accept hover");
        ExecuteEvents.Execute(pause.weapon.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
        Require(gunInfo.gameObject.activeInHierarchy && gunInfo.title.text == S.GameText.Weapon(frameId) &&
            gunInfo.description.text == PartDetailView.GunDescription(frameId) &&
            gunInfo.weaponEffect.gameObject.activeSelf && gunInfo.weaponEffect.text.Replace("\n", "") == S.GameText.WeaponEffect(frameId, true),
            "Pause weapon hover matches the practice range");
        ExecuteEvents.Execute(pause.weapon.gameObject, pointer, ExecuteEvents.pointerExitHandler);
        while (gunInfo.gameObject.activeSelf) yield return null;
        ExecuteEvents.Execute(pause.secondaryName.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
        Require(!gunInfo.gameObject.activeSelf, "Empty secondary weapon showed a tooltip");
        ExecuteEvents.Execute(pause.buttons[1].gameObject, pointer, ExecuteEvents.pointerClickHandler);
        while (game.Screen == ScreenState.Pause) yield return null;
        var finalHud = Object.FindAnyObjectByType<BattleHudView>();
        foreach (var frame in VerifyResultIntro(finalHud.transform, S.Loc.T("stats.loss"))) yield return frame;
        var screen = finalHud.transform.Find("Battle_Prefab_Settlement(Clone)/Result");
        Require(game.Screen == ScreenState.Defeat && game.Hp == 100 && screen && !pause.gameObject.activeSelf,
            "Giving up opens the settlement prefab");
        Require(screen.Find("Summary/Kills/Value").GetComponent<Text>().text == game.Kills.ToString() &&
            screen.Find("Summary/Level badge/Level").GetComponent<Text>().text == $"Lv.{game.Run.Level}" &&
            BattleItemChoiceBuilder.ShowsIcon(screen.Find("Weapon 1/Slot 1/Part").GetComponent<Image>(), game.Run.Equipment[0].Kind) &&
            screen.Find($"Weapon 1/Slot {game.Run.ActiveSlots}") && !screen.Find("Weapon 2").gameObject.activeSelf, "Settlement shows current run");
        Require(screen.Find("Summary/Heading").GetComponent<Text>().text == S.Loc.T("stats.loss") &&
            screen.Find("Summary/Breakdown/Damage 1 Value").GetComponent<Text>().text == "0", "New run damage and surrender outcome");
        var partSlot = screen.Find("Weapon 1/Slot 1");
        ExecuteEvents.Execute(partSlot.gameObject,pointer,ExecuteEvents.pointerEnterHandler);
        var popup = screen.GetComponentInChildren<PartDetailView>();
        Require(popup && popup.title.text == S.GameText.PartName(game.Run.Equipment[0].Kind) &&
            popup.tier.text == "I" && popup.description.text.Replace("\n", "") ==
            PartVisualLibrary.GetInfo(game.Run.Equipment[0].Kind, game.Run.Equipment[0].Level).Description,
            "Hover shows equipped part description without a scope prefix");
        ExecuteEvents.Execute(partSlot.gameObject,pointer,ExecuteEvents.pointerExitHandler);
        var empty = screen.Find($"Weapon 1/Slot {game.Run.ActiveSlots}");
        var emptyPart = empty.Find("Part");
        Require(!emptyPart || BattleItemChoiceBuilder.ShowsNoIcon(emptyPart.GetComponent<Image>()),
            "A cloned empty settlement slot must not retain the first slot's ID");
        ExecuteEvents.Execute(empty.gameObject,pointer,ExecuteEvents.pointerEnterHandler);
        while (popup.gameObject.activeSelf) yield return null;
        var back = screen.Find("Return").GetComponent<Button>();
        Require(!EventSystem.current.currentSelectedGameObject, "Settlement should have no initial selection");
        ExecuteEvents.Execute(back.gameObject,pointer,ExecuteEvents.pointerClickHandler);
        while (game) yield return null;
        Require(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "StartRoom_Scene_Interior",
            "Settlement return destination");
    }

    static IEnumerable VerifyResultIntro(Transform hud, string outcome)
    {
        var overlay = hud.Find("Battle_Prefab_Settlement(Clone)");
        var sheet = overlay.Find("Result").GetComponent<CanvasGroup>();
        var cue = overlay.Find("Result cue").GetComponent<Text>();
        var back = sheet.transform.Find("Return").GetComponent<Button>();
        Require(sheet.alpha == 0 && !back.interactable && cue.text == outcome, "Result starts before the report");
        bool cueShown = false, fadingIn = false;
        while (!back.interactable)
        {
            Require(Time.timeScale == 0 && !sheet.blocksRaycasts && !sheet.interactable, "Input enabled during result intro");
            cueShown |= cue && cue.color.a > .5f && sheet.alpha == 0;
            fadingIn |= sheet.alpha > 0 && sheet.alpha < 1;
            yield return null;
        }
        Require(cueShown && fadingIn && sheet.alpha == 1 && sheet.blocksRaycasts && sheet.interactable &&
            !EventSystem.current.currentSelectedGameObject, "Result intro should finish with no selection");
    }

    static void VerifyEliteContour(BattleEnemy elite, EnemySpec spec)
    {
        var model = elite.transform.GetChild(0);
        Require(model.localScale == Vector3.one * spec.CombatSize, "Elite combat scale");
        var body = model.Find("Body").GetComponent<SkinnedMeshRenderer>();
        const int layer = 29, size = 192;
        var camera = new GameObject("Contour check").AddComponent<Camera>();
        var contours = camera.gameObject.AddComponent<EliteContours>();
        contours.Track(body);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var screen = RenderTexture.GetTemporary(size,size,24);
        var pixels = new Texture2D(size,size,TextureFormat.RGB24,false);
        var previous = RenderTexture.active;
        int oldLayer = body.gameObject.layer;
        try
        {
            body.gameObject.layer = wall.layer = layer;
            var bounds = elite.GetComponent<BoxCollider>().bounds;
            float extent = bounds.extents.magnitude;
            camera.enabled = false;
            camera.allowMSAA = false; // Compare exact pixel coverage in the silhouette mask.
            camera.orthographic = true;
            camera.orthographicSize = extent * 1.25f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = 1 << layer;
            camera.targetTexture = screen;
            camera.transform.position = bounds.center - Vector3.forward * (extent * 4 + 2);
            wall.transform.position = bounds.center - Vector3.forward * (extent * 2 + 1);
            wall.transform.localScale = new Vector3(extent * 4, extent * 4, .1f);
            Color32[] Render(bool outline)
            {
                contours.enabled = outline;
                camera.Render();
                RenderTexture.active = screen;
                pixels.ReadPixels(new Rect(0,0,size,size),0,0);
                return pixels.GetPixels32();
            }
            int ChangedPixels()
            {
                var plain = Render(false);
                var highlighted = Render(true);
                int changed = 0;
                for (int i = 0; i < plain.Length; i++)
                    if (highlighted[i].r > plain[i].r + 20) changed++;
                return changed;
            }
            wall.SetActive(false);
            var plain = Render(false);
            var outlined = Render(true);
            int boundary = 0, redBoundary = 0, interiorChanges = 0;
            for (int y = 1; y < size - 1; y++)
                for (int x = 1; x < size - 1; x++)
                {
                    int i = y * size + x;
                    if (plain[i].r == 0 && plain[i].b == 0) continue;
                    bool atEdge = false;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            var neighbor = plain[i + dy * size + dx];
                            atEdge |= neighbor.r == 0 && neighbor.b == 0;
                        }
                    if (atEdge)
                    {
                        boundary++;
                        if (outlined[i].r > outlined[i].g + 60) redBoundary++;
                    }
                    else if (outlined[i].r > plain[i].r + 20) interiorChanges++;
                }
            Require(boundary > 12 && redBoundary > boundary * .90f && interiorChanges == 0,
                $"Elite silhouette coverage {redBoundary}/{boundary}, internal strokes {interiorChanges}");
            wall.SetActive(true);
            Require(ChangedPixels() == 0, "Elite outline must not show through an opaque wall");
            wall.transform.position += Vector3.right * wall.transform.localScale.x * .5f;
            var halfPlain = Render(false);
            var halfOutlined = Render(true);
            int visibleEdge = 0;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int i = y * size + x;
                    bool inked = halfOutlined[i].r > halfPlain[i].r + 20;
                    if (x > size / 2) Require(!inked, "Covered half leaked outline");
                    if (x < size / 2 - 1)
                    {
                        Require(inked == (outlined[i].r > plain[i].r + 20), "Partial cover changed exposed contour");
                        if (inked) visibleEdge++;
                    }
                }
            Require(visibleEdge > 0, "Partial cover hid the entire outline");
            wall.SetActive(false);
            contours.Track(body, true);
            var bossOutline = Render(true);
            int extraInk = 0;
            for (int i = 0; i < plain.Length; i++)
                if (bossOutline[i].r > plain[i].r + 20 && outlined[i].r <= plain[i].r + 20) extraInk++;
            Require(extraInk > 0, "Boss contour should be wider than elite contour");
            wall.transform.position -= Vector3.right * wall.transform.localScale.x * .5f;
            wall.SetActive(true);
            Require(ChangedPixels() == 0, "Boss outline leaked through wall");
        }
        finally
        {
            contours.enabled = false;
            body.gameObject.layer = oldLayer;
            camera.targetTexture = null;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(screen);
            Object.Destroy(pixels);
            Object.Destroy(wall);
            Object.Destroy(camera.gameObject);
        }
    }

    static IEnumerable CheckHealth(BattleSession game, Text label, BattleHudBar bar, Image fill, BattleDamageVignette edge)
    {
        Require(edge && !edge.enabled && !edge.raycastTarget && edge.transform.GetSiblingIndex() == 0,
                "Damage edge must start invisible, behind the HUD with no input blocking");
        Require(edge.rectTransform.anchorMin == Vector2.zero && edge.rectTransform.anchorMax == Vector2.one &&
                edge.rectTransform.offsetMin == Vector2.zero && edge.rectTransform.offsetMax == Vector2.zero,
                "Damage edge must stretch to the screen bounds");
        Color idle = fill.color;
        double started = Time.unscaledTimeAsDouble;
        game.DamagePlayer(40);
        var trail = fill.transform.parent.Find("Damage Trail").GetComponent<Image>();
        float fullWidth = trail.rectTransform.anchoredPosition.x;
        Color flash = trail.color;
        Require(label.text == "60 / 100" && Mathf.Approximately(bar.Value, .6f) &&
                trail.enabled && flash.r > flash.g && flash.g > .8f && edge.enabled, "Damage should flash the lost HP and screen edge");
        game.DamagePlayer(30);
        Require(game.Hp == 60f && Mathf.Approximately(trail.rectTransform.anchoredPosition.x, fullWidth),
                "An ignored hit changed the HUD");
        while (Time.unscaledTimeAsDouble - started < .20) yield return null;
        Require(trail.enabled && trail.color.g < flash.g && trail.rectTransform.anchoredPosition.x < fullWidth &&
                trail.rectTransform.anchoredPosition.x > fill.rectTransform.anchoredPosition.x,
                "Lost HP did not change color and drain toward current HP");

        // This uses the heart pickup's actual healing path, during an unfinished damage animation.
        typeof(BattleSession).GetMethod("CollectHeart", System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic).Invoke(game, null);
        Require(label.text == "100 / 100" && !trail.enabled && fill.color != idle && fill.color.g > fill.color.r && bar.Value < 1f,
                "Healing did not interrupt the damage trail and start its own refill");
        double healedAt = Time.unscaledTimeAsDouble;
        while (Time.unscaledTimeAsDouble - healedAt < .22) yield return null;
        Require(bar.Value == 1f, "Healing did not refill quickly");
        while (Time.unscaledTimeAsDouble - healedAt < .36) yield return null;
        Require(fill.color == idle && !edge.enabled && !trail.enabled, "Health feedback did not settle to idle");
    }

    static IEnumerable CheckEnemyHealth(BattleSession game, BattleHudView hud)
    {
        game.enabled = false;
        Time.captureDeltaTime = 1f / 60f;
        var normal = Array.Find(game.roster, spec => !spec.elite && !spec.boss && spec.role == EnemyRole.Melee);
        var point = game.transform.position + game.transform.forward * 12f;
        var enemy = game.SpawnAt(normal, false, point);
        game.eyes.transform.LookAt(enemy.Aim);
        Require(!hud.transform.Find("Enemy health"), "Unhurt enemy showed a bar");
        enemy.Hit(enemy.MaxHp * .25f);
        float first = Time.time;
        while (Time.time - first < .4f) yield return null;
        var bar = hud.transform.Find("Enemy health");
        Require(bar && bar.gameObject.activeInHierarchy && Mathf.Approximately(bar.Find("Fill").localScale.x, .75f),
                "A normal hit should show the remaining health above the target");

        enemy.Hit(enemy.MaxHp * .25f);
        float last = Time.time;
        while (Time.time - last < .77f) yield return null;
        Require(bar.gameObject.activeInHierarchy && Mathf.Approximately(bar.Find("Fill").localScale.x, .5f),
                "Another hit should refresh the same bar for 0.8 seconds");
        while (Time.time - last < .84f) yield return null;
        Require(!bar.gameObject.activeSelf, "Enemy health did not expire after the last hit");

        enemy.Hit(1f);
        int frame = Time.frameCount;
        while (Time.frameCount == frame) yield return null;
        Require(bar.gameObject.activeSelf, "A new hit did not reuse the hidden bar");
        enemy.Hit(enemy.MaxHp);
        frame = Time.frameCount;
        while (Time.frameCount == frame) yield return null;
        Require(!bar.gameObject.activeSelf, "Dead enemy retained its bar");

        var eliteKind = Array.Find(game.roster, spec => spec.elite && !spec.boss);
        var elite = game.SpawnAt(eliteKind, false, point);
        game.eyes.transform.LookAt(elite.Aim);
        elite.Hit(elite.MaxHp * .25f);
        last = Time.time;
        while (Time.time - last < .4f) yield return null;
        Require(bar.gameObject.activeInHierarchy && Mathf.Approximately(bar.Find("Fill").localScale.x, .75f),
                "Elite hits should reuse the normal enemy bar");
        while (Time.time - last < .84f) yield return null;
        Require(!bar.gameObject.activeSelf, "Elite health did not expire after the last hit");
        game.Retire(elite, eliteKind);
        Time.captureDeltaTime = 0f;
        game.enabled = true;
    }

    static int ActiveEnemyMarkers(Transform map)
    {
        int count=0;
        foreach (Transform child in map)
            if (child.gameObject.activeSelf && child.name.StartsWith("Enemy",StringComparison.Ordinal)) count++;
        return count;
    }

    static void ShootAt(BattleSession game,BattleEnemy enemy,float damage,Part frame = Part.DewCore)
    {
        Physics.SyncTransforms();
        var bounds=enemy.GetComponent<BoxCollider>().bounds;
        var start=bounds.center+Vector3.up*(bounds.extents.y+.3f);
        var source = new GunRuntime(new[] {new ChainItem(Part.DewCore)},frame);
        Require(source.TryFire(out var shot), "Test weapon could not fire");
        shot.Damage = damage;
        shot.Speed = 100;
        shot.Radius = .1f;
        shot.Range = 5;
        BattleProjectile.Launch(game,start,Vector3.down,shot,true);
    }
    static void Require(bool condition,string message)
    {
        if(!condition) throw new InvalidDataException(message);
    }
}
