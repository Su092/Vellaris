using System;
using System.Collections;
using System.Linq;
using S.Battle;
using S.Core.Balance;
using S.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Run with -batchmode -executeMethod EnemyAttackPlayCheck.Run (the test exits after Play Mode).
public static class EnemyAttackPlayCheck
{
    const string Pending = "Arena.EnemyAttackPlay";
    static IEnumerator test;
    static double deadline;
    static int lastFrame = -1;
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    public static void Run()
    {
        Check(Application.isBatchMode, "Batch mode only");
        // Let editor startup callbacks finish before starting a Play Mode domain reload.
        EditorApplication.delayCall += () => EditorApplication.delayCall += Enter;
    }

    static void Enter()
    {
        EditorSceneManager.OpenScene("Assets/_Game/Res/Scene/Arena/Arena_Scene_Map01.unity");
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Tick;

    static void Tick()
    {
        if (!SessionState.GetBool(Pending, false) || !Application.isPlaying) return;
        try
        {
            if (test == null)
            {
                deadline = EditorApplication.timeSinceStartup + 120;
                test = Exercise();
            }
            Check(EditorApplication.timeSinceStartup < deadline, "Enemy attack timeout");
            if (lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            if (test.MoveNext()) return;
            Debug.Log("ENEMY ATTACK PASS");
            End(0);
        }
        catch (Exception e) { Debug.LogException(e); End(1); }
    }

    static void End(int result)
    {
        SessionState.SetBool(Pending, false);
        EditorApplication.Exit(result);
    }

    static IEnumerator Exercise()
    {
        Time.captureDeltaTime = 1f / 60f;
        var game = Object.FindAnyObjectByType<BattleSession>();
        while (!game.Playing) yield return null;
        game.GetComponent<LandscapeWalkTest>().enabled = false;
        game.enabled = false;
        var controller = game.GetComponent<CharacterController>();
        if (controller) controller.enabled = false;
        foreach (var a in Object.FindObjectsByType<BattleEnemy>()) a.gameObject.SetActive(false);
        // Flat, clear firing lane above the terrain and out of reach of all other actors.
        var origin = game.transform.position + Vector3.back * 10f;
        origin.y = game.ground.bounds.max.y + 30f;
        var lane = GameObject.CreatePrimitive(PrimitiveType.Plane);
        lane.transform.position = origin;
        lane.transform.localScale = Vector3.one * 6;
        game.ground = lane.GetComponent<MeshCollider>();
        game.transform.position = origin + Vector3.forward * 10f;
        Physics.SyncTransforms();
        yield return null;
        foreach (var s in game.roster.Where(s => s.role == EnemyRole.Ranged))
        {
            Check(!s.elite, s.model.name + " unexpected elite");
            foreach (string mode in new[] { "flat", "lowFps", "hit", "save", "cover", "wall" })
            {
                Time.captureDeltaTime = mode == "lowFps" ? 1f / 10f : 1f / 60f;
                yield return null;
                var step = Fire(game, origin, s, mode);
                while (step.MoveNext()) yield return null;
            }
        }
        Check(game.roster.Count(s => s.role == EnemyRole.Ranged) == 2, "Missing ring shooter");
    }

    static IEnumerator Fire(BattleSession game, Vector3 origin, EnemySpec s, string mode)
    {
        int slot = Array.IndexOf(game.roster, s);
        var row = game.Catalog.GetEnemyStats(s.model.name, EnemyArchetypeRole.Ranged, false, false);
        var actor = game.SpawnAt(s, false, origin);
        var body = actor.GetComponent<Rigidbody>();
        Transform Bounce() => actor.transform.Find(s.model.name + "(Clone)/Rig/Root/Bounce");
        Check(Mathf.Abs(Bounce().Find("Core/Ring").localScale.x - 1) < .001f, "Previous scale leaked from pool");
        var start = body.position;
        float release = s.attack.length * s.impactTime;
        yield return null;
        Check(actor.Capture(slot).attacking, "No attack " + s.model.name);
        var wall = new GameObject("Test obstacle").AddComponent<BoxCollider>();
        wall.enabled = mode == "cover" || mode == "wall";
        wall.size = new Vector3(3, 4, .12f);
        wall.transform.position = origin + Vector3.forward * (mode == "cover" ? 4f : -.39f);
        Physics.SyncTransforms();
        bool interrupted = false;
        while (!actor.Capture(slot).resolved)
        {
            var frame = actor.Capture(slot);
            Check(game.EnemyShots.CountActive == 0 && (body.position - start).magnitude < .005f,
                "Movement or shot before release " + mode);
            if (mode == "hit" && !interrupted && frame.attackAge > release * .4f)
            {
                interrupted = true;
                actor.Hit(1f);
                frame = actor.Capture(slot);
                frame.status.frozen = .26f;
                actor.Restore(frame);
                float end = Time.time + .2f;
                while (Time.time < end) yield return null;
                Check(Mathf.Abs(frame.attackAge - actor.Capture(slot).attackAge) < .0001f, "Attack progressed while frozen");
                actor.Hit(1f);
            }
            yield return null;
        }
        var fired = actor.Capture(slot);
        Check(fired.attackAge >= release - .0001f && fired.attackAge <= release + Time.deltaTime + .001f, "Release timing");
        Check(Mathf.Abs(Bounce().Find("Core/Ring").localScale.x - EnemyMotion.RingScale(s.impactTime, s.impactTime)) < .0001f, "Missed release pose");
        int shots = mode == "cover" ? 0 : 1;
        Check(game.EnemyShots.CountActive == shots, mode + " shot count");
        if (mode == "save")
        {
            yield return null;
            var snapshot = actor.Capture(slot);
            game.Retire(actor, s);
            actor = game.SpawnAt(s, false, snapshot.position);
            body = actor.GetComponent<Rigidbody>();
            actor.Restore(snapshot);
        }
        if (mode == "hit") actor.Hit(1f);
        while (actor.Capture(slot).attacking)
        {
            Check(game.EnemyShots.CountActive == shots, "Missing or repeated shot " + mode);
            yield return null;
        }
        var delta = body.position - start;
        float moved = -delta.z;
        Check(Mathf.Abs(delta.x) < .01f && Mathf.Abs(delta.y) < .01f, "Recoil drift " + delta);
        if (mode == "wall") Check(moved > .01f && moved < .36f, "Wall penetration " + moved);
        else Check(Mathf.Abs(moved - (shots == 1 ? row.ShotRecoil : 0)) < .012f, "Recoil mismatch " + moved + " " + mode);
        Debug.Log($"EM|{s.model.name} {mode} shots={shots} fired={fired.attackAge:F3} recoil={moved:F4} m");
        game.Retire(actor, s);
        foreach (var shot in Object.FindObjectsByType<BattleProjectile>()) shot.Retire();
        Object.Destroy(wall.gameObject);
    }
}
