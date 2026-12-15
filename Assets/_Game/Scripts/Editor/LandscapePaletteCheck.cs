using System;
using System.Collections;
using System.IO;
using S.World;
using S.Battle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class LandscapePaletteCheck
{
    const string Running = "LandscapePaletteCheck.Running";
    static IEnumerator steps;
    static double deadline;

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use workspace/tools/test.ps1 -Suite LandscapePalette");
        EditorSceneManager.OpenScene("Assets/_Game/Res/Scene/Arena/Arena_Scene_Map01.unity");
        SessionState.SetBool(Running, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Tick;

    static void Tick()
    {
        if (!Application.isPlaying || !SessionState.GetBool(Running, false)) return;
        try
        {
            if (steps == null)
            {
                deadline = EditorApplication.timeSinceStartup + 60;
                steps = Exercise();
            }
            if (EditorApplication.timeSinceStartup >= deadline)
            {
                var palette = Object.FindAnyObjectByType<LandscapeDayNight>();
                throw new TimeoutException($"Map01 palette timed out. Night {palette.NightBlend}, green {palette.GreenBlend}, time scale {Time.timeScale}");
            }
            if (steps.MoveNext()) return;
            Debug.Log("LANDSCAPE PALETTE PASS");
            SessionState.SetBool(Running, false);
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            SessionState.SetBool(Running, false);
            EditorApplication.Exit(1);
        }
    }

    static IEnumerator Exercise()
    {
        // Keep combat events from pausing the map while the palette runs through all three endpoints.
        var battle = Object.FindAnyObjectByType<BattleSession>();
        battle.enabled = false;
        Time.captureDeltaTime = 1f / 30f;
        var palette = Object.FindAnyObjectByType<LandscapeDayNight>();
        Require(palette && palette.GreenBlend == 0f && palette.NightBlend == 0f, "Map01 should start in daylight");
        palette.SetGreen(true);
        while (palette.GreenBlend < .2f) yield return null;
        float partial = palette.GreenBlend;
        Require(partial < 1f, "Green palette snapped to its endpoint");
        Time.timeScale = 0f;
        int resumeFrame = Time.frameCount + 3;
        while (Time.frameCount < resumeFrame) yield return null;
        Require(palette.GreenBlend == partial, "Palette advanced while paused");
        palette.SetGreen(false);
        Require(palette.GreenBlend == partial, "Interrupted transition jumped");
        Time.timeScale = 1f;
        while (palette.GreenBlend > 0f) yield return null;

        palette.SetNight(true);
        while (palette.NightBlend < 1f || palette.GreenBlend > 0f) yield return null;
        palette.SetGreen(true);
        while (palette.GreenBlend < 1f) yield return null;
        Require(palette.TargetIsNight && palette.NightBlend == 0f &&
                Shader.GetGlobalFloat("_ArenaGreenBlend") == 1f &&
                Shader.GetGlobalFloat("_ArenaNightBlend") == 0f, "Incorrect weights entering green from night");
        CheckRenderedColours(Camera.main);
        palette.SetGreen(false);
        while (palette.NightBlend < 1f || palette.GreenBlend > 0f) yield return null;
        Require(palette.GreenBlend == 0f, "The previous night palette was not restored");
        palette.SetGreen(true);
        while (palette.GreenBlend < .2f) yield return null;
        palette.SetNight(false);
        while (palette.GreenBlend > 0f || palette.NightBlend > 0f) yield return null;
        Require(!palette.TargetIsGreen && !palette.TargetIsNight, "Day selection should exit green");

        BattleEnemy survivingElite = null;
        // Exercise the encounter triggers without unrelated waves killing the stationary player
        // or dropping experience close enough to open the upgrade screen.
        battle.TestFinalStage();
        battle.waves.startCount = battle.waves.endCount = 0;
        battle.waves.nearRadius = 40f;
        battle.waves.farRadius = 48f;
        battle.enabled = true;
        for (int stage = 0; stage < 4; stage++)
        {
            bool bossDue = stage == 3;
            float due = bossDue ? battle.waves.bossAt : battle.waves.firstElite + stage * battle.waves.eliteInterval;
            // Skip quiet time only. BattleSession.Update must issue and place each due enemy itself.
            battle.Director.Tick(due - battle.Director.Elapsed - .25f, 0, out _, out int skipped, out bool skippedBoss);
            Require(skipped == 0 && !skippedBoss, "Skipped an encounter deadline");

            BattleEnemy spawned = null;
            while (!spawned)
            {
                yield return null;
                foreach (var enemy in Object.FindObjectsByType<BattleEnemy>(FindObjectsSortMode.None))
                {
                    if (enemy.Hp <= 0 || enemy.IsBoss != bossDue || enemy == survivingElite) continue;
                    if (Array.Exists(battle.roster, spec => spec.elite && spec.model.name == enemy.name))
                    {
                        spawned = enemy;
                        break;
                    }
                }
            }
            Require(palette.TargetIsNight && !palette.TargetIsGreen, "Encounter failed to request night");
            while (palette.NightBlend < 1f) yield return null;

            if (stage == 1 || stage == 2)
            {
                if (stage == 2)
                {
                    survivingElite.Hit(float.MaxValue);
                    Require(palette.TargetIsNight, "One elite dying ended another elite's night");
                }
                survivingElite = spawned;
                continue;
            }
            spawned.Hit(float.MaxValue);
            Require(!palette.TargetIsNight, "Encounter failed to restore day");
            if (bossDue)
                Require(battle.Screen == ScreenState.Victory && Time.timeScale == 0f, "Missing victory screen");
            while (palette.NightBlend > 0f) yield return null;
            Require(Shader.GetGlobalFloat("_ArenaNightBlend") == 0f, "Daylight did not reach the rendered scene");
        }
    }

    static void CheckRenderedColours(Camera camera)
    {
        Require(camera, "Missing Map01 camera");
        var path = Environment.GetEnvironmentVariable("ARENA_GREEN_PREVIEW");
        int width = string.IsNullOrEmpty(path) ? 640 : 1920;
        int height = width * 9 / 16;
        var buffer = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var previousBuffer = RenderTexture.active;
        var previousTarget = camera.targetTexture;
        var image = new Texture2D(width, height, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = buffer;
            camera.Render();
            RenderTexture.active = buffer;
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            int green = 0, yellow = 0, upper = 0, lower = 0;
            var pixels = image.GetPixels32();
            for (int y = 0; y < height; y += 4)
            for (int x = 0; x < width; x += 4)
            {
                var c = pixels[y * width + x];
                if (y > 2 * height / 3) { upper++; if (c.g > c.r + 4 && c.g > c.b + 12) green++; }
                if (y < height / 3) { lower++; if (c.r > c.g + 8 && c.g > c.b + 20) yellow++; }
            }
            Require(green > upper / 4 && yellow > lower / 4,
                    $"Expected green sky and yellow foreground. Green {green}/{upper}, yellow {yellow}/{lower}");
            if (!string.IsNullOrEmpty(path)) File.WriteAllBytes(path, image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousBuffer;
            RenderTexture.ReleaseTemporary(buffer);
            Object.DestroyImmediate(image);
        }
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
