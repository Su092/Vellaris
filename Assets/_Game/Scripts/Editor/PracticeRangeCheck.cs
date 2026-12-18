using System;
using System.Collections;
using System.Linq;
using S.Battle;
using S.Battle.UI;
using S.Core;
using S.Infrastructure.Flow;
using S.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class PracticeRangeCheck
{
    const string Armed = "PracticeRangeCheck.Active";
    static IEnumerator steps;
    static double deadline;

    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    public static void Rules()
    {
        var meter = new PracticeDamage();
        meter.Record(0, 125);
        meter.Record(.5, 2.5);
        meter.Record(.5, 7);
        meter.Record(1, 6);
        Check(meter.Current == 15.5 && meter.Total == 140.5 && meter.Peak == 134.5, "Rolling DPS");
        meter.Advance(2);
        Check(meter.Current == 0 && meter.Peak == 134.5, "Idle DPS");
        meter.Reset();
        Check(meter.Total == 0 && meter.Peak == 0, "Reset DPS");
        var run = new RunState(1);
        Check(run.StoreReward(Part.Amplifier) && run.Move(run.Equipment.Length, 1) &&
            run.Bag[0] == null, "Regular inventory must consume items");
        Check(EditorBuildSettings.scenes.Count(s => s.enabled &&
            s.path.EndsWith("/" + SceneFlowService.PracticeRangeName + ".unity")) == 1, "Range not in build");
    }

    public static void Run()
    {
        Check(Application.isBatchMode, "Use Unity batch mode");
        Rules();
        EditorSceneManager.OpenScene("Assets/_Game/Res/Scene/Arena/Arena_Scene_StartMenu.unity");
        SessionState.SetBool(Armed, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Tick;

    static void Tick()
    {
        if (!SessionState.GetBool(Armed, false) || !Application.isPlaying) return;
        try
        {
            if (steps == null) { steps = Exercise(); deadline = EditorApplication.timeSinceStartup + 100; }
            Check(EditorApplication.timeSinceStartup < deadline, "Range test timeout");
            if (steps.MoveNext()) return;
            SessionState.SetBool(Armed, false);
            Debug.Log("PRACTICE RANGE PLAY PASS");
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            SessionState.SetBool(Armed, false);
            EditorApplication.Exit(1);
        }
    }

    static IEnumerator Exercise()
    {
        yield return null;
        var menu = Object.FindAnyObjectByType<StartMenuPlay>();
        var canvas = menu.GetComponentInParent<Canvas>().rootCanvas;
        var entry = canvas.transform.Find("靶场").GetComponent<Button>();
        Check(entry.interactable, "Menu entry");
        entry.onClick.Invoke();
        while (SceneLoadingView.IsLoading || !Object.FindAnyObjectByType<BattleSession>()) yield return null;
        yield return null;
        var game = Object.FindAnyObjectByType<BattleSession>();
        Check(game.IsPractice && game.Range != null && game.Playing, "Range boot");
        var targets = game.Range.Targets;
        Check(targets.Length == 3 && Object.FindObjectsByType<BattleEnemy>().Length == 3, "Practice target count");
        foreach (var actor in targets)
        {
            Check(actor.GetComponentsInChildren<MeshFilter>().All(m => m.sharedMesh), "Scarecrow mesh");
            Check(!Physics.Linecast(game.eyes.transform.position, actor.Aim, BattleSession.MapMask), "Blocked " + actor.name);
        }

        var dummy = targets[1];
        var position = dummy.transform.position;
        game.TryFireWeapon(dummy.Aim);
        double end = Time.timeAsDouble + 2;
        while (Time.timeAsDouble < end && dummy.Meter.Total == 0) yield return null;
        Check(dummy.Meter.Total > 0, "Live projectile missed");
        game.Range.Reset();
        var shot = new Shot { Kind = Part.DewCore, SourceFrame = Part.DewCore, Burn = .5f, Duration = 1 };
        game.Contact(shot, dummy, dummy.Aim, Vector3.back, Vector3.forward, 200);
        game.Combat.ApplySecondaryHit(targets[0], 40, Part.DewCore);
        Check(dummy.Meter.Total == 200 && game.Range.Combined.Peak == 240 && dummy.PracticeBreaks > 0,
            "Overkill or multi-target accounting");
        end = Time.timeAsDouble + .8;
        while (Time.timeAsDouble < end) yield return null;
        Check(dummy.Meter.Total > 200 && dummy.Hp == dummy.MaxHp && game.Kills == 0 &&
            dummy.transform.position == position, "Status, movement or rewards");
        Check(game.Hud.GetComponentsInChildren<Text>().Any(t => t.text.StartsWith("总秒伤") &&
            t.text.Contains(game.Range.Combined.Current.ToString("0.#"))), "HUD damage counter");
        game.Range.Reset();
        game.OpenStationLoadout();
        yield return null;
        var station = Object.FindAnyObjectByType<UpgradeStationView>();
        Check(station.bag.Length == Parts.Count && station.bag.All(s => s.icon.sprite), "Catalogue icons");
        var run = game.Run;
        int start = run.Equipment.Length;
        for (int level = 1; level <= ItemFusion.MaxLevel; level++)
        {
            station.layout.Find("靶场装配/取用等级 " + level).GetComponent<Button>().onClick.Invoke();
            Check(run.Bag.All(p => p.Level == level) && run.Bag.Select(p => p.Kind).SequenceEqual(Parts.Available),
                "Tier catalogue " + level);
        }
        station.QuickMove(start);
        station.QuickMove(start);
        Check(run.At(1).Level == ItemFusion.MaxLevel && run.At(1) != run.At(2) &&
            run.At(1) != run.Bag[0] && run.At(2).Kind == run.At(1).Kind, "Infinite copies");
        station.QuickMove(1);
        Check(run.At(1) == null && !game.MovePart(0, start), "Removal or only ammo lost");
        for (int i = 0; i < Parts.Count; i++)
            Check(game.MovePart(start + i, 1) && run.At(1).Kind == Parts.Available[i], "Replace " + i);
        Check(!game.MovePart(start, start + 1), "Modified catalogue");
        var gun = game.Gun;
        Check(station.weaponChoices.Select(w => w.Frame).SequenceEqual(S.Core.Balance.GameDataCatalog.Current.EnabledFrames), "Weapon count");
        foreach (var weapon in station.weaponChoices)
        {
            station.nextWeapon.onClick.Invoke();
            yield return null;
        }
        Check(station.weaponChoices.All(game.OwnsWeapon) && game.Gun == gun &&
            run.At(2).Level == ItemFusion.MaxLevel, "Per-weapon loadouts");
        Check(game.Range.Combined.Total == 0 && Time.timeScale == 0f, "Paused range");
        game.Resume();
        end = Time.timeAsDouble + 1.2;
        while (Time.timeAsDouble < end) yield return null;
        Check(game.Range.Combined.Total == 0 && !game.Boss && game.Director.Elapsed == 0, "Reset or waves");
        for (int i = 1; i < station.weaponChoices.Length; i++)
        {
            game.CyclePracticeWeapon();
            yield return null;
            var frame = station.weaponChoices[i].Frame;
            Check(game.Run.At(0).Kind == S.Core.Balance.GameDataCatalog.Current.GetWeapon(frame).DefaultAmmo, "Quick swap " + frame);
            game.Range.Reset();
            game.TryFireWeapon(frame == Part.GrenadeCore ? dummy.transform.position : dummy.Aim);
            end = Time.timeAsDouble + 3;
            while (Time.timeAsDouble < end && game.Range.Combined.Total == 0) yield return null;
            Check(game.Range.Combined.Total > 0, "No damage from " + frame);
        }
        game.CyclePracticeWeapon();
        Check(game.Gun == gun, "Quick swap failed to wrap");
        game.Pause();
        var pause = Object.FindAnyObjectByType<BattlePauseView>();
        Check(!pause.buttons[1].gameObject.activeSelf, "Unexpected defeat action");
        while (!pause.actions.interactable) yield return null;
        pause.buttons[3].onClick.Invoke();
        while (!Object.FindAnyObjectByType<StartMenuPlay>() || SceneLoadingView.IsLoading) yield return null;
        Check(!Object.FindAnyObjectByType<BattleSession>() && Time.timeScale == 1, "Range exit");
    }
}
