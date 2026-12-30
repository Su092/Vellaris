using System;
using System.Collections;
using S.Battle;
using S.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class EnemyRelocationCheck
{
    const string Pending = "Arena.EnemyRelocation";
    static IEnumerator steps;
    static double deadline;

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only");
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
            if (steps == null)
            {
                deadline = EditorApplication.timeSinceStartup + 60;
                steps = Exercise();
            }
            Require(EditorApplication.timeSinceStartup < deadline, "Play check timeout");
            if (steps.MoveNext()) return;
            Debug.Log("ENEMY RELOCATION PASS");
            SessionState.SetBool(Pending, false);
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            SessionState.SetBool(Pending, false);
            EditorApplication.Exit(1);
        }
    }

    static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    static IEnumerator Exercise()
    {
        var game = Object.FindAnyObjectByType<BattleSession>();
        game.waves.startCount = game.waves.endCount = 0;
        Time.captureDeltaTime = 1f / 60f;
        var walk = game.GetComponent<LandscapeWalkTest>();
        walk.enabled = false;
        var player = game.transform;
        Vector3 Offset(BattleEnemy e) => Vector3.ProjectOnPlane(e.transform.position - player.position, Vector3.up);
        float until = Time.time + .15f;
        while (Time.time < until) yield return null;

        var normal = Array.Find(game.roster, e => !e.elite && !e.boss && e.role == EnemyRole.Melee);
        var climb = CheckUphill(game, Array.Find(game.roster,
            e => !e.elite && !e.boss && e.role == EnemyRole.Melee && e.hoverHeight <= 0f));
        while (climb.MoveNext()) yield return climb.Current;

        var nearby = game.SpawnAt(normal, false, player.position - player.forward * 38f);
        var far = game.SpawnAt(normal, false, player.position - player.right * 68f);
        far.Hit(3f);
        far.SlowFor(.6f);
        int version = far.SpawnVersion, kills = game.Kills;
        float hp = far.Hp;
        var wall = new GameObject("Block the forward sector").AddComponent<BoxCollider>();
        wall.transform.SetPositionAndRotation(player.position + player.right * 17f, player.rotation);
        wall.size = new Vector3(24f, 80f, 60f);
        Physics.SyncTransforms();
        until = Time.time + .35f;
        while (Time.time < until) yield return null;
        Require(far.HiddenSeconds == 0 && !far.CanRelocate, "Slowed actor accrued relocation time");
        until = Time.time + 3.6f;
        while (Time.time < until)
        {
            walk.Walk(Vector2.right, .005f, false, false);
            yield return null;
        }
        Require(Offset(far).magnitude > 42f, "Relocated through obstacle or outside travel sector");
        wall.enabled = false;
        until = Time.time + 1f;
        while (Offset(far).magnitude > 30f && Time.time < until)
        {
            walk.Walk(Vector2.right, .005f, false, false);
            yield return null;
        }
        CheckLanding(far, player.right);
        Require(far.Hp == hp && far.SpawnVersion == version,
            "Health or identity reset");
        Require(Offset(nearby).magnitude > 30f && game.Kills == kills, "Nearby enemy moved or kill counted");

        walk.Walk(Vector2.down, .1f, false, false);
        until = Time.time + .15f;
        while (Time.time < until) yield return null;
        var elite = game.SpawnAt(Array.Find(game.roster, e => e.elite && !e.boss), false, player.position + player.forward * 55f);
        var boss = game.SpawnAt(Array.Find(game.roster, e => e.boss), true, player.position + player.forward * 62f);
        var wave = new System.Collections.Generic.List<BattleEnemy>();
        for (int i = 0; i < 8; i++)
            wave.Add(game.SpawnAt(normal, false, player.position - player.forward * 70f + player.right * (i * 3 - 10)));

        until = Time.time + 6f;
        while (wave.Count > 0)
        {
            Require(Time.time < until, "Distant wave stalled");
            walk.Walk(Vector2.down, .005f, false, false);
            yield return null;
            for (int i = wave.Count - 1; i >= 0; i--)
            {
                if (Offset(wave[i]).magnitude > 30f) continue;
                CheckLanding(wave[i], -player.forward);
                wave.RemoveAt(i);
            }
        }
        Require(!elite.CanRelocate && !boss.CanRelocate && Offset(elite).magnitude > 30f &&
            Offset(boss).magnitude > 30f, "Elite or boss relocated");
        Require(game.Boss == boss && game.Kills == kills, "Boss identity or kills changed");

        void CheckLanding(BattleEnemy actor, Vector3 direction)
        {
            var offset = Offset(actor);
            Debug.Log($"Relocated {actor.name} offset {offset}, travel {direction}");
            Require(offset.magnitude >= game.waves.nearRadius - .5f && offset.magnitude <= game.waves.farRadius + .01f,
                "Outside spawn band");
            Require(Vector3.Dot(offset.normalized, direction) >= .49f, "Outside travel sector");
        }
    }

    static IEnumerator CheckUphill(BattleSession game, EnemySpec spec)
    {
        // Keep the test lane above the arena so only the ramp and wall can touch the enemy.
        var terrain = game.ground;
        var ramp = GameObject.CreatePrimitive(PrimitiveType.Plane).GetComponent<MeshCollider>();
        var start = game.transform.position + Vector3.back * 8f;
        start.y = terrain.bounds.max.y + 30f;
        ramp.transform.SetPositionAndRotation(start, Quaternion.Euler(-30f, 0f, 0f));
        ramp.transform.localScale = Vector3.one * 3f;
        var wall = new GameObject("Ramp wall").AddComponent<BoxCollider>();
        wall.transform.position = start + Vector3.forward * 4f + Vector3.up * 2f;
        wall.size = new Vector3(16f, 8f, .3f);
        Physics.SyncTransforms();
        game.ground = ramp;
        var enemy = game.SpawnAt(spec, false, start);
        var body = enemy.GetComponent<Rigidbody>();
        var origin = body.position;
        float until = Time.time + 3f;
        while (Time.time < until && body.position.z < origin.z + 2f) yield return null;
        var delta = body.position - origin;
        Require(delta.z >= 2f && Mathf.Abs(delta.x) < .2f, $"Uphill pursuit stalled or turned sideways: {delta}");
        Require(Mathf.Abs(delta.y - delta.z * Mathf.Tan(30f * Mathf.Deg2Rad)) < .1f, $"Lost ground contact: {delta}");
        enemy.PushOutward(Vector3.forward, 4f);
        until = Time.time + .6f;
        while (Time.time < until) yield return null;
        Require(body.position.z < wall.bounds.min.z, "Passed through wall on ramp");
        Debug.Log($"ENEMY UPHILL PASS displacement={delta}, wall stop={body.position.z - start.z:F2}");
        game.Retire(enemy, spec);
        game.ground = terrain;
        Object.Destroy(ramp.gameObject);
        Object.Destroy(wall.gameObject);
    }
}
