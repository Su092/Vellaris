using System;
using System.Collections;
using S.Battle;
using S.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Exercise the real placement, loot, event and boss code without requiring a player build.
public static class AdventurePlayCheck
{
    const string Key = "Vellaris.AdventureCheck";
    static IEnumerator steps;
    static double deadline;
    static int frame = -1;

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException();
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-adventureStage");
        int stage = i < 0 ? 1 : int.Parse(args[i+1]);
        EditorSceneManager.OpenScene($"Assets/_Game/Res/Scene/Arena/Arena_Scene_Map{stage:00}.unity");
        SessionState.SetInt(Key, stage);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Init() => EditorApplication.update += Update;

    static void Update()
    {
        int stage = SessionState.GetInt(Key, 0);
        if (stage == 0 || !Application.isPlaying || frame == Time.frameCount) return;
        frame = Time.frameCount;
        try
        {
            if (steps == null) { deadline = EditorApplication.timeSinceStartup + 400; steps = Play(stage); }
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException();
            if (steps.MoveNext()) return;
            SessionState.SetInt(Key, 0);
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            SessionState.SetInt(Key, 0);
            EditorApplication.Exit(1);
        }
    }

    static IEnumerator Play(int stage)
    {
        Time.captureDeltaTime = .1f;
        var game = Object.FindFirstObjectByType<BattleSession>();
        UnityEngine.Random.InitState(731);
        game.TestAdventureStage(stage);
        var d = game.Director;
        var spec = d.Timeline.Stage;
        int elites = 0, regular = 0, adds = 0;
        float bossAt = 0, lastElite = -100;
        for (int i = 0; i < 6000; i++)
        {
            yield return null;
            if (!game.Playing) { game.Choose(-1); continue; }
            foreach (var actor in Object.FindObjectsByType<BattleEnemy>())
            {
                if (actor.IsDead || actor.IsBoss) continue;
                if (actor.BossAdd) adds++;
                else if (actor.GroupRole == S.Core.Balance.PackRole.Leader)
                {
                    if (d.Elapsed - lastElite < 34.9f) throw new Exception("Elite spacing");
                    lastElite = d.Elapsed;
                    elites++;
                }
                else regular++;
                if (!actor.Hit(float.MaxValue) || actor.Hit(1)) throw new Exception("Death repeat");
                if (actor.BossAdd && actor.DropXp != game.Catalog.Economy.NormalXp / 2) throw new Exception("Add XP");
            }
            if (!game.Boss) continue;
            if (bossAt == 0) bossAt = d.Elapsed;
            if (d.Elapsed - bossAt > 12) break;
        }
        var state = game.CaptureBattle();
        var world = state.world;
        Debug.Log($"ADVENTURE stage={stage} seconds={bossAt:F1} regular={regular} elites={elites} shops={world.shops.Length} stations={world.stations.Length} adds={adds}");
        if (!game.Boss || !d.BossPhase || bossAt < spec.Seconds * .8f || bossAt > spec.Seconds * 1.25f + 2 ||
            regular == 0 || adds == 0 || elites != spec.Elites.Length || world.stations.Length != spec.Stations.Length ||
            world.shops.Length != spec.Shops.Length || game.UnopenedChests != elites)
            throw new Exception("Adventure event counts");
        Debug.Log("ADVENTURE PLAY PASS");
    }
}
