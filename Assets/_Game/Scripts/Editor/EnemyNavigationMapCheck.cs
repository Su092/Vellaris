using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using S.Battle;
using S.World;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

// Run in an isolated batch editor with -executeMethod EnemyNavigationMapCheck.Run -quit.
public static class EnemyNavigationMapCheck
{
    public static void Run() => CheckMaps(false);
    public static void Bake() => CheckMaps(true);

    static void CheckMaps(bool bake)
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only");
        int checkedProfiles = 0, routes = 0;
        for (int id = 1; id <= 8; id++)
        {
            string name = $"Map{id:00}";
            EditorSceneManager.OpenScene($"Assets/_Game/Res/Scene/Arena/Arena_Scene_{name}.unity");
            var game = Object.FindAnyObjectByType<BattleSession>();
            var area = game.ground.GetComponent<LandscapePlayArea>();
            game.gameObject.layer = BattleSession.PlayerLayer;
            Physics.SyncTransforms();
            var watch = Stopwatch.StartNew();
            var field = new EnemyFlowField(game.ground, area.Centre, area.Radius, !bake);
            long init = watch.ElapsedMilliseconds;
            var layers = new Dictionary<EnemyFlowField.Layer, EnemySpec>();
            foreach (var spec in game.roster)
            {
                Measure(spec);
                var layer = field.For(spec);
                if (!bake && !layer.Sampled)
                    throw new InvalidOperationException($"{name} missing mask for {spec.model.name}");
                if (!layers.ContainsKey(layer)) layers.Add(layer, spec);
            }
            if (bake)
            {
                field.BakeCache();
                Debug.Log("Baked " + name + " navigation masks");
                continue;
            }
            if (!field.HasCache) throw new InvalidOperationException(name + " navigation cache missing or stale");
            var samples = Samples(id, game, area, field);
            watch.Restart();
            float time = 0;
            foreach (var target in samples)
            {
                time += 2;
                var versions = new Dictionary<EnemyFlowField.Layer, int>();
                foreach (var layer in layers.Keys)
                {
                    versions[layer] = layer.Version;
                    layer.Request();
                }
                var timer = Stopwatch.StartNew();
                while (true)
                {
                    field.Tick(target, time);
                    bool ready = true;
                    foreach (var layer in layers.Keys)
                        ready &= layer.Ready && layer.Version > versions[layer];
                    if (ready) break;
                    if (timer.ElapsedMilliseconds > 5000) throw new TimeoutException(name + " flow timeout");
                    Thread.Yield();
                }
                foreach (var pair in layers)
                {
                    var layer = pair.Key;
                    int arrived = 0;
                    // A player may be in a small clearing behind a narrow path.
                    // Let the worker finish its wider search before failing the ring.
                    for (int pass = 0; pass < 2 && arrived == 0; pass++)
                    {
                        if (pass > 0)
                        {
                            timer.Restart();
                            do
                            {
                                field.Tick(target, time);
                                Thread.Yield();
                            } while (layer.Building && timer.ElapsedMilliseconds < 5000);
                            if (layer.Building)
                                throw new TimeoutException($"{name} {pair.Value.model.name} expanded search timeout at {target}");
                        }
                        for (int i = 0; i < 64; i++)
                        {
                            float angle = i * Mathf.PI / 32f;
                            var point = target + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 20.5f;
                            if (!area.Contains(new Vector2(point.x, point.z), 1.5f) || !layer.Reachable(point)) continue;
                            if (!Arrives(layer, point, target))
                                throw new InvalidOperationException($"{name} {pair.Value.model.name} stalled {point} to {target}");
                            arrived++;
                        }
                    }
                    if (arrived == 0)
                        throw new InvalidOperationException($"{name} {pair.Value.model.name} no reachable spawn near {target}");
                    routes += arrived;
                    checkedProfiles++;
                }
            }
            Debug.Log($"NAV_MAP {name} init={init}ms positions={samples.Count} profiles={layers.Count} test={watch.ElapsedMilliseconds}ms");
        }
        Debug.Log(bake ? "ENEMY NAVIGATION BAKE PASS" :
            $"ENEMY NAVIGATION MAPS PASS combinations={checkedProfiles} routes={routes}");
    }

    static bool Arrives(EnemyFlowField.Layer layer, Vector3 p, Vector3 target)
    {
        for (int i = 0; i < 1800; i++)
        {
            var delta = target - p;
            if (delta.sqrMagnitude < .25f) return true;
            var guide = layer.Guide(p, target, delta.normalized);
            if (guide.route == EnemyFlowField.Route.Approach) return true;
            if (guide.route != EnemyFlowField.Route.Direct && guide.route != EnemyFlowField.Route.Detour) return false;
            Vector3 next = p + guide.direction * .12f;
            if (!layer.Clear(p, next)) return false;
            p = next;
        }
        return false;
    }

    // Select from the player's connected component. An overlap test alone
    // can incorrectly accept a point inside a closed non-convex mesh.
    static List<Vector3> Samples(int id, BattleSession game, LandscapePlayArea area, EnemyFlowField field)
    {
        var result = new List<Vector3> { game.transform.position };
        var mask = field.For(EnemyFlowField.Profile.Passage).open;
        int width = (int)Math.Sqrt(mask.Length);
        Vector2 origin = area.Centre - Vector2.one * (width * EnemyFlowField.Cell * .5f);
        Vector2 Grid(Vector3 p) => (new Vector2(p.x, p.z) - origin) / EnemyFlowField.Cell;
        var start = Grid(result[0]);
        var walk = new EnemyFlowField.Window(width);
        walk.Build(mask, width, (int)start.x, (int)start.y, wholeMap: true);
        // Regression cases where only the outer mouth is wide enough for a boss.
        if (id == 3) result.Add(new Vector3(87.88f, -.33f, -26.55f));
        if (id == 6) result.Add(new Vector3(53.11f, 1.32f, -59.55f));
        UnityEngine.Random.InitState(441 + id);
        for (int i = 0; result.Count < 24 && i < 2000; i++)
        {
            var q = area.Centre + UnityEngine.Random.insideUnitCircle * area.Radius;
            if (!area.Contains(q, .5f) || i < 900 && result.Count % 2 == 1 && area.Contains(q, 2f)) continue;
            var ray = new Ray(new Vector3(q.x, game.ground.bounds.max.y + 1, q.y), Vector3.down);
            if (!game.ground.Raycast(ray, out var hit, 60)) continue;
            var cost = walk.Cost(Grid(hit.point));
            if (cost < 0 || cost == int.MaxValue || (hit.point - result[result.Count - 1]).sqrMagnitude < 4) continue;
            result.Add(hit.point);
        }
        if (result.Count != 24) throw new InvalidOperationException($"Map{id:00} missing connected player samples");
        return result;
    }

    static void Measure(EnemySpec spec)
    {
        var model = Object.Instantiate(spec.model);
        model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0, spec.meshYaw, 0));
        model.transform.localScale = Vector3.one;
        var skin = model.transform.Find("Body").GetComponent<SkinnedMeshRenderer>();
        var mesh = new Mesh();
        skin.BakeMesh(mesh, false);
        var verts = mesh.vertices;
        var bounds = new Bounds(skin.transform.TransformPoint(verts[0]), Vector3.zero);
        foreach (var v in verts) bounds.Encapsulate(skin.transform.TransformPoint(v));
        spec.restBounds = new Bounds(bounds.center * spec.CombatSize, bounds.size * spec.CombatSize);
        Object.DestroyImmediate(mesh);
        Object.DestroyImmediate(model);
    }
}
