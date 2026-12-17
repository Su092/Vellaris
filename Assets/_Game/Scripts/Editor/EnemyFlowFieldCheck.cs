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
        Require(field.Steer(start, goal, Vector3.forward) == Vector3.forward, "Direct pursuit changed");

        for (int x = 122; x <= 134; x++) open[134 * width + x] = false;
        var slope = new byte[open.Length];
        for (int z = 130; z <= 138; z++)
        for (int x = 135; x <= 140; x++)
            slope[z * width + x] = EnemyFlowField.Window.MaxSlopeCost;
        field.Build(open, width, 128, 140, slope);
        Require(field.Steer(start, goal, Vector3.forward).x < 0f, "Ignored gentler route");
        Require(field.Steer(start, goal + Vector2.up * 20, Vector3.forward) == Vector3.forward,
            "Used stale field after player teleport");
        for (int z = 120; z < 134; z++)
            open[z * width + 122] = open[z * width + 134] = false;
        field.Build(open, width, 128, 140);
        Require(field.Steer(start, goal, Vector3.forward).z < 0f, "Did not leave U through rear opening");
        var point = start;
        for (int frame = 0; frame < 600 && (goal - point).magnitude > .5f; frame++)
        {
            Vector2 d = (goal - point).normalized;
            var step = field.Steer(point, goal, new Vector3(d.x, 0, d.y));
            point += new Vector2(step.x, step.z) * .1f;
            Require(open[(int)point.y * width + (int)point.x], "Route crossed wall");
        }
        Require((goal - point).magnitude <= .5f, "U route stalled at " + point);
        Require(field.Steer(Vector2.zero, goal, Vector3.right) == Vector3.right, "Outside window");
        for (int x = 122; x <= 134; x++) open[120 * width + x] = false;
        field.Build(open, width, 128, 140);
        Require(field.Steer(start, goal, Vector3.forward) == Vector3.forward, "Unreachable fallback");

        Array.Fill(open, false);
        open[128 * width + 128] = open[129 * width + 129] = true;
        field.Build(open, width, 129, 129);
        Require(field.Steer(start, start + Vector2.one, Vector3.left) == Vector3.left, "Diagonal corner cut");
        Array.Fill(open, true);
        field.Build(open, width, 1, 1);
        Require(field.Steer(new Vector2(60, 60), Vector2.one, Vector3.back) == Vector3.back, "Map edge");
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
        Require(nav.Steer(enemy, player, Vector3.forward) == Vector3.forward, "Unbuilt fallback");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        nav.Tick(player, 0f);
        while (nav.Steer(enemy, player, Vector3.forward) == Vector3.forward)
        {
            Require(watch.ElapsedMilliseconds < 5000, "Static wall not detected");
            System.Threading.Thread.Sleep(1);
            nav.Tick(player, .1f);
        }
        Require(nav.Steer(enemy, Vector3.back * 3, Vector3.forward) == Vector3.forward, "Live direct route");
        player = Vector3.right * 12f;
        enemy = new Vector3(-7f, 0f, 0f);
        watch.Restart();
        nav.Tick(player, .3f);
        while (nav.Steer(enemy, player, Vector3.right) == Vector3.right)
        {
            Require(watch.ElapsedMilliseconds < 5000, "Did not publish updated player window");
            System.Threading.Thread.Sleep(1);
            nav.Tick(player, .4f);
        }
        var margin = new Vector3(-5f, 0f, 0f);
        Require(nav.Steer(margin, player, Vector3.right).x < 0f, "Did not exit wall clearance");
        Debug.Log("ENEMY FLOW PHYSICS PASS");
    }
}
