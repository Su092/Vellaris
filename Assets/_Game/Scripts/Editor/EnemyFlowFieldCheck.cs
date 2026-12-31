using System;
using S.Battle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class EnemyFlowFieldCheck
{
    static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
    }

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only");
        const int width = 256;
        var open = new bool[width * width];
        var field = new EnemyFlowField.Window();
        var goal = new Vector2(128.5f, 140.5f);
        var start = new Vector2(128.5f, 128.5f);
        Array.Fill(open, true);
        field.Build(open, width, 128, 140);
        Require(field.Guide(start, goal, Vector3.forward).direction == Vector3.forward, "Direct pursuit changed");

        for (int x = 122; x <= 134; x++) open[134 * width + x] = false;
        var slope = new byte[open.Length];
        for (int z = 130; z <= 138; z++)
        for (int x = 135; x <= 140; x++)
            slope[z * width + x] = EnemyFlowField.Window.MaxSlopeCost;
        field.Build(open, width, 128, 140, slope);
        Require(field.Guide(start, goal, Vector3.forward).direction.x < 0f, "Ignored gentler route");
        Require(field.Guide(start, goal + Vector2.up * 20, Vector3.forward).route == EnemyFlowField.Route.Waiting,
            "Used stale field after player teleport");
        for (int z = 120; z < 134; z++)
            open[z * width + 122] = open[z * width + 134] = false;
        field.Build(open, width, 128, 140);
        Require(field.Guide(start, goal, Vector3.forward).direction.z < 0f, "Did not leave U through rear opening");
        var point = start;
        for (int frame = 0; frame < 600 && (goal - point).magnitude > .5f; frame++)
        {
            Vector2 d = (goal - point).normalized;
            var step = field.Guide(point, goal, new Vector3(d.x, 0, d.y)).direction;
            point += new Vector2(step.x, step.z) * .1f;
            Require(open[(int)point.y * width + (int)point.x], "Route crossed wall");
        }
        Require((goal - point).magnitude <= .5f, "U route stalled at " + point);
        Require(field.Guide(Vector2.zero, goal, Vector3.right).route == EnemyFlowField.Route.Outside, "Outside window");
        for (int x = 122; x <= 134; x++) open[120 * width + x] = false;
        field.Build(open, width, 128, 140);
        Require(field.Guide(start, goal, Vector3.forward).route == EnemyFlowField.Route.Disconnected, "Unreachable fallback");

        Array.Fill(open, false);
        open[128 * width + 128] = open[129 * width + 129] = true;
        field.Build(open, width, 129, 129);
        Require(field.Guide(start, start + Vector2.one, Vector3.left).route == EnemyFlowField.Route.Disconnected, "Diagonal corner cut");
        Array.Fill(open, true);
        field.Build(open, width, 1, 1);
        Require(field.Guide(new Vector2(60, 60), Vector2.one, Vector3.back).direction == Vector3.back, "Map edge");
        // Full-map detour must be preferred over a dead-end entrance. The gap in
        // this wall falls outside the normal window, but inside the arena.
        Array.Fill(open, true);
        for (int x = 6; x < width; x++) open[134 * width + x] = false;
        field.Build(open, width, 128, 140);
        Require(field.Guide(start, goal, Vector3.forward).route == EnemyFlowField.Route.Disconnected,
            "Window should not see the distant opening");
        var full = new EnemyFlowField.Window(width);
        full.Build(open, width, 128, 140, wholeMap: true);
        Require(full.Guide(start, goal, Vector3.forward).direction.x < 0, "Did not expand to distant opening");

        // The player fits through a slit, the boss cannot. It may approach the
        // entrance without treating the slit as part of its own collision mask.
        Array.Fill(open, false);
        for (int z = 110; z <= 150; z++)
        for (int x = 118; x <= 138; x++)
            open[z * width + x] = z < 131 || z > 137;
        var passage = (bool[])open.Clone();
        for (int z = 131; z <= 137; z++) passage[z * width + 128] = true;
        full.Build(open, width, 128, 140, wholeMap: true, passage: passage, entry: 140 * width + 128);
        var mouth = new Vector2(128.5f, 130.5f);
        Require(full.Cost(start) < int.MaxValue &&
                full.Guide(mouth, goal, Vector3.forward).route == EnemyFlowField.Route.Approach &&
                !full.ClearSegment(start, goal), "Boss did not stop at the passage entrance");
        passage[134 * width + 128] = false;
        full.Build(open, width, 128, 140, wholeMap: true, passage: passage, entry: 140 * width + 128);
        Require(full.Cost(start) == int.MaxValue, "Sealed room became reachable");

        Debug.Log("ENEMY FLOW GRID PASS");

        // Exercise the same collider bake and asynchronous publication used by BattleSession.
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane).GetComponent<MeshCollider>();
        ground.transform.localScale = Vector3.one * 12f;
        var wall = new GameObject("wall").AddComponent<BoxCollider>();
        wall.transform.position = new Vector3(0f, 1f, 0f);
        wall.size = new Vector3(8f, 2f, .2f);
        Physics.SyncTransforms();
        var nav = new EnemyFlowField(ground, Vector2.zero, 60f);
        var player = Vector3.forward * 5f;
        var enemy = Vector3.back * 5f;
        Require(nav.Guide(enemy, player, Vector3.forward).route == EnemyFlowField.Route.Waiting, "Unbuilt fallback");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        nav.Tick(player, 0f);
        while (nav.Guide(enemy, player, Vector3.forward).route != EnemyFlowField.Route.Detour)
        {
            Require(watch.ElapsedMilliseconds < 5000, "Static wall not detected");
            System.Threading.Thread.Sleep(1);
            nav.Tick(player, .1f);
        }
        Require(nav.Guide(enemy, Vector3.back * 3, Vector3.forward).route == EnemyFlowField.Route.Waiting, "Stale direction");
        player = Vector3.right * 12f;
        enemy = new Vector3(-7f, 0f, 0f);
        watch.Restart();
        nav.Tick(player, .3f);
        while (nav.Guide(enemy, player, Vector3.right).route != EnemyFlowField.Route.Detour)
        {
            Require(watch.ElapsedMilliseconds < 5000, "Did not publish updated player window");
            System.Threading.Thread.Sleep(1);
            nav.Tick(player, .4f);
        }
        var margin = new Vector3(-5f, 0f, 0f);
        Require(nav.Guide(margin, player, Vector3.right).direction.x < 0f, "Did not exit wall clearance");
        Debug.Log("ENEMY FLOW PHYSICS PASS");
    }
}
