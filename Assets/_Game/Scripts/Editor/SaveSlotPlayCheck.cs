using System;
using System.Collections;
using System.IO;
using System.Linq;
using S.AppServices;
using S.Battle;
using S.Core;
using S.Core.Progression;
using S.Infrastructure.Flow;
using S.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class SaveSlotPlayCheck
{
    const string Pending = "S.SaveSlotPlayCheck";
    static IEnumerator steps;
    static double deadline;
    static string step;

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only");
        EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path);
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Tick;

    static void Tick()
    {
        if (!SessionState.GetBool(Pending, false) || !Application.isPlaying) return;
        int result = 1;
        try
        {
            if (steps == null)
            {
                SaveSlots.TestFolder = Path.Combine(Application.temporaryCachePath, "SaveCheck-" + Guid.NewGuid());
                deadline = EditorApplication.timeSinceStartup + 120;
                steps = Play();
            }
            Check(EditorApplication.timeSinceStartup < deadline, "timeout");
            if (steps.MoveNext()) return;
            Debug.Log("SAVE PLAY PASS");
            result = 0;
        }
        catch (Exception ex) { Debug.LogException(ex); }
        SessionState.SetBool(Pending, false);
        SaveSlots.Reset();
        if (Directory.Exists(SaveSlots.TestFolder)) Directory.Delete(SaveSlots.TestFolder, true);
        SaveSlots.TestFolder = null;
        EditorApplication.Exit(result);
    }

    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(step + " / " + reason);
    }

    static void Click(string name)
    {
        var button = GameObject.Find(name)?.GetComponent<Button>();
        Check(button && button.IsInteractable(), "button " + name);
        button.onClick.Invoke();
    }

    static IEnumerator Play()
    {
        yield return null;
        step = "create";
        Check(SaveSlots.Latest < 0 && !SaveSlots.Full, "new profile");
        Click("Start Game");
        Check(Object.FindAnyObjectByType<SaveMenu>().slots.Length == SaveSlots.Count, "one card per save");
        Click("读取存档 1");
        while (SceneLoadingView.IsLoading) yield return null;
        Check(SaveSlots.Latest == 0 && Object.FindAnyObjectByType<StartRoomPortal>(), "room");
        var setup = PreparationStore.Load();
        setup.SetPickupRadiusBonus(1.75f);
        PreparationStore.Save(setup);
        RunContext.Begin();
        while (SceneLoadingView.IsLoading) yield return null;
        var game = Object.FindAnyObjectByType<BattleSession>();
        step = "save boss";
        var before = game.CaptureBattle().world;
        game.waves.bossAt = 0;
        while (!game.Boss) yield return null;
        game.Boss.Hit(3);
        float hp = game.Boss.Hp;
        game.DamagePlayer(5);
        game.Run.AwardWater(42);
        game.Run.StoreReward(Part.Amplifier);
        game.Run.AddXp(1);
        game.Gun.TryFire(out _);
        int ammo = game.Gun.Ammo;
        string map = game.MapId;
        float time = game.TotalElapsed, health = game.Hp;
        var position = game.transform.position;
        game.Shields.Add(7);
        game.Shields.Tick(1.25f);
        game.Shields.Add(3);
        game.Pause();
        Check(SaveSlots.Current.inBattle, "missing snapshot");
        SceneFlowService.Load(SceneId.StartMenu);
        while (SceneLoadingView.IsLoading) yield return null;
        step = "resume boss";
        Click("Start Game");
        Click("读取存档 1");
        while (SceneLoadingView.IsLoading) yield return null;
        game = Object.FindAnyObjectByType<BattleSession>();
        Check(game && game.Playing && game.MapId == map && game.TotalElapsed >= time, "map/time");
        Check(game.Boss && game.Boss.Hp == hp && game.Hp == health, "boss/player HP");
        var resumed = game.CaptureBattle();
        Check(resumed.shieldLayers.Length == 2 && game.Shield == 10f &&
            Math.Abs(resumed.shieldLayers[1].remaining - resumed.shieldLayers[0].remaining - 1.25) < .001,
            "Shield timers lost on resume");
        Debug.Log("SHIELD RESUME PASS");
        Check(game.Director.BossPhase && game.Director.Progress == 1 &&
            resumed.world.stationNodes.SequenceEqual(before.stationNodes) &&
            resumed.world.shopNodes.SequenceEqual(before.shopNodes), "boss phase or site rolls lost");
        Check(Vector3.Distance(game.transform.position, position) < .5f, "position");
        Check(game.Run.WaterPoints == 42 && game.Run.Xp == 1 && game.Run.Bag[0]?.Kind == Part.Amplifier &&
            game.Gun.Ammo == ammo, "inventory or ammo");
        var deathGround = game.GroundBelow(game.Boss.transform.position);
        game.Boss.Hit(float.MaxValue);
        while (game.Screen != ScreenState.Upgrade) yield return null;
        game.Choose(1);
        var offers = game.Offers;
        game.SendMessage("OnApplicationQuit");
        SceneFlowService.Load(SceneId.StartMenu);
        while (SceneLoadingView.IsLoading) yield return null;
        step = "resume reward";
        Click("Start Game");
        Click("读取存档 1");
        while (SceneLoadingView.IsLoading) yield return null;
        game = Object.FindAnyObjectByType<BattleSession>();
        Check(game.Screen == ScreenState.Upgrade && game.Offers.SequenceEqual(offers) &&
            game.ChestSelected[1] && game.Run.FusionCharges == 1, "boss reward");
        game.Choose(2);
        MapProgressionCheck.PrimeExitRoll(true);
        game.ConfirmChest();
        Check(game.ExitPortal && Vector3.Distance(game.ExitPortal.position, deathGround) < .1f, "lost boss death on resume");
        step = "resume portal choice";
        var gates = game.CaptureBattle().world;
        Check(game.AlternatePortal && gates.alternateMap != game.NextMap, "missing alternate");
        string next = game.NextMap;
        game.SendMessage("OnApplicationQuit");
        SceneFlowService.Load(SceneId.StartMenu);
        while (SceneLoadingView.IsLoading) yield return null;
        Click("Start Game");
        Click("读取存档 1");
        while (SceneLoadingView.IsLoading) yield return null;
        game = Object.FindAnyObjectByType<BattleSession>();
        Check(game.ExitPortal && game.AlternatePortal && game.NextMap == next &&
            game.CaptureBattle().world.alternateMap == gates.alternateMap &&
            Vector3.Distance(game.ExitPortal.position, gates.portal) < .01f &&
            Vector3.Distance(game.AlternatePortal.position, gates.alternatePortal) < .01f, "portal choice changed");
        Debug.Log("PORTAL RESUME PASS");
        var controller = game.GetComponent<CharacterController>();
        controller.enabled = false;
        game.transform.position = game.ExitPortal.position - game.ExitPortal.forward * 1.1f;
        controller.enabled = true;
        Physics.SyncTransforms();
        game.InteractNearby();
        Check(game.Screen == ScreenState.Loading, "primary portal interaction");
        while (SceneLoadingView.IsLoading) yield return null;
        game = Object.FindAnyObjectByType<BattleSession>();
        Check(game.Stage == 2 && game.MapId == next && SaveSlots.Current.battle.index == 1, "travel");
        if (game.Screen == ScreenState.Contract) game.SelectContract(-1);

        step = "resume level without replay";
        game.Collect(game.Run.Need);
        yield return null;
        var sound = S.SfxRuntime.Instance;
        Check(game.Reward == RewardSource.Level && sound.Stats[(int)S.SfxId.LevelUp].requests == 1 &&
            sound.Stats[(int)S.SfxId.CardReveal].requests > 0, "missing fresh reward feedback");
        game.SendMessage("OnApplicationQuit");
        SceneFlowService.Load(SceneId.StartMenu);
        while (SceneLoadingView.IsLoading) yield return null;
        Click("Start Game");
        Click("读取存档 1");
        while (SceneLoadingView.IsLoading) yield return null;
        game = Object.FindAnyObjectByType<BattleSession>();
        float entered = Time.unscaledTime;
        while (Time.unscaledTime - entered < 1f) yield return null;
        Check(game.Screen == ScreenState.Upgrade && game.Reward == RewardSource.Level &&
            sound.Stats[(int)S.SfxId.LevelUp].requests == 0 && sound.Stats[(int)S.SfxId.CardReveal].requests == 0,
            "restored level replayed");
        game.Choose(-1);
        Check(game.Playing, "restored level unresolved");
        Debug.Log("SFX RESTORE PASS");
        game.Pause();
        game.GiveUp();
        step = "results";
        SceneFlowService.Load(SceneId.StartMenu);
        while (SceneLoadingView.IsLoading) yield return null;
        Check(!SaveSlots.At(0).inBattle && SaveSlots.At(0).result == GameSave.Defeat, "stale combat");
        for (int i = 1; i < SaveSlots.Count; i++)
        {
            Click("Start Game");
            Click($"读取存档 {i + 1}");
            while (SceneLoadingView.IsLoading) yield return null;
            Check(SaveSlots.Latest == i && PreparationStore.Load().PickupRadiusBonus == 0, "slot isolation");
            SceneFlowService.Load(SceneId.StartMenu);
            while (SceneLoadingView.IsLoading) yield return null;
        }
        step = "full";
        Click("Start Game");
        Check(SaveSlots.Full && !SceneLoadingView.IsLoading, "no free slot");
        Click("读取存档 1");
        while (SceneLoadingView.IsLoading) yield return null;
        Check(PreparationStore.Load().Has(MagicItem.Bell) && PreparationStore.Load().PickupRadiusBonus == 1.75f,
            "progress lost after defeat");
        SceneFlowService.Load(SceneId.StartMenu);
        while (SceneLoadingView.IsLoading) yield return null;
        Check(SaveSlots.Latest == 0, "last played");
        Click("Start Game");
        Click("删除存档 1");
        Check(SaveSlots.Full, "deleted without confirmation");
        Click("删除存档 1");
        Check(!SaveSlots.Full && SaveSlots.Latest == SaveSlots.Count - 1, "delete fallback");
        Click("返回");
        Click("Start Game");
        Click("读取存档 1");
        while (SceneLoadingView.IsLoading) yield return null;
        Check(SaveSlots.Full && SaveSlots.Latest == 0 && !PreparationStore.Load().Has(MagicItem.Bell), "reuse");
        step = "victory";
        RunContext.Begin();
        while (SceneLoadingView.IsLoading) yield return null;
        game = Object.FindAnyObjectByType<BattleSession>();
        game.TestFinalStage();
        game.waves.bossAt = 0;
        while (!game.Boss) yield return null;
        game.Boss.Hit(float.MaxValue);
        while (game.Clearing) yield return null;
        Check(game.Playing && game.CanExit && !game.AlternatePortal && game.SaveProgress() &&
            SaveSlots.Current.inBattle && SaveSlots.Current.battle.world.exit, "premature settlement");
        SceneFlowService.Load(SceneId.StartMenu);
        while (SceneLoadingView.IsLoading) yield return null;
        Click("Start Game");
        Click("读取存档 1");
        while (SceneLoadingView.IsLoading) yield return null;
        game = Object.FindAnyObjectByType<BattleSession>();
        Check(game.FinalStage && game.CanExit && game.ExitPortal && !game.AlternatePortal, "lost final exit");
        Check(game.Travel() && game.Screen == ScreenState.Victory, "victory screen");
        var back = Object.FindAnyObjectByType<S.Battle.UI.BattleSettlementView>().layout.Find("Return").GetComponent<Button>();
        while (!back.interactable) yield return null;
        back.onClick.Invoke();
        while (SceneLoadingView.IsLoading) yield return null;
        Debug.Log("FINAL PORTAL RESUME PASS");
        SceneFlowService.Load(SceneId.StartMenu);
        while (SceneLoadingView.IsLoading) yield return null;
        Check(!SaveSlots.At(0).inBattle && SaveSlots.At(0).result == GameSave.Victory, "stale victory");
        step = "corrupt slot";
        string path = Path.Combine(SaveSlots.TestFolder, "slot-1.json");
        File.WriteAllText(path, "{");
        SaveSlots.ReadMenu();
        Check(SaveSlots.Full && SaveSlots.At(0) == null && SaveSlots.Latest == SaveSlots.Count - 1, "corrupt slot protection");
        Click("Start Game");
        Check(File.ReadAllText(path) == "{" && !SceneLoadingView.IsLoading, "corrupt slot overwritten");
    }
}
