using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using S.Battle;
using S.AppServices;
using S.World;
using S.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// -batchmode -executeMethod EnemyNavigationPlayCheck.Run (exits after Play Mode).
public static class EnemyNavigationPlayCheck
{
    const string Pending = "Arena.Navigation";
    static IEnumerator steps;
    static double deadline;
    static int lastFrame = -1;
    static BattleSession game;
    static Vector3 centre;
    static readonly List<BoxCollider> walls = new();
    static readonly FieldInfo Flow = typeof(BattleSession).GetField("enemyFlow", BindingFlags.Instance | BindingFlags.NonPublic);

    public static void Run() => Start(false);
    public static void Stress() => Start(true);

    static void Start(bool stress)
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only");
        EditorApplication.delayCall += () =>
        {
            EditorSceneManager.OpenScene("Assets/_Game/Res/Scene/Arena/Arena_Scene_Map05.unity");
            SessionState.SetBool(Pending + ".Stress", stress);
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        };
    }

    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Tick;

    static void Tick()
    {
        if (!SessionState.GetBool(Pending, false) || !Application.isPlaying || lastFrame == Time.frameCount) return;
        lastFrame = Time.frameCount;
        try
        {
            if (steps == null)
            {
                deadline = EditorApplication.timeSinceStartup + (SessionState.GetBool(Pending + ".Stress", false) ? 900 : 180);
                steps = Exercise();
            }
            Require(EditorApplication.timeSinceStartup < deadline, "Timeout");
            if (steps.MoveNext()) return;
            Debug.Log("NAV_PLAY PASS");
            Finish(0);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            Finish(1);
        }
    }

    static void Finish(int result)
    {
        SessionState.SetBool(Pending, false);
        EditorApplication.Exit(result);
    }

    static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    static IEnumerator Exercise()
    {
        Time.captureDeltaTime = 1f / 30f;
        game = Object.FindAnyObjectByType<BattleSession>();
        while (!game.Playing) yield return null;
        game.enabled = false;
        UnityEngine.Random.InitState(9751);
        var placements = CheckSpawns();
        while (placements.MoveNext()) yield return null;
        game.GetComponent<LandscapeWalkTest>().enabled = false;
        var controller = game.GetComponent<CharacterController>();
        if (controller) controller.enabled = false;
        foreach (var enemy in Object.FindObjectsByType<BattleEnemy>()) enemy.gameObject.SetActive(false);
        centre = game.transform.position;
        centre.y = game.ground.bounds.max.y + 35f;
        var lane = GameObject.CreatePrimitive(PrimitiveType.Plane);
        lane.transform.position = centre;
        lane.transform.localScale = Vector3.one * 12f;
        game.ground = lane.GetComponent<MeshCollider>();
        game.transform.position = centre + Vector3.forward * 10f;
        Physics.SyncTransforms();
        yield return null;
        UnityEngine.Random.InitState(9751);
        var normal = game.roster.First(s => s.model.name.EndsWith("HookcapTripod"));
        var special = game.roster.Where(s => s.boss || s.hoverHeight > 0f).ToList();
        special.Add(normal);
        var horn = special.First(s => s.model.name.EndsWith("HornGuard"));
        var charge = CheckCharge(horn);
        while (charge.MoveNext()) yield return null;
        var fullCharge = CheckFullCharge(horn);
        while (fullCharge.MoveNext()) yield return null;
        var covered = CheckCoveredCharge(horn);
        while (covered.MoveNext()) yield return null;
        Wall(0, 0, 10, .3f, 7);
        Wall(-5, -4, .3f, 8, 7);
        Wall(5, -4, .3f, 8, 7);
        ResetFlow();
        bool stress = SessionState.GetBool(Pending + ".Stress", false);
        foreach (var spec in special)
        {
            int runs = stress && spec != normal ? 20 : 1;
            for (int i = 0; i < runs; i++)
            {
                Time.captureDeltaTime = i % 2 == 0 ? 1f / 30f : 1f / 15f;
                var offset = i == 0 ? Vector3.zero : new Vector3((i % 5 - 2) * .9f, 0, (i / 5 - 1.5f) * .8f);
                var test = Chase(spec, offset: offset);
                while (test.MoveNext()) yield return null;
            }
            Debug.Log($"NAV_U_PASS {spec.model.name} runs={runs}");
        }
        Time.captureDeltaTime = 1f / 30f;
        ClearWalls();
        foreach (float height in new[] { .55f, 1.45f })
        {
            Wall(0, 0, 9, .5f, height);
            ResetFlow();
            foreach (var spec in special.Where(s => s.hoverHeight > 0))
            {
                bool over = height < 1f || spec.model.name.EndsWith("Foldwing");
                var test = Chase(spec, over ? PathCase.Over : PathCase.Around);
                while (test.MoveNext()) yield return null;
            }
            ClearWalls();
        }
        foreach (var spec in new[] { horn, special.First(s => s.hoverHeight > 0f) })
        {
            var dynamicWall = CheckDynamicWall(spec);
            while (dynamicWall.MoveNext()) yield return null;
        }
        var alley = CheckAlley(horn);
        while (alley.MoveNext()) yield return null;
        var mixed = CheckMixedGate(normal, horn, special.First(s => s.model.name.EndsWith("Stingray")));
        while (mixed.MoveNext()) yield return null;
        foreach (var dual in new[] { false, true })
        {
            Wall(-14, 0, 24, .3f, 7);
            Wall(14, 0, 24, .3f, 7);
            if (dual)
            {
                walls[0].transform.position -= Vector3.right * 4;
                walls[1].transform.position += Vector3.right * 4;
                Wall(0, 0, 4, .3f, 7);
            }
            ResetFlow();
            foreach (int count in new[] { 24, 48, 72 })
            {
                var test = Crowd(normal, dual, count);
                while (test.MoveNext()) yield return null;
            }
            ClearWalls();
        }
    }

    static IEnumerator CheckMixedGate(EnemySpec normal, EnemySpec boss, EnemySpec flyer)
    {
        Wall(-5, 0, 7, .3f, 6);
        Wall(5, 0, 7, .3f, 6);
        ResetFlow();
        var actors = new List<(BattleEnemy enemy, EnemySpec spec)>();
        var specs = new[] { normal, normal, flyer, boss };
        for (int i = 0; i < specs.Length; i++)
        {
            var spec = specs[i];
            var actor = game.SpawnAt(spec, spec.boss, centre - Vector3.forward * (4f + 2.8f * i));
            if (spec.boss)
            {
                var saved = actor.Capture(Array.IndexOf(game.roster, spec));
                saved.bossState.wait = 300;
                actor.Restore(saved);
            }
            actors.Add((actor, spec));
        }
        float start = Time.time;
        while (actors.Count > 0 && Time.time - start < 45f)
        {
            game.EnemyFlow.Tick(game.transform.position, Time.time);
            for (int i = actors.Count - 1; i >= 0; i--)
            {
                var (actor, spec) = actors[i];
                var p = actor.transform.position - centre;
                if (p.z < 0) continue;
                Require(spec == normal ? Mathf.Abs(p.x) < 1.5f : Mathf.Abs(p.x) > 8.5f,
                    $"Wrong gate for {spec.model.name} {p}");
                Debug.Log($"NAV_GATE {spec.model.name} crossing x={p.x:F2}");
                actors.RemoveAt(i);
                game.Retire(actor, spec);
            }
            yield return null;
        }
        Require(actors.Count == 0, "Stalled at mixed gate");
        ClearWalls();
    }

    static IEnumerator CheckSpawns()
    {
        var area = game.ground.GetComponent<LandscapePlayArea>();
        var nav = new EnemyFlowField(game.ground, area.Centre, area.Radius);
        Require(nav.HasCache, "No arena navigation cache at runtime");
        Flow.SetValue(game, nav);
        var registry = (EnemyRegistry)typeof(BattleSession).GetField("enemyRegistry",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game);
        var bossChoice = typeof(EnemyRegistry).GetField("bossSpec", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (var s in game.roster.Where(s => s.boss || s.hoverHeight > 0))
        {
            if (s.boss) bossChoice.SetValue(registry, s);
            int frames = 0;
            while (true)
            {
                nav.Tick(game.transform.position, Time.time);
                if (s.boss ? registry.TrySpawnBoss() : game.TrySpawn(s)) break;
                Require(++frames < 120, "No spawn for " + s.model.name);
                yield return null;
            }
            var enemy = s.boss ? game.Boss : Object.FindObjectsByType<BattleEnemy>().First(e => e.name == s.model.name);
            var layer = nav.For(s);
            Require(layer.Reachable(enemy.transform.position), "Disconnected spawn " + s.model.name);
            Require(enemy.GetComponent<BoxCollider>().size.sqrMagnitude > .1f, "No footprint");
            Debug.Log($"NAV_SPAWN {s.model.name} r={layer.body.radius} position={enemy.transform.position} frames={frames}");
            game.Retire(enemy, s);
        }

        // Occupy the entire normal annulus on the actor layer. This tests the real
        // backup selection without turning the occupied area into an impassable wall.
        var occupied = new GameObject("Occupied normal ring").AddComponent<BoxCollider>();
        occupied.gameObject.layer = BattleSession.EnemyLayer;
        occupied.size = new Vector3(44, 24, 44);
        occupied.transform.position = game.transform.position;
        Physics.SyncTransforms();
        var fallbackSpec = game.roster.First(s => s.boss);
        bossChoice.SetValue(registry, fallbackSpec);
        int tries = 0;
        while (true)
        {
            nav.Tick(game.transform.position, Time.time);
            tries++;
            if (registry.TrySpawnBoss()) break;
            Require(tries < 100, "Boss fallback stopped retrying");
            yield return null;
        }
        var fallback = game.Boss;
        var planar = Vector3.ProjectOnPlane(fallback.transform.position - game.transform.position, Vector3.up);
        Require(tries >= 12 && planar.magnitude > 22f && nav.For(fallbackSpec).Reachable(fallback.transform.position),
            "Invalid boss fallback position");
        Debug.Log($"NAV_FALLBACK PASS distance={planar.magnitude:F1} tries={tries}");
        game.Retire(fallback, fallbackSpec);
        occupied.enabled = false;
        Object.Destroy(occupied);
    }

    static IEnumerator CheckDynamicWall(EnemySpec spec)
    {
        // This wall is created AFTER the field has been published. Re-run with
        // the same field after removing it to catch permanent phantom obstacles.
        ResetFlow();
        var layer = game.EnemyFlow.For(spec);
        while (!layer.Ready)
        {
            game.EnemyFlow.Tick(game.transform.position, Time.time);
            yield return null;
        }
        Wall(0, 0, 10, .3f, 6f);
        Physics.SyncTransforms();
        var test = Chase(spec, PathCase.Temporary);
        while (test.MoveNext()) yield return null;
        ClearWalls();
        float end = Time.time + 2;
        while (layer.Guide(centre - 4 * Vector3.forward, game.transform.position, Vector3.forward).route != EnemyFlowField.Route.Direct)
        {
            Require(Time.time < end, "Temporary obstacle not released");
            game.EnemyFlow.Tick(game.transform.position, Time.time);
            yield return null;
        }
    }

    static IEnumerator CheckAlley(EnemySpec horn)
    {
        game.transform.position = centre + Vector3.forward * 6;
        Wall(-1.2f, 6, .25f, 12, 6f);
        Wall(1.2f, 6, .25f, 12, 6f);
        ResetFlow();
        var actor = game.SpawnAt(horn, true, centre - Vector3.forward * 6);
        var saved = actor.Capture(Array.IndexOf(game.roster, horn));
        saved.bossState.wait = 300;
        actor.Restore(saved);
        float start = Time.time;
        float min = float.MaxValue, max = float.MinValue;
        while (Time.time - start < 8f)
        {
            game.EnemyFlow.Tick(game.transform.position, Time.time);
            if (Time.time - start > 5f)
            {
                float z = actor.transform.position.z - centre.z;
                min = Mathf.Min(min, z);
                max = Mathf.Max(max, z);
            }
            yield return null;
        }
        Require(min > -4f && max < -1f && max - min < .1f, $"Alley jitter or incorrect stop {min}..{max}");
        game.transform.position = centre + Vector3.right * 9f;
        start = Time.time;
        while (Time.time - start < 5f)
        {
            game.EnemyFlow.Tick(game.transform.position, Time.time);
            yield return null;
        }
        Require(actor.transform.position.x - centre.x > 3f, "Boss did not resume pursuit");
        Debug.Log($"NAV_ALLEY PASS {min:F2}..{max:F2}");
        game.Retire(actor, horn);
        game.transform.position = centre + Vector3.forward * 10;
        ClearWalls();
    }

    // Aim is clear, but the bottom of the charging box would hit the ledge.
    // Keep the real skill cooldown active and wait for a safe telegraph.
    static IEnumerator CheckCoveredCharge(EnemySpec horn)
    {
        Wall(0, 5, 10, .4f, .55f);
        ResetFlow();
        var actor = game.SpawnAt(horn, true, centre);
        int slot = Array.IndexOf(game.roster, horn);
        Require(!Physics.Linecast(actor.Aim, game.PlayerAimPosition, BattleSession.MapMask,
            QueryTriggerInteraction.Ignore), "Covered charge must have a clear aim ray");
        float start = Time.time, furthest = 0;
        while (Time.time - start < 20f && actor.Capture(slot).bossState.action != BossAction.Charge)
        {
            game.EnemyFlow.Tick(game.transform.position, Time.time);
            furthest = Mathf.Max(furthest, Mathf.Abs(actor.transform.position.x - centre.x));
            yield return null;
        }
        Require(furthest > 5 && actor.Capture(slot).bossState.action == BossAction.Charge,
            $"Boss must round the low wall before telegraphing, lateral travel {furthest}");
        Debug.Log($"NAV_COVERED_CHARGE PASS lateral={furthest:F2} t={Time.time - start:F2}");
        game.Retire(actor, horn);
        ClearWalls();
    }

    static IEnumerator CheckCharge(EnemySpec horn)
    {
        ResetFlow();
        var actor = game.SpawnAt(horn, true, centre);
        int slot = Array.IndexOf(game.roster, horn);
        float start = Time.time;
        bool locked = false;
        while (Time.time - start < 8f)
        {
            var state = actor.Capture(slot).bossState;
            if (state.action == BossAction.Crash) break;
            if (state.action == BossAction.Charge && state.age > BossMotion.Lock && !locked)
            {
                locked = true;
                Wall(0, 5f, 10f, .4f, 5f);
                ResetFlow();
            }
            game.EnemyFlow.Tick(game.transform.position, Time.time);
            Require(Mathf.Abs(actor.transform.position.x - centre.x) < .05f, "Steering altered charge");
            yield return null;
        }
        float travel = actor.transform.position.z - centre.z;
        Require(locked && actor.Capture(slot).bossState.action == BossAction.Crash && travel > 1 && travel < 4,
            "Charge did not stop on impact " + travel);
        Require(actor.Capture(slot).bossState.chargeCooldown > 9f, "Crash reset charge cooldown");
        Debug.Log("NAV_CHARGE PASS " + travel);
        game.Retire(actor, horn);
        ClearWalls();
    }

    static IEnumerator CheckFullCharge(EnemySpec horn)
    {
        game.transform.position = centre + Vector3.forward * 17f;
        ResetFlow();
        var actor = game.SpawnAt(horn, true, centre);
        int slot = Array.IndexOf(game.roster, horn);
        float start = Time.time;
        while (actor.Capture(slot).bossState.action != BossAction.Charge && Time.time - start < 3f)
        {
            game.EnemyFlow.Tick(game.transform.position, Time.time);
            yield return null;
        }
        var state = actor.Capture(slot).bossState;
        Require(state.action == BossAction.Charge && Mathf.Abs(state.chargeCooldown - 12f) < .05f,
            "Long range charge and cooldown");
        while (state.action == BossAction.Charge && state.age < BossMotion.RunEnd)
        {
            if (state.age >= BossMotion.Lock)
                game.transform.position = centre + Vector3.forward * 17f + Vector3.right * ((actor.BodyRadius + .26f) * 1.2f);
            yield return null;
            state = actor.Capture(slot).bossState;
        }
        Require(state.runDistance > 17.2f && state.runDistance <= 18.01f && (state.hits & 1) != 0,
            $"Charge distance {state.runDistance} hits {state.hits}");
        Require(Mathf.Abs(state.chargeCooldown + state.age - 12f) < .05f, "Charge countdown during skill");
        Debug.Log($"NAV_FULL_CHARGE PASS distance={state.runDistance:F2} cooldown={state.chargeCooldown:F2}");
        game.Retire(actor, horn);
        game.transform.position = centre + Vector3.forward * 10f;
    }

    static void Wall(float x, float z, float width, float depth, float height)
    {
        var wall = new GameObject("Navigation wall").AddComponent<BoxCollider>();
        wall.transform.position = centre + new Vector3(x, height / 2, z);
        wall.size = new Vector3(width, height, depth);
        walls.Add(wall);
    }

    static void ClearWalls()
    {
        foreach (var wall in walls)
        {
            wall.enabled = false;
            Object.Destroy(wall.gameObject);
        }
        walls.Clear();
    }

    static void ResetFlow()
    {
        Physics.SyncTransforms();
        var flow = new EnemyFlowField(game.ground, new Vector2(centre.x, centre.z), 60f);
        Flow.SetValue(game, flow);
        flow.Tick(game.transform.position, Time.time);
    }

    enum PathCase { Pocket, Over, Around, Temporary }

    static IEnumerator Chase(EnemySpec spec, PathCase path = PathCase.Pocket, Vector3 offset = default)
    {
        var enemy = game.SpawnAt(spec, spec.boss, centre + Vector3.back * 4f + offset);
        var rb = enemy.GetComponent<Rigidbody>();
        var box = enemy.GetComponent<BoxCollider>();
        if (spec.boss)
        {
            var saved = enemy.Capture(Array.IndexOf(game.roster, spec));
            saved.bossState.wait = 300;
            enemy.Restore(saved);
        }
        float start = Time.time, furthest = 0, minZ = 0;
        Vector3 previous = rb.position;
        while (Time.time - start < 35f && rb.position.z - centre.z < 6f)
        {
            game.EnemyFlow.Tick(game.transform.position, Time.time);
            var p = rb.position - centre;
            furthest = Mathf.Max(furthest, Mathf.Abs(p.x));
            minZ = Mathf.Min(minZ, p.z);
            Require((rb.position - previous).magnitude < .65f, "Teleport " + p);
            previous = rb.position;
            foreach (var wall in walls)
                if (Physics.ComputePenetration(box, rb.position, rb.rotation, wall, wall.transform.position, wall.transform.rotation, out _, out float depth))
                    Require(depth < .06f, $"Penetrated {spec.model.name} at {p} depth={depth}");
            yield return null;
        }
        Require(rb.position.z - centre.z >= 6f, "Failed to leave obstacle " + spec.model.name);
        Require(path == PathCase.Over ? furthest < .12f : (path != PathCase.Pocket || minZ < -8) && furthest > 5f,
            $"Unexpected path {path} {spec.model.name}, lateral travel {furthest}");
        Debug.Log($"NAV_CHASE {spec.model.name} path={path} t={Time.time - start:F2} last={rb.position - centre} sideways={furthest:F2} minZ={minZ:F2}");
        game.Retire(enemy, spec);
    }

    static IEnumerator Crowd(EnemySpec spec, bool dual, int count)
    {
        var group = new List<BattleEnemy>();
        for (int i = 0; i < count; i++) group.Add(game.SpawnAt(spec, false, centre + new Vector3((i % 8 - 3.5f) * 1.65f, 0, -4 - (i / 8) * 1.65f)));
        float start = Time.time;
        int left = 0, right = 0;
        while (group.Count > 0 && Time.time - start < 40f)
        {
            game.EnemyFlow.Tick(game.transform.position, Time.time);
            for (int i = group.Count - 1; i >= 0; i--)
            {
                var e = group[i];
                var p = e.transform.position - centre;
                if (p.z < 1.8f) continue;
                if (p.x < 0) left++; else right++;
                group.RemoveAt(i);
                game.Retire(e, spec);
            }
            yield return null;
        }
        Debug.Log($"NAV_CROWD {count} dual={dual} t={Time.time - start:F2} left={left} right={right} remaining={group.Count}");
        Require(group.Count == 0 && (!dual || left > 0 && right > 0), "Doorway stall");
    }
}
