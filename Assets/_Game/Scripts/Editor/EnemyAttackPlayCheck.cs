using System;
using System.Collections;
using System.Linq;
using S.Battle;
using S.Core;
using S.Core.Balance;
using S.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Run with -batchmode -executeMethod EnemyAttackPlayCheck.Run (the test exits after Play Mode).
public static class EnemyAttackPlayCheck
{
    const float ExpectedSummonRadius = 3.3f;
    const string Pending = "Arena.EnemyAttackPlay";
    static IEnumerator test;
    static double deadline;
    static int lastFrame = -1;
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    const string Room = "Assets/_Game/Res/Scene/StartRoom/StartRoom_Scene_Interior.unity";

    public static void Run() => RunScene("Assets/_Game/Res/Scene/Arena/Arena_Scene_Map01.unity");
    public static void RunRoomOrbit() => RunScene(Room);

    static void RunScene(string path)
    {
        Check(Application.isBatchMode, "Batch mode only");
        // Let editor startup callbacks finish before starting a Play Mode domain reload.
        EditorApplication.delayCall += () => EditorApplication.delayCall += () => Enter(path);
    }

    static void Enter(string path)
    {
        EditorSceneManager.OpenScene(path);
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
                test = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path == Room
                    ? RoomOrbit() : Exercise();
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

    static IEnumerator RoomOrbit()
    {
        Time.captureDeltaTime = 1f / 60f;
        yield return null;
        var walker = Object.FindAnyObjectByType<LandscapeWalkTest>();
        walker.Restore(new LandscapeWalkTest.Snapshot { position = new Vector3(-13f, .02f, -.32f), yaw = 270f });
        Physics.SyncTransforms();
        yield return null;
        var game = walker.ActiveBattle;
        Check(game && game.InRoomRange && game.Playing, "Tavern range entry");
        // Let the tavern weapon finish drawing so the muzzle clears the floor.
        for (int i = 0; i < 60; i++) yield return null;
        var bounds = game.ground.bounds;
        var corner = new Vector2(bounds.max.x, bounds.min.z);
        var clamped = game.ClampToMap(corner, .27f);
        Check((clamped - (corner + new Vector2(-.27f, .27f))).sqrMagnitude < .0001f, "Room floor inset");
        var rack = game.Run.Equipment;
        foreach (var kind in new[] { Part.RamCore, Part.PufferCore, Part.MushroomCore })
        {
            Array.Clear(rack, 0, rack.Length);
            rack[0] = new ChainItem(Part.Orbit);
            rack[1] = new ChainItem(kind);
            game.Gun.Refresh();
            game.Gun.Recover(game.Gun.Capacity);
            game.Gun.Tick(3f);
            game.TryFireWeapon(game.GroundBelow(game.transform.position + Vector3.left * 4f));
            Check(game.FriendlyShots.CountActive > 0, "Room carrier launch " + kind + " " + game.MuzzlePosition);
            for (int i = 0; i < 100 && game.Summons.Active.Count == 0; i++) yield return null;
            Check(game.Summons.Active.Count == 1, "Room summon missing " + kind);
            var agent = game.Summons.Active.Single();
            var start = agent.Position;
            float radius = Vector3.ProjectOnPlane(start - game.transform.position, Vector3.up).magnitude;
            Check(Mathf.Abs(radius - ExpectedSummonRadius) < .05f, "Room orbit spawn radius " + radius);
            float distance = 0f;
            for (int i = 0; i < 240; ++i)
            {
                yield return null;
                Check(agent.Alive, "Room summon disappeared " + kind);
                var p = agent.Position;
                Check(game.ground.Raycast(new Ray(p + Vector3.up, Vector3.down), out _, 2f),
                    "Summon off the room floor " + kind + " " + p);
                distance = Mathf.Max(distance, (p - start).magnitude);
            }
            Check(distance > 1f, "Room summon never moved " + kind);
            Debug.Log($"ROOM ORBIT PASS {kind} radius={radius:F2} displacement={distance:F2}");
            game.Summons.Clear();
        }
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
        CheckElementalRecoil(game, origin);
        CheckSummonOrbit(game);
    }

    static void CheckElementalRecoil(BattleSession game, Vector3 origin)
    {
        var spec = game.roster.First(s => s.role == EnemyRole.Ranged);
        int slot = Array.IndexOf(game.roster, spec);
        var enemy = game.SpawnAt(spec, false, origin);
        foreach (var kind in new[] { DamageKind.Lightning, DamageKind.Burn, DamageKind.Plague, DamageKind.Freeze })
        {
            float before = enemy.Hp;
            enemy.Hit(1f, Vector3.right, Part.DewCore, kind);
            Check(enemy.Hp < before && enemy.Capture(slot).knockbackVelocity == Vector3.zero, "Elemental recoil " + kind);
        }
        enemy.Hit(1f, Vector3.forward);
        Check(enemy.Capture(slot).knockbackVelocity.z > 0f, "Elemental damage consumed direct recoil");
        game.Retire(enemy, spec);
    }

    static void CheckSummonOrbit(BattleSession game)
    {
        var centre = game.transform.position;
        var ordinary = new Shot { Trajectory = Part.Orbit, OrbitSpeed = 24f };
        var step = new PartFlight().Step(game, ordinary, game.PlayerAimPosition, Vector3.forward, 24f, .3f);
        Check(Mathf.Abs(step.magnitude - 6.6f) < .01f, "Ordinary projectile orbit radius");
        foreach (var kind in new[] { Part.RamCore, Part.PufferCore, Part.MushroomCore })
        {
            var gun = new GunRuntime(new[] { new ChainItem(Part.Orbit), new ChainItem(kind) });
            Check(gun.TryFire(out var shot), "Orbit carrier " + kind);
            shot.SummonCore = game.Run.At(0);
            var impact = centre + Vector3.forward * 18f;
            game.Summons.OnImpact(shot, impact, Vector3.up);
            var agent = game.Summons.Active.Single();
            for (int i = 0; i < 50; i++)
            {
                game.transform.position += Vector3.right * .02f;
                agent.Tick(.01f);
            }
            Vector3 offset = Vector3.ProjectOnPlane(agent.Position - game.transform.position, Vector3.up);
            var expected = Quaternion.AngleAxis(3f / ExpectedSummonRadius * Mathf.Rad2Deg, Vector3.up) * Vector3.forward * ExpectedSummonRadius;
            Check((offset - expected).magnitude < .01f, "Moving orbit " + kind + " " + offset);
            int limit = kind == Part.PufferCore ? 2 : 4;
            for (int i = 0; i < limit * 2; ++i)
            {
                game.Summons.OnImpact(shot, impact, Vector3.up);
                for (int j = 0; j < 15; ++j) game.Summons.Tick(1f / 60f);
            }
            var active = game.Summons.Active;
            Check(active.Count == limit && !agent.Alive, "Orbit replacement " + kind);
            foreach (var unit in active)
            {
                Check(Mathf.Abs((unit.Position - game.transform.position).magnitude - ExpectedSummonRadius) < .01f,
                    "Sustained orbit " + kind);
                foreach (var other in active)
                    if (unit != other) Check((unit.Position - other.Position).magnitude > 4.5f, "Orbit spacing " + kind);
            }

            game.Summons.Clear();
            game.transform.position = centre;
            var wall = new GameObject("Orbit obstacle").AddComponent<BoxCollider>();
            wall.transform.position = centre + new Vector3(1f, 1f, ExpectedSummonRadius);
            wall.size = new Vector3(.25f, 2f, 1.5f);
            Physics.SyncTransforms();
            game.Summons.OnImpact(shot, impact, Vector3.up);
            agent = active.Single();
            bool passed = false;
            for (int i = 0; i < 180; i++)
            {
                game.Summons.Tick(1f / 60f);
                Check(!wall.bounds.Contains(agent.Aim), "Orbit crossed wall " + kind);
                var p = agent.Position - centre;
                if (p.x > 1.5f && Mathf.Abs(p.magnitude - ExpectedSummonRadius) < .01f) passed = true;
            }
            Check(passed, "Orbit failed to bypass wall " + kind);
            game.Summons.Clear();
            wall.transform.position = centre + new Vector3(0f, 1f, ExpectedSummonRadius);
            Physics.SyncTransforms();
            game.Summons.OnImpact(shot, impact, Vector3.up);
            var alternate = active.Single();
            Check(!wall.bounds.Contains(alternate.Aim) && Mathf.Abs((alternate.Position - centre).magnitude - ExpectedSummonRadius) < .01f,
                "Blocked orbit spawn " + kind);
            game.Summons.Clear();
            wall.enabled = false;
            Object.Destroy(wall.gameObject);

            shot.SummonOrbitSpeed = 0f;
            game.Summons.OnImpact(shot, impact, Vector3.up);
            Check((active.Single().Position - impact).magnitude < .01f, "Normal summon spawn " + kind);
            game.Summons.Clear();
        }
        Debug.Log("SUMMON ORBIT PASS");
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
        float cycle = s.attack.length + actor.Capture(slot).cooldown;
        Check(Mathf.Abs(cycle * .75f - (s.attack.length + row.AttackCooldown)) < .001f,
            "Ranged attack frequency " + mode);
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
