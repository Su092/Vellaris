using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using S;
using S.AppServices;
using S.Battle;
using S.Battle.UI;
using S.Core;
using S.Player;
using S.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Exercise real room geometry, UI raycasts and loadout isolation with a temporary profile.
public static class RangeBoardsPlayCheck
{
    const string Armed = "Arena.RangeBoards.Check";
    static IEnumerator steps;
    static double deadline;
    static int frame = -1;

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use batch mode");
        EditorSceneManager.OpenScene("Assets/_Game/Res/Scene/StartRoom/StartRoom_Scene_Interior.unity");
        SessionState.SetBool(Armed, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Tick;

    static void Tick()
    {
        if (!SessionState.GetBool(Armed, false) || !Application.isPlaying || frame == Time.frameCount) return;
        frame = Time.frameCount;
        try
        {
            if (steps == null) { deadline = EditorApplication.timeSinceStartup + 180; steps = Play(); }
            Check(EditorApplication.timeSinceStartup < deadline, "Timeout");
            if (steps.MoveNext()) return;
            Debug.Log("RANGE BOARDS PLAY PASS");
            SessionState.SetBool(Armed, false);
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            SessionState.SetBool(Armed, false);
            EditorApplication.Exit(1);
        }
    }

    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException(detail);
    }

    static void Click(Transform parent, string path)
    {
        Canvas.ForceUpdateCanvases();
        var target = parent.Find(path).GetComponent<Button>();
        Check(target.isActiveAndEnabled && target.IsInteractable(), "Inactive button " + path);
        var pointer = new PointerEventData(EventSystem.current)
        {
            position = RectTransformUtility.WorldToScreenPoint(null, target.transform.position)
        };
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        Check(hits.Count > 0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) ==
            target.gameObject, "Blocked button " + path + " by " + (hits.Count > 0 ? hits[0].gameObject.name : "none"));
        ExecuteEvents.Execute(target.gameObject, pointer, ExecuteEvents.pointerClickHandler);
    }

    static IEnumerator Play()
    {
        yield return null;
        string folder = Path.Combine("Temp", "Boards-" + Guid.NewGuid().ToString("N"));
        SaveSlots.TestFolder = folder;
        SaveSlots.Create(null);
        var before = JsonUtility.ToJson(SaveSlots.Current);
        var walker = Object.FindAnyObjectByType<LandscapeWalkTest>();
        var avatar = walker.GetComponent<BattlePlayerView>();
        var boards = Object.FindAnyObjectByType<RangeBoards>();
        Check(boards && RangeBuild.All.Length == 6, "Expected two boards and six builds");

        var left = boards.transform.Find("Tavern_Prefab_Range_Panel_B");
        var right = boards.transform.Find("Tavern_Prefab_Range_Panel_A");
        var gap = left.GetComponent<Collider>().bounds.min.z - right.GetComponent<Collider>().bounds.max.z;
        Check(gap > .6f, "Board spacing");

        void Visit(float x, float z, float yaw, bool thirdPerson)
        {
            walker.Restore(new LandscapeWalkTest.Snapshot { position = new Vector3(x, .02f, z), yaw = yaw });
            avatar.RestoreView(thirdPerson);
            Physics.SyncTransforms();
        }

        Visit(-13, left.position.z, 90, false);
        yield return null;
        var range = walker.ActiveBattle;
        Check(range && range.BoardHint == null && !range.TryOpenRoomInteraction(), "Too far");
        var prompt = walker.transform.Find("Room interaction prompt/Keycap");
        var hint = prompt.Find("Hint").GetComponent<Text>();
        var normalPrompt = (hint.font, hint.fontStyle);
        Visit(-11, left.position.z, 270, false);
        yield return null;
        Check(range.BoardHint == null && !range.TryOpenRoomInteraction(), "Facing away");
        Visit(-11, (left.position.z + right.position.z) * .5f, 90, false);
        yield return null;
        Check(range.BoardHint == null && !range.TryOpenRoomInteraction(), "Between boards");
        Visit(-11, left.position.z, 90, true);
        yield return null;
        Check(range.BoardHint == Loc.T("board.pick"), "Third-person left");
        Check(hint.text == range.BoardHint &&
            prompt.Find("F").GetComponent<Text>().text == GameSettings.Caption(GameSettings.Key(GameAction.Interact)),
            "Incorrect board prompt");
        var face = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Game/Res/Font/Common/Common_Font_MaokenShijinHei.ttf");
        var timer = (Text)new SerializedObject(range.Hud).FindProperty("timerText").objectReferenceValue;
        Check(face && timer.font, "Missing HUD fonts");
        void CheckFonts(Transform root)
        {
            foreach (var text in root.GetComponentsInChildren<Text>(true))
            {
                bool number = text.name is "Rank" or "Time" or "Slots" or "Page";
                Check(text.font == (number ? timer.font : face), "Wrong board font " + text.name);
            }
        }
        CheckFonts(boards.transform);
        CheckFonts(prompt);
        Debug.Log($"BOARD gap {gap:F3} m, text {face.name}, counters {timer.font.name}");
        var start = range.Gun;
        Check(range.TryOpenRoomInteraction(), "Open");
        yield return null;
        var panel = GameObject.Find("Range boards").transform.Find("Conversation");
        Check(!walker.enabled && !range.Hud.gameObject.activeSelf && !range.TryOpenRoomInteraction() &&
            Time.timeScale == 0f, "Menu must capture input");
        Click(panel, "Loadouts/" + RangeBuild.All[1].Id);
        var loadouts = panel.Find("Loadouts");
        var confirm = loadouts.Find("Equip");
        Check(!loadouts.Find("Play style") && !loadouts.Find("Scope"), "Unexpected loadout notes");
        CheckFonts(loadouts);
        Click(panel, "CloseButton");
        Check(walker.enabled && range.Hud.gameObject.activeSelf && range.Gun == start &&
            Time.timeScale == 1f, "Preview mutated range");
        Visit(-11, left.position.z, 90, false);
        yield return null;

        var detail = loadouts.GetComponentInChildren<PartDetailView>(true);
        static Rect ScreenRect(Transform target)
        {
            var rect = (RectTransform)target;
            Vector2 min = rect.TransformPoint(rect.rect.min);
            Vector2 max = rect.TransformPoint(rect.rect.max);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
        void CheckPopup(Transform anchor)
        {
            var popup = ScreenRect(detail.transform);
            Check(Mathf.Approximately(detail.transform.lossyScale.x / panel.parent.lossyScale.x, 1.3f) &&
                !popup.Overlaps(ScreenRect(anchor)) && !popup.Overlaps(ScreenRect(confirm)), "Tooltip bounds " + anchor.name);
        }

        int cores = 0, plugins = 0;
        var weapons = new HashSet<Part>();
        foreach (var build in RangeBuild.All)
        {
            Check(range.BoardHint == Loc.T("board.pick") && range.TryOpenRoomInteraction(), "First-person left");
            yield return null;
            Click(panel, "Loadouts/" + build.Id);
            Check(panel.Find("Loadouts/Selected build").GetComponent<Text>().text == build.Name, build.Id);
            Check(confirm.GetComponentInChildren<Text>().text == Loc.T("board.apply"), "Select button");
            for (int i = 0; i < 2; i++)
            {
                var spec = i == 0 ? build.Primary : build.Secondary;
                weapons.Add(spec.Frame);
                var row = panel.Find("Loadouts/Weapon " + (i + 1));
                var preview = row.GetComponentInChildren<StationWeaponPreview>();
                Check(preview.picture.texture, "Weapon preview");
                preview.OnPointerEnter(null);
                Check(detail.title.text == GameText.Weapon(spec.Frame), "Weapon tooltip");
                CheckPopup(preview.transform);
                preview.OnPointerExit(null);
                for (int j = 0; j < spec.Slots.Length; j++)
                {
                    Part kind = spec.Slots[j];
                    if (Parts.IsBullet(kind)) cores++; else plugins++;
                    var slot = row.Find("Slot " + (j + 1));
                    var image = slot.Find("Part").GetComponent<Image>();
                    Check(image.isActiveAndEnabled && image.sprite == range.Menus.PartVisuals.IconFor(kind), "Icon " + kind);
                    var target = slot.GetComponent<PartSlotTarget>();
                    target.OnPointerEnter(null);
                    Check(detail.title.text == GameText.PartName(kind), "Slot tooltip " + kind);
                    CheckPopup(slot);
                    target.OnPointerExit(null);
                }
            }
            range.Range.Combined.Record(Time.time, 10);
            Click(panel, "Loadouts/Equip");
            Check(range.Range.Combined.Total == 0 && RangeBuild.Equipped(range) == build &&
                range.EquippedFrame == build.Primary.Frame && walker.enabled, "Replacement " + build.Id);
            int owned = 0;
            foreach (var weapon in range.Menus.WeaponChoices) if (range.OwnsWeapon(weapon)) owned++;
            Check(owned == 2 && range.Run.ActiveSlots == build.Primary.Slots.Length, "Stale carried weapon");
            range.OpenStationLoadout();
            range.SelectStationWeapon(range.PracticeWeaponAt(1));
            range.Resume();
            Check(range.EquippedFrame == build.Secondary.Frame && range.Run.ActiveSlots == build.Secondary.Slots.Length
                && RangeBuild.Equipped(range) == build, "Draw slot two");
            yield return null;
        }
        Debug.Log($"BOARD preview/equip {weapons.Count} weapons, {cores} cores, {plugins} plugins");
        Check(weapons.Count == 12 && cores == 17 && plugins == 102, "Incomplete presets");
        range.OpenStationLoadout();
        int replacement = Array.FindIndex(range.Run.Bag, v => v?.Kind == Part.Amplifier);
        Check(range.MovePart(range.Run.Equipment.Length + replacement, 0), "Manual edit");
        range.Resume();
        Check(RangeBuild.Equipped(range) == null,
            "Manually edited gun labelled as a preset");

        Visit(-11, right.position.z, 90, true);
        yield return null;
        Check(range.BoardHint == Loc.T("board.view") && range.TryOpenRoomInteraction(), "Third-person right");
        yield return null;
        Check(panel.Find("Ranking/Empty").gameObject.activeInHierarchy, "Empty board");
        Check(!panel.Find("Ranking/Rule"), "Unexpected ranking note");
        Click(panel, "CloseButton");
        File.WriteAllText(Path.Combine(folder, "challenge.jsonl"),
            "{\"nickname\":\"Legacy\",\"centiseconds\":50500}\n");
        for (int i = 5; i >= 0; i--)
        {
            range.ApplyRoomBuild(RangeBuild.All[i]);
            ChallengeScores.Record("Visitor " + i, 350f + i, "Map02", range);
        }
        // Equip something different after recording to detect any live-rack leakage.
        range.ApplyRoomBuild(RangeBuild.All[4]);
        var current = range.Gun;
        Visit(-11, right.position.z, 90, false);
        yield return null;
        Check(range.BoardHint == Loc.T("board.view") && range.TryOpenRoomInteraction(), "First-person right");
        yield return null;
        var line = panel.Find("Ranking/Table/Score 0");
        Check(line.Find("Name").GetComponent<Text>().text == "Visitor 0" &&
            line.Find("Map").GetComponent<Text>().text == Loc.T("challenge.map2") &&
            !line.Find("Build") && !panel.Find("Ranking/Table/board.build"), "Fastest first, no build column");
        var pointer = new PointerEventData(EventSystem.current);
        var previewCard = panel.Find("Ranking/Gear preview");
        ExecuteEvents.Execute(line.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
        Check(previewCard.gameObject.activeInHierarchy && !previewCard.GetComponent<CanvasGroup>().blocksRaycasts,
            "Hover card must not block a row");
        var first = RangeBuild.All[0];
        for (int i = 0; i < 2; i++)
        {
            var spec = i == 0 ? first.Primary : first.Secondary;
            var weapon = previewCard.Find("Weapon " + (i + 1));
            Check(weapon.Find("Weapon").GetComponent<Text>().text == GameText.Weapon(spec.Frame), "Saved gun name");
            for (int j = 0; j < spec.Slots.Length; j++)
            {
                var icon = weapon.Find("Slot " + (j + 1) + "/Part").GetComponent<Image>();
                Check(icon.isActiveAndEnabled && icon.sprite == range.Menus.PartVisuals.IconFor(spec.Slots[j]),
                    "Saved icon " + spec.Slots[j]);
            }
        }
        ExecuteEvents.Execute(line.gameObject, pointer, ExecuteEvents.pointerExitHandler);
        Check(!previewCard.gameObject.activeSelf, "Stale preview");
        ExecuteEvents.Execute(line.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
        Click(panel, "Ranking/Table/Score 0");
        yield return null;
        var report = panel.Find("Score details");
        Check(report.gameObject.activeInHierarchy && !line.gameObject.activeInHierarchy &&
            report.Find("Name").GetComponent<Text>().text == "Visitor 0", "Dedicated page");
        var reportPopup = report.GetComponentInChildren<PartDetailView>(true);
        var second = report.Find("Weapon 2");
        var gunPreview = second.GetComponentInChildren<StationWeaponPreview>();
        Check(gunPreview.picture.texture, "Saved model");
        gunPreview.OnPointerEnter(null);
        Check(reportPopup.title.text == GameText.Weapon(first.Secondary.Frame), "Saved weapon tooltip");
        gunPreview.OnPointerExit(null);
        var plugin = second.Find("Slot 1").GetComponent<PartSlotTarget>();
        plugin.OnPointerEnter(null);
        Check(reportPopup.title.text == GameText.PartName(first.Secondary.Slots[0]), "Saved part tooltip");
        plugin.OnPointerExit(null);
        Click(panel, "Score details/Back");
        yield return null;
        Click(panel, "Ranking/Pages/Next");
        CheckFonts(panel.Find("Ranking"));
        CheckFonts(right);
        Check(line.Find("Name").GetComponent<Text>().text == "Legacy" &&
            line.Find("Map").GetComponent<Text>().text == "—", "Legacy local result");
        ExecuteEvents.Execute(line.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
        Check(previewCard.Find("Empty").gameObject.activeInHierarchy &&
            !previewCard.Find("Weapon 1").gameObject.activeInHierarchy, "No invented legacy loadout");
        Click(panel, "Ranking/Table/Score 0");
        yield return null;
        Check(report.Find("Empty").gameObject.activeInHierarchy &&
            !report.Find("Weapon 1").gameObject.activeInHierarchy, "Stale legacy details");
        Click(panel, "Score details/Back");
        yield return null;
        Check(line.Find("Name").GetComponent<Text>().text == "Legacy" && range.Gun == current &&
            RangeBuild.Equipped(range) == RangeBuild.All[4], "Keep page and current equipment");
        Debug.Log("BOARD SCORE SNAPSHOT / HOVER / DETAILS / LEGACY PASS");
        Click(panel, "Ranking/Pages/Previous");
        Click(panel, "CloseButton");
        Visit(-13, right.position.z, 90, false);
        yield return null;
        Check(hint.font == normalPrompt.font && hint.fontStyle == normalPrompt.fontStyle, "Room prompt not restored");
        Check(walker.enabled && range.Hud.gameObject.activeSelf && before == JsonUtility.ToJson(SaveSlots.Current) &&
            RunContext.Unclaimed == null && BattleSession.StartingLoadout == null, "Changed adventure data");
        Visit(-15.2f, -2f, 270, true);
        yield return null;
        var burst = CheckFireworks(range);
        while (burst.MoveNext()) yield return null;
        Check(before == JsonUtility.ToJson(SaveSlots.Current), "Reload wrote to adventure");
        SaveSlots.Reset();
        SaveSlots.TestFolder = null;
        Directory.Delete(folder, true);
    }

    static IEnumerator CheckFireworks(BattleSession range)
    {
        float oldStep = Time.captureDeltaTime;
        Time.captureDeltaTime = .025f;
        range.ApplyRoomBuild(Array.Find(RangeBuild.All, b => b.Id == "B57"));
        yield return null;
        var gun = range.Gun;
        var origin = range.PlayerAimPosition;
        var fx = gun.Effects;
        Check(fx.Fireworks == 24 && gun.TryFire(out _), "Firework pair and mirror");
        gun.StartReload();
        yield return null;
        var model = S.Infrastructure.Content.ContentCatalog.FireworkMesh;
        var shots = Array.FindAll(Object.FindObjectsByType<BattleProjectile>(),
            p => p.GetComponent<MeshFilter>().sharedMesh == model);
        Check(model && shots.Length == fx.Fireworks, "Missing P40 models");
        Check(Array.FindAll(shots, p => p.GetComponent<Renderer>().enabled).Length == 1,
            "Only the rising shell should be visible");
        float peak = 0f, duringFlash = 0f;
        for (int i = 1; i <= 58; i++)
        {
            yield return null;
            foreach (var p in shots)
            {
                var d = p.transform.position - origin;
                float radius = new Vector2(d.x, d.z).magnitude;
                if (i == 12) Check(radius < .001f, "Separated before the flash");
                if (i == 21)
                {
                    Check(p.GetComponent<Renderer>().enabled, "Missing spark after the flash");
                    duringFlash = Mathf.Max(duringFlash, radius);
                }
                peak = Mathf.Max(peak, d.y);
            }
        }
        Check(Mathf.Abs(peak - 3.64f) < .01f, "Indoor firework height");
        Check(range.Range.Combined.Total == 0, "Early damage during 1.5 s spread");
        var fan = new HashSet<int>();
        float near = float.MaxValue, far = 0f;
        foreach (var p in shots)
        {
            var d = p.transform.position - origin;
            Check(p.isActiveAndEnabled && d.y > 3f, "Firework failed to rise");
            float radius = new Vector2(d.x, d.z).magnitude;
            near = Mathf.Min(near, radius);
            far = Mathf.Max(far, radius);
            fan.Add(Mathf.RoundToInt(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg));
        }
        Check(fan.Count == shots.Length, "Overlapping launch directions");
        Check(far > duringFlash && far - near > .5f, "Petals need varied reach and room to spread");
        for (int i = 0; i < 80 && range.Range.Combined.Total == 0; i++) yield return null;
        Check(range.Range.Combined.Total > 0, "No homing impacts");

        // The firing distance and the detection radius are distinct. Test on the vertical
        // through the highest target so the other dummies cannot be inside the outer sphere.
        var high = range.Range.Targets[0];
        foreach (var actor in range.Range.Targets) if (actor.Aim.y > high.Aim.y) high = actor;
        var shot = BattleSession.Fragment(range.EquippedFrame, 1f, fx.FireworkSpeed, fx.FireworkLife, 1f);
        shot.Kind = Part.Fireworks;
        shot.Trajectory = Part.Homing;
        shot.SeekRadius = fx.FireworkRadius;
        var flight = new PartFlight();
        Vector3 Step(float height) => flight.Step(range, shot, high.Aim + Vector3.up * height,
            Vector3.forward, shot.Speed, .025f);
        Check(Mathf.Abs(Step(55.05f).y) < .0001f, "Acquired outside 55 m");
        flight.Reset();
        var step = Step(54.95f);
        Check(step.y < 0f && Mathf.Abs(step.magnitude - .45f) < .0001f &&
            Vector3.Angle(step, Vector3.forward) <= 6.01f, "Speed or steering limit");
        Check(FireworkBurst.Duration == 1.5f && shot.Life == 15f, "Independent flight timers");
        Time.captureDeltaTime = oldStep;
        Debug.Log("BOARD P40 RELOAD / SPREAD / 55 M / STEERING / IMPACT PASS");
    }
}
