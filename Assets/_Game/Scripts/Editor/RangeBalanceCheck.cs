using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using S.Battle;
using S.Core;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Object = UnityEngine.Object;

// Batch-only play mode measurements. The game drives cooldowns, physics, hits and damage.
public static class RangeBalanceCheck
{
    const string Key = "RangeBalanceCheck.Active";
    const int Fps = 60;
    static IEnumerator steps;
    static int lastFrame = -1;
    static double deadline;
    static readonly MethodInfo Fire = typeof(BattleSession).GetMethod("FireGroup", BindingFlags.Instance | BindingFlags.NonPublic);
    static string Option(string key, string fallback)
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, key);
        return index < 0 ? fallback : args[index + 1];
    }

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Run in batch mode.");
        EditorSceneManager.OpenScene("Assets/_Game/Res/Scene/Arena/Arena_Scene_PracticeRange.unity");
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Update;

    static void Update()
    {
        if (!SessionState.GetBool(Key, false) || !Application.isPlaying) return;
        try
        {
            if (steps == null) { steps = Measure(); deadline = EditorApplication.timeSinceStartup + 1800; }
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException();
            if (lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            if (steps.MoveNext()) return;
            SessionState.SetBool(Key, false);
            Debug.Log("RANGE BALANCE PASS");
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            SessionState.SetBool(Key, false);
            EditorApplication.Exit(1);
        }
    }

    static ChainItem[] Rack(Part ammo, int slots, string build)
    {
        if (build == "Base") return new[] { new ChainItem(ammo) };
        if (build.StartsWith("Tier1+"))
            return new[] { new ChainItem((Part)Enum.Parse(typeof(Part), build.Substring(6))), new ChainItem(ammo) };
        var mods = new[] { ammo == Part.ChargeLaser ? Part.Conductor : Part.FireRate,
            Part.Magazine, Part.QuickReload, Part.Overload, Part.ShortMag, Part.Amplifier,
            Part.Throttle, Part.Caliber, Part.Amplifier, Part.FireRate };
        if (build.StartsWith("Full"))
        {
            var parts = build.Substring(4).Split('+');
            if (parts.Length > 2) throw new ArgumentException(build);
            mods[5] = (Part)Enum.Parse(typeof(Part), parts[0]);
            if (parts.Length == 2) mods[2] = (Part)Enum.Parse(typeof(Part), parts[1]);
            return mods.Take(slots - 2).Concat(new[]{ammo, Part.Promote}).Select(p => new ChainItem(p){Level=3}).ToArray();
        }
        if (build == "Core") return new[] { new ChainItem(ammo){Level=3} };
        return build.Split('+').Select(x => (Part)Enum.Parse(typeof(Part), x)).Append(ammo)
            .Select(p => new ChainItem(p){Level=3}).ToArray();
    }

    // Fixed from the round 3 winners, before measuring sustained damage.
    static string Benchmark(Part frame, string scenario)
    {
        if (scenario == "Group")
            return frame == Part.TwinStarLeafFrame ? "FullBurst+Split" : "FullScatter+Split";
        return frame switch
        {
            Part.CrescentStaffFrame => "FullOverload",
            Part.LilyBellStaffFrame or Part.LeafFluteFrame => "FullScatter",
            _ => "FullBurst"
        };
    }

    static IEnumerator Measure()
    {
        Application.targetFrameRate = -1;
        QualitySettings.vSyncCount = 0;
        Time.captureDeltaTime = 1f / Fps;
        for (int i = 0; i < 8; i++) yield return null;
        var game = Object.FindAnyObjectByType<BattleSession>();
        if (!game || !game.IsPractice || !game.Playing) throw new InvalidOperationException("Cannot enter range");
        var targets = game.Range.Targets;
        string file = Option("-rangeFile", "Logs/RangeBalance.tsv");
        string[] builds = Option("-rangeBuilds","Base,FullAmplifier,FullBurst,FullScatter,FullOverload,FullShortMag").Split(',');
        string[] frames = Option("-rangeFrames","all").Split(',');
        int seconds = int.Parse(Option("-rangeSeconds","18"));
        File.WriteAllText(file, "scenario\tframe\tbuild\tseconds\tshots\tcenterDps\ttotalDps\tcapacity\tendAmmo\treloads\treloadSeconds\topeningDps\tclosingDps\n");
        foreach (string scenario in Option("-rangeTargets","Single,Group,Boss").Split(','))
        {
            bool boss = scenario == "Boss";
            foreach (var t in targets)
                t.GetComponent<BoxCollider>().enabled = !boss && (scenario == "Group" || t == targets[1]);
            var target = targets[1];
            if (boss)
            {
                target = game.SpawnAt(game.roster.First(x => x.boss), true, targets[1].transform.position);
                const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(BattleEnemy).GetField("speed", fields).SetValue(target, 0f);
                typeof(BattleEnemy).GetField("cooldown", fields).SetValue(target, 100000f);
                typeof(BattleEnemy).GetField("nextRecoilTime", fields).SetValue(target, float.PositiveInfinity);
                target.GetComponent<Rigidbody>().constraints = RigidbodyConstraints.FreezeAll;
                typeof(BattleEnemy).GetProperty("MaxHp").SetValue(target, 500000f);
            }
            else if (game.Boss) throw new InvalidOperationException("Run boss last");
            Physics.SyncTransforms();
            Debug.Log($"RANGE {scenario} target={target.name}, distance={Vector3.Distance(game.transform.position,target.transform.position)}");
            foreach (var frame in game.Catalog.EnabledFrames)
            {
                if (frames[0] != "all" && !frames.Contains(frame.ToString())) continue;
                for (int i=0; game.EquippedFrame != frame && i<12; i++) game.CyclePracticeWeapon();
                if (game.EquippedFrame != frame) throw new InvalidOperationException(frame.ToString());
                yield return null;
                var row = game.Catalog.GetWeapon(frame);
                foreach (string requested in builds)
                {
                    string build = requested == "Benchmark" ? Benchmark(frame, scenario) : requested;
                    var rack = game.Run.Equipment;
                    Array.Clear(rack, 0, rack.Length);
                    var items = Rack(row.DefaultAmmo, row.Slots, build);
                    if (items.Length > row.Slots) throw new InvalidOperationException("Overflow " + build);
                    items.CopyTo(rack, 0);
                    var gun = game.Gun;
                    gun.Refresh();
                    gun.Restore(new GunRuntime(rack, frame).Capture());
                    UnityEngine.Random.InitState(731);
                    game.Range.Reset();
                    if (boss)
                    {
                        target.Status.Reset();
                        typeof(BattleEnemy).GetProperty("Hp").SetValue(target, 500000f);
                    }
                    double before = game.DamageFor(frame);
                    int shots = 0, charging = 0, reloads = 0, reloadFrames = 0;
                    bool reloading = false;
                    int window = Math.Min(15, seconds / 2);
                    if (window == 0) throw new ArgumentOutOfRangeException("-rangeSeconds");
                    double opening = 0, lastWindowStart = 0;
                    double start = Time.timeAsDouble;
                    for (int i=0; i<seconds*Fps; i++)
                    {
                        if (!game.Playing || gun != game.Gun) throw new InvalidOperationException("Interrupted");
                        Shot shot = default;
                        bool fired = false;
                        if (row.DefaultAmmo == Part.ChargeLaser)
                        {
                            if (!gun.Channeling && ++charging >= 72)
                            {
                                charging = 0;
                                gun.Trigger(true, true, 0f, out _);
                                fired = gun.Trigger(false, false, 1.2f, out shot);
                            }
                        }
                        else fired = gun.TryFire(out shot);
                        if (fired)
                        {
                            var aim = shot.Kind == Part.GrenadeCore ? target.transform.position : target.Aim;
                            Fire.Invoke(game, new object[]{shot, aim});
                            shots++;
                        }
                        if (gun.ReloadLeft > 0f)
                        {
                            if (!reloading) reloads++;
                            reloadFrames++;
                        }
                        reloading = gun.ReloadLeft > 0f;
                        yield return null;
                        if (i + 1 == window * Fps)
                            opening = boss ? game.DamageFor(frame) - before : game.Range.Combined.Total;
                        if (i + 1 == (seconds - window) * Fps)
                            lastWindowStart = boss ? game.DamageFor(frame) - before : game.Range.Combined.Total;
                    }
                    double elapsed = Time.timeAsDouble - start;
                    double center = boss ? game.DamageFor(frame)-before : target.Meter.Total;
                    double total = boss ? center : game.Range.Combined.Total;
                    if (shots == 0 || total <= 0 || Math.Abs(elapsed - seconds) > .05)
                        throw new InvalidOperationException($"Invalid sample {frame} {build} {elapsed}s");
                    string line = FormattableString.Invariant($"{scenario}\t{frame}\t{build}\t{elapsed:F3}\t{shots}\t{center/elapsed:F2}\t{total/elapsed:F2}\t{gun.Capacity}\t{gun.Ammo}\t{reloads}\t{reloadFrames/(double)Fps:F2}\t{opening/window:F2}\t{(total-lastWindowStart)/window:F2}");
                    Debug.Log("MEASURE " + line);
                    File.AppendAllText(file, line + "\n");
                    game.Summons.Clear();
                    game.Scheduler.Clear();
                    Array.Clear(rack, 0, rack.Length);
                    gun.Refresh();
                    Time.captureDeltaTime = .1f;
                    for (int i=0; i<55; i++) yield return null;
                    game.Summons.Clear();
                    Time.captureDeltaTime = 1f / Fps;
                    yield return null;
                }
            }
        }
    }
}
