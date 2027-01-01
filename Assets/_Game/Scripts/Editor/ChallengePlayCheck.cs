using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using S;
using S.AppServices;
using S.Battle;
using S.Battle.UI;
using S.Core;
using S.Core.Balance;
using S.Core.Spawning;
using S.Player;
using S.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Batch-only. Drive a real tavern visit, clear each spawn immediately to measure
// maximum throughput, then check both victory and defeat against a disposable slot.
public static class ChallengePlayCheck
{
    const string Armed = "Arena.Challenge.Check";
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
            if (steps == null) { deadline = EditorApplication.timeSinceStartup + 480; steps = Play(); }
            Check(EditorApplication.timeSinceStartup < deadline, "Timeout");
            if (steps.MoveNext()) return;
            Debug.Log("CHALLENGE PLAY PASS");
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

    static IEnumerator Play()
    {
        yield return null;
        Time.captureDeltaTime = .1f;
        var folder = Path.Combine("Temp", "Challenge-" + Guid.NewGuid().ToString("N"));
        SaveSlots.TestFolder = folder;
        SaveSlots.Create(null);
        string before = JsonUtility.ToJson(SaveSlots.Current);
        var prompt = Object.FindAnyObjectByType<StartRoomKeyPrompt>();
        var walker = prompt.GetComponent<LandscapeWalkTest>();
        var gate = Object.FindAnyObjectByType<ChallengePortal>();
        Check(gate && !walker.ActiveBattle && Object.FindObjectsByType<StartRoomPortal>().Length == 1 &&
            Object.FindObjectsByType<ChallengePortal>().Length == 1, "Portal identity");
        var veil = gate.transform.Find("C1_MoonGate").GetComponent<MeshRenderer>();
        var surface = veil.sharedMaterial;
        var props = new MaterialPropertyBlock();
        veil.GetPropertyBlock(props);
        Check(surface && surface.HasProperty("_Transit") && props.GetFloat("_BattleExit") == 1f &&
            props.GetFloat("_MapPalette") == 0f, "Idle battle exit");
        var portrait = gate.transform.Find("Boss portrait/Portrait Mask/Portrait").GetComponent<Image>();
        Check(portrait.sprite && portrait.sprite.name == "ArenaHud_icon_TideBoss" && !portrait.raycastTarget &&
            portrait.transform.position.y > veil.transform.position.y, "Boss portrait above the gate");
        void Visit(Vector3 position, float yaw)
        {
            walker.Restore(new LandscapeWalkTest.Snapshot { position = position, yaw = yaw });
            Physics.SyncTransforms();
        }
        Visit(new Vector3(-6.5f, .02f, -.55f), 270f);
        yield return null;
        Check(!walker.ActiveBattle && !GameObject.Find("Challenge maps"), "Old lobby entrance");

        Visit(new Vector3(-11.6f, .02f, 6.54f), 90f);
        yield return null;
        var range = walker.ActiveBattle;
        Check(range && range.InRoomRange && range.CanUseRoomStation && !range.ChallengePromptVisible &&
            range.TryOpenRoomInteraction() && range.Screen == ScreenState.Bag, "Practice workbench");
        void Install(Part kind, int level, int slot)
        {
            range.SelectPracticeTier(level);
            int part = Array.FindIndex(range.Run.Bag, item => item?.Kind == kind);
            Check(part >= 0 && range.MovePart(range.Run.Equipment.Length + part, slot), "Fit " + kind);
        }
        Install(Part.Amplifier, 2, 3);
        range.Resume();
        range.CyclePracticeWeapon();
        var returned = range.EquippedFrame;
        range.CyclePracticeWeapon();
        var spot = gate.transform.position + gate.transform.forward * 2f + Vector3.up * .02f;
        Visit(spot, 0f);
        yield return null;
        Check(!range.TryOpenRoomInteraction(), "Challenge behind player");
        Visit(spot, 180f);
        yield return null;
        string key = GameSettings.Caption(GameSettings.Key(GameAction.Interact));
        Check(range == walker.ActiveBattle && range.InteractionPrompt == $"[{key}]" &&
            range.TryOpenRoomInteraction(), "Challenge unreachable inside range");
        var panel = GameObject.Find("Challenge maps").transform.Find("Conversation");
        Check(!walker.enabled && !range.Hud.gameObject.activeSelf && !range.TryOpenRoomInteraction(),
            "Range must yield movement, controls and HUD");
        Check(!panel.Find("Line").gameObject.activeSelf && panel.Find("Name").GetComponent<Text>().text ==
            Loc.T("challenge.title") && !SceneLoadingView.PortalActive, "Map selector title and timing");
        var entry = panel.Find("Challenge entry");
        var nickname = entry.Find("Nickname").GetComponent<InputField>();
        var choose = entry.Find("Choose map").GetComponent<Button>();
        Check(entry.gameObject.activeInHierarchy && !panel.Find("Map01").gameObject.activeSelf &&
            entry.Find("Empty").gameObject.activeSelf, "Nickname and empty leaderboard");
        nickname.text = "   ";
        choose.onClick.Invoke();
        panel.Find("Map08").GetComponent<Button>().onClick.Invoke();
        Check(!choose.IsInteractable() && !SceneLoadingView.IsLoading && entry.gameObject.activeSelf, "Empty nickname");
        nickname.text = " 测试F08 ";
        nickname.onSubmit.Invoke(nickname.text);
        Check(!entry.gameObject.activeSelf, "Nickname confirmation");
        var previews = new HashSet<Rect>();
        foreach (string id in RunContext.AvailableMaps())
        {
            var tile = panel.Find(id);
            var preview = tile.Find("Preview").GetComponent<RawImage>();
            Check(tile.GetComponent<Button>().IsInteractable() && preview.texture && previews.Add(preview.uvRect), id);
        }
        panel.Find("Cancel").GetComponent<Button>().onClick.Invoke();
        Check(walker.enabled && range.Hud.gameObject.activeSelf && !panel.gameObject.activeInHierarchy &&
            !SceneLoadingView.IsLoading && !SceneLoadingView.PortalActive, "Cancel without travel");
        // Change the build after cancelling. The reused panel must take a fresh snapshot.
        range.OpenStationLoadout();
        Install(Part.Burn, 3, 2);
        Install(Part.Magazine, 1, 4);
        range.Resume();
        var active = range.EquippedFrame;
        var frames = new Part[2];
        var racks = new BattleSession.Item[2][];
        for (int i = 0; i < frames.Length; i++)
        {
            var weapon = range.PracticeWeaponAt(i);
            frames[i] = weapon.Frame;
            racks[i] = BattleSession.Item.Capture(range.RackFor(weapon));
        }
        Check(frames[1] == active && !Array.Exists(frames, f => f == returned), "Range slot order");
        void CheckBuild(BattleSession session)
        {
            Check(session.EquippedFrame == active && session.Run.Equipment == session.RackFor(session.PracticeWeaponAt(1)),
                "Active range weapon");
            Check(!Array.Exists(session.Menus.WeaponChoices, w => w.Frame == returned && session.OwnsWeapon(w)),
                "Stored gun imported");
            for (int i = 0; i < frames.Length; i++)
            {
                var weapon = session.PracticeWeaponAt(i);
                Check(weapon && weapon.Frame == frames[i], "Slot " + i);
                var gun = session.GunFor(weapon);
                Check(gun.Ammo == gun.Capacity, "Fresh magazine");
                var rack = session.RackFor(weapon);
                for (int j = 0; j < rack.Length; j++)
                {
                    var target = racks[i][j];
                    Check(target.level == 0 ? rack[j] == null :
                        rack[j]?.Kind == target.kind && rack[j].Level == target.level, $"Rack {i}/{j}");
                }
            }
        }
        var avatar = walker.GetComponent<BattlePlayerView>();
        avatar.RestoreView(false);
        yield return null;
        Check(range.ChallengePromptVisible && range.TryOpenRoomInteraction(), "Reopen in first person");
        Debug.Log("RANGE WORKBENCH AND CHALLENGE GATE PASS");
        Check(!panel.Find("Practice").gameObject.activeSelf && !panel.Find("IconStyle").gameObject.activeSelf,
            "No challenge preset buttons");
        Check(entry.gameObject.activeSelf && ChallengeScores.Read().Count == 0, "Cancelled attempt");
        nickname.text = " 试炼F8 ";
        choose.onClick.Invoke();
        panel.Find("Map08").GetComponent<Button>().onClick.Invoke();
        Check(SceneLoadingView.IsLoading && SceneLoadingView.PortalActive && !panel.gameObject.activeInHierarchy &&
            !walker.enabled && !range.Hud.gameObject.activeSelf, "Challenge departure");
        veil.GetPropertyBlock(props);
        var overlay = Object.FindAnyObjectByType<SceneLoadingView>().GetComponent<Image>().material;
        Check(overlay.shader == surface.shader && overlay.GetFloat("_Transit") == 1f &&
            overlay.GetFloat("_BattleExit") == 1f && overlay.GetFloat("_MapPalette") == 1f &&
            overlay.GetColor("_Current") == props.GetColor("_Current") &&
            overlay.GetColor("_Porcelain") == props.GetColor("_Porcelain"), "Destination palette");
        while (!SceneLoadingView.Covered) yield return null;
        Check(overlay.GetFloat("_Expand") == 1f, "Portal cover");
        bool revealed = false;
        while (SceneLoadingView.IsLoading)
        {
            revealed |= overlay.GetFloat("_Reveal") > 0f && Time.timeScale == 0f;
            yield return null;
        }
        Check(revealed && !SceneLoadingView.PortalActive && Time.timeScale == 1f, "Portal reveal and resume");
        Debug.Log("CHALLENGE PORTAL TRANSITION PASS");
        var game = Object.FindAnyObjectByType<BattleSession>();
        Check(game.IsChallenge && game.FinalStage && !game.IsTestBattle && game.Stage == 4 && game.MapId == "Map08", "Mode");
        CheckBuild(game);
        Check(game.Run.Level == RunState.MaxLevel && game.Run.Bag.Length == game.Catalog.Economy.BagCapacity &&
            game.Run.FreeBagSlots == game.Run.Bag.Length, "Range catalogue leaked into challenge");
        Debug.Log("CHALLENGE RANGE LOADOUT PASS");
        var d = game.Director;
        var baseline = new RunDirector(game.waves, stage: 4);
        // The clock can already have advanced during the loading fade.
        baseline.Restore(d.Capture());
        Check(Mathf.Approximately(d.SpawnHealth(false, false, false), baseline.SpawnHealth(false, false, false)), "HP");
        var shots = new ChallengeWaves();
        shots.Update(.1f);
        Check(!shots.TryIntercept(32), "Opening interception");
        shots.Update(.25f);
        Check(shots.TryIntercept(80) && !shots.TryIntercept(82.9f) && shots.TryIntercept(83), "Shared shot cooldown");
        shots.Update(.32f);
        Check(shots.Number == 2 && shots.TryIntercept(102), "Second tide continues until 34%");
        var crowded = new RunDirector(game.waves, stage: 4, challenge: true);
        for (int i = 0; i < crowded.Timeline.Stage.Seconds * 10; i++)
        {
            crowded.Tick(.1f, 100, out int count, out _, out _);
            Check(count == 0 && crowded.Timeline.Budget == 0 && crowded.Cap <= game.waves.endCap + 12,
                "Full arena must not accumulate reinforcements");
        }
        game.Pause();
        float frozen = d.Elapsed;
        yield return null;
        Check(d.Elapsed == frozen, "Paused clock");
        game.Resume();
        var timer = (Text)new SerializedObject(game.Hud).FindProperty("timerText").objectReferenceValue;
        string initialTime = timer.text;
        UnityEngine.Random.InitState(731);
        int[] spawns = new int[ChallengeWaves.Count];
        int leaders = 0, adds = 0;
        float bossAt = 0, lastElite = -100;
        float stageSeconds = d.Timeline.Stage.Seconds;
        while (d.Elapsed < stageSeconds * 1.25f + 15f)
        {
            yield return null;
            Check(game.Playing, "Unexpected screen " + game.Screen);
            Check(!timer.transform.parent.Find("Challenge wave"), "Unexpected challenge hint beside timer");
            var tide = d.Timeline.Challenge;
            Check(d.BossPhase || tide.Rate > 0f, "Unexpected challenge wave break");
            foreach (var actor in Object.FindObjectsByType<BattleEnemy>())
            {
                if (actor.IsDead || actor.IsBoss) continue;
                if (actor.BossAdd)
                {
                    Check(d.Elapsed >= bossAt + 5.9f, "Boss opening");
                    adds++;
                }
                else
                {
                    if (actor.GroupRole == PackRole.Leader)
                    {
                        Check(d.Elapsed - lastElite > 34.9f, "Elite spacing");
                        lastElite = d.Elapsed;
                        leaders++;
                    }
                    else spawns[tide.Index]++;
                }
                Check(actor.Hit(float.MaxValue), "Kill");
            }
            if (!game.Boss) continue;
            if (bossAt == 0) bossAt = d.Elapsed;
            if (d.Elapsed - bossAt > 10) break;
        }
        Check(timer.isActiveAndEnabled && timer.text != initialTime, "Challenge timer missing or stalled");
        Debug.Log($"CHALLENGE HUD PASS timer={timer.text}");
        Debug.Log($"CHALLENGE waves={string.Join(",", spawns)} elites={leaders} boss={bossAt:F1} adds={adds}");
        var world = game.CaptureBattle().world;
        Check(world.shops.Length == 0 && world.stations.Length == 0 &&
            world.chests.Length == 0 && game.UnopenedChests == 0, "Unexpected challenge supplies");
        Check(leaders == 6 && adds > 0 && Array.TrueForAll(spawns, n => n > 0), "Missing spawns");
        // Changes during the run must never overwrite the original challenge loadout.
        Check(game.Run.Move(4, game.Run.Equipment.Length), "Change challenge build");
        game.Gun.Refresh();
        Check(d.Progress == 1f && bossAt >= stageSeconds * .8f && bossAt <= stageSeconds * 1.25f + .6f &&
            game.Boss && game.Boss.Hit(float.MaxValue), "Boss at full threat");
        Check(game.Playing && game.Clearing && !game.Travel(), "Wait for boss retirement");
        while (game.Clearing) yield return null;
        Check(ChallengeScores.Read().Count == 0, "Exit required for leaderboard");
        Check(game.CanExit && game.ExitPortal && !game.AlternatePortal, "Missing challenge exit");
        Check(!timer.transform.parent.Find("Challenge wave"), "Unexpected challenge exit hint beside timer");
        Check(game.ExitPortal.GetComponentInChildren<MeshRenderer>().sharedMaterial == surface,
            "The challenge gate and boss exit must share the same material");
        var controller = game.GetComponent<CharacterController>();
        controller.enabled = false;
        game.transform.position = game.ExitPortal.position - game.ExitPortal.forward * 1.1f;
        controller.enabled = true;
        Physics.SyncTransforms();
        yield return null;
        Check(game.InteractionPrompt == GameSettings.Caption(GameSettings.Key(GameAction.Interact)) +
            "  " + Loc.T("battle.enterPortal"), "Missing challenge exit prompt");
        game.InteractNearby();
        Check(game.Screen == ScreenState.Victory && SceneLoadingView.PortalActive && !game.CanExit,
            "Single-stage settlement");
        Check(before == JsonUtility.ToJson(SaveSlots.Current), "Victory mutated profile");
        var settlement = Object.FindAnyObjectByType<BattleSettlementView>();
        var scores = ChallengeScores.Read();
        Check(scores.Count == 1 && scores[0].nickname == "试炼F8" &&
            scores[0].centiseconds == ChallengeScores.TimeValue(game.TotalElapsed) && !game.Travel(), "Score");
        var carried = scores[0].weapons;
        Check(carried?.Length == 2 && carried[1].rack[4].level == 0 && racks[1][4].level != 0,
            "Leaderboard used the starting loadout or the bag");
        for (int i = 0; i < carried.Length; i++)
        {
            var held = game.PracticeWeaponAt(i);
            var actual = BattleSession.Item.Capture(game.RackFor(held));
            Check(carried[i].frame == held.Frame && carried[i].rack.Length == GunStats.For(held.Frame).Slots,
                "Leaderboard weapon " + i);
            for (int j = 0; j < carried[i].rack.Length; j++)
                Check(carried[i].rack[j].Equals(actual[j]), $"Leaderboard rack {i}/{j}");
        }
        Debug.Log("CHALLENGE FINISH GEAR PASS");
        Check(settlement.layout.Find("Summary/Character").GetComponent<Text>().text == scores[0].nickname &&
            settlement.layout.Find("Summary/Time/Value").GetComponent<Text>().text ==
            ChallengeScores.Format(scores[0].centiseconds), "Settlement matches leaderboard");
        var retry = settlement.layout.Find("Challenge retry").GetComponent<Button>();
        while (!retry.IsInteractable()) yield return null;
        Check(SceneLoadingView.Covered && !SceneLoadingView.IsLoading, "Wait for challenge destination");
        retry.onClick.Invoke();
        Check(SceneLoadingView.IsLoading, "Retry did not start a transfer");
        while (SceneLoadingView.IsLoading) yield return null;
        game = Object.FindAnyObjectByType<BattleSession>();
        Check(game.ChallengeNickname == "试炼F8" && game.IsChallenge && game.MapId == "Map08" && game.Run.Bag[0] == null, "Restart");
        CheckBuild(game);
        Debug.Log("CHALLENGE RETRY LOADOUT PASS");
        game.Pause();
        var pause = game.Hud.GetComponentInChildren<BattlePauseView>();
        while (!pause.actions.interactable) yield return null;
        var pointer = new PointerEventData(EventSystem.current);
        var hits = new List<RaycastResult>();
        void HoverGun(Text label, Part frame)
        {
            var rect = label.rectTransform;
            pointer.position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            EventSystem.current.RaycastAll(pointer, hits);
            Check(hits.Count > 0 && hits[0].gameObject == label.gameObject, "Pause weapon raycast " + label.text);
            ExecuteEvents.Execute(label.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
            Check(pause.detail.gameObject.activeInHierarchy && pause.detail.title.text == GameText.Weapon(frame) &&
                pause.detail.description.text == PartDetailView.GunDescription(frame) &&
                pause.detail.weaponEffect.text.Replace("\n", "") == GameText.WeaponEffect(frame, true), "Pause weapon details " + frame);
            ExecuteEvents.Execute(label.gameObject, pointer, ExecuteEvents.pointerExitHandler);
        }
        HoverGun(pause.weapon, active);
        HoverGun(pause.secondaryName, frames[0]);
        ExecuteEvents.Execute(pause.equipment[0].target.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
        Check(!pause.detail.weaponEffect.gameObject.activeSelf && pause.detail.tag.enabled,
            "Returning from weapon to part hover");
        ExecuteEvents.Execute(pause.equipment[0].target.gameObject, pointer, ExecuteEvents.pointerExitHandler);
        Debug.Log("PAUSE BOTH WEAPON TOOLTIPS PASS");
        game.GiveUp();
        Check(game.Screen == ScreenState.Defeat && before == JsonUtility.ToJson(SaveSlots.Current), "Defeat");
        settlement = game.Hud.GetComponentInChildren<BattleSettlementView>();
        var back = settlement.layout.Find("Return").GetComponent<Button>();
        while (!back.IsInteractable()) yield return null;
        back.onClick.Invoke();
        while (SceneLoadingView.IsLoading) yield return null;
        Check(Object.FindAnyObjectByType<ChallengePortal>() && BattleSession.StartingLoadout == null &&
            Time.timeScale == 1f && Object.FindAnyObjectByType<LandscapeWalkTest>().isActiveAndEnabled, "Return");
        walker = Object.FindAnyObjectByType<LandscapeWalkTest>();
        Visit(spot, 180f);
        yield return null;
        CheckBuild(walker.ActiveBattle);
        Check(walker.ActiveBattle.Run.Bag.Length == Parts.Count, "Range catalogue missing on return");
        Debug.Log("CHALLENGE RETURN LOADOUT PASS");
        Check(before == JsonUtility.ToJson(SaveSlots.Current), "Return mutated profile");
        Check(ChallengeScores.Read().Count == 1 && walker.ActiveBattle.TryOpenRoomInteraction(), "Defeat excluded");
        panel = GameObject.Find("Challenge maps").transform.Find("Conversation");
        entry = panel.Find("Challenge entry");
        Check(entry.Find("Name 0").GetComponent<Text>().text.Contains(scores[0].nickname) &&
            entry.Find("Time 0").GetComponent<Text>().text == ChallengeScores.Format(scores[0].centiseconds),
            "Leaderboard after returning to tavern");
        panel.Find("Cancel").GetComponent<Button>().onClick.Invoke();
        SaveSlots.Reset();
        SaveSlots.TestFolder = null;
        Directory.Delete(folder, true);
    }
}
