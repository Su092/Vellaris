using System;
using System.Collections;
using System.IO;
using System.Linq;
using S.Battle;
using S.Battle.UI;
using S.UI;
using S.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class LandscapePaletteCheck
{
    const string Running = "LandscapePaletteCheck.Running";
    static IEnumerator steps;
    static double deadline;

    public static void Run() => Start("Map01");
    public static void RunLiquidPreview() => Start("ToneTest");

    static void Start(string scene)
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Run this check in batch mode.");
        EditorSceneManager.OpenScene($"Assets/_Game/Res/Scene/Arena/Arena_Scene_{scene}.unity");
        SessionState.SetString(Running, scene);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Tick;

    static void Tick()
    {
        if (!Application.isPlaying) return;
        string scene = SessionState.GetString(Running, "");
        if (scene.Length == 0) return;
        try
        {
            if (steps == null)
            {
                deadline = EditorApplication.timeSinceStartup + 60;
                steps = scene == "ToneTest" ? ExerciseLiquidPreview() : Exercise();
            }
            if (EditorApplication.timeSinceStartup >= deadline)
            {
                if (scene == "ToneTest") throw new TimeoutException("Liquid preview timed out");
                var palette = Object.FindAnyObjectByType<LandscapeDayNight>();
                throw new TimeoutException($"Map01 palette timed out. Night {palette.NightBlend}, green {palette.GreenBlend}, time scale {Time.timeScale}");
            }
            if (steps.MoveNext()) return;
            Debug.Log(scene == "ToneTest" ? "LIQUID PREVIEW PASS" : "LANDSCAPE PALETTE PASS");
            SessionState.EraseString(Running);
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            SessionState.EraseString(Running);
            EditorApplication.Exit(1);
        }
    }

    static IEnumerator ExerciseLiquidPreview()
    {
        var preview = Object.FindAnyObjectByType<LandscapeTonePreview>();
        var hud = Object.FindAnyObjectByType<BattleHudView>();
        var battle = Object.FindAnyObjectByType<BattleSession>();
        var shader = Resources.Load<Shader>("BattleLiquidPreview");
        Require(preview && hud && battle && shader && shader.isSupported, "Missing test battle HUD or liquid shader");
        preview.Selection = LandscapeTonePreview.Tone.Honey;
        yield return null;
        battle.Pause();
        var pause = Object.FindAnyObjectByType<BattlePauseView>();
        pause.buttons[2].onClick.Invoke();
        var settings = Object.FindAnyObjectByType<MenuSettingsPanel>();
        var panel = settings.GetComponentsInChildren<Image>(true).Single(x => x.name == "Panel fill");
        var tabs = settings.GetComponentsInChildren<Image>(true).Where(x => x.name == "Liquid").ToArray();
        Require(tabs.Length >= 4 && tabs.All(x => x.material.shader == shader) && panel.material.shader == shader,
            "Opening settings should inherit the current palette");

        var images = hud.GetComponentsInChildren<Image>(true);
        var fills = images.Where(x => x.name == "Liquid" || x.name == "Droplet").ToArray();
        var bars = images.OfType<BattleHudLiquid>().Cast<Image>()
            .Append(pause.healthFill.GetComponent<Image>()).Append(pause.experienceFill.GetComponent<Image>())
            .Select(image => (image, image.color, image.material)).ToArray();
        Require(bars.Length >= 5, "Expected player HP, boss HP, XP and the two pause gauges");
        var hues = new System.Collections.Generic.HashSet<Vector4>();
        for (int i = 6; i >= 0; --i)
        {
            preview.Selection = (LandscapeTonePreview.Tone)i;
            int frame = Time.frameCount;
            while (frame == Time.frameCount) yield return null;
            Require(fills.All(x => x.material == panel.material) && (panel.material.shader == shader) == (i != 0),
                $"Inconsistent liquid palette for {preview.Selection}");
            Require(bars.All(b => b.image.color == b.color && b.image.material == b.material && b.material.shader != shader),
                $"HP and XP must keep their original colours for {preview.Selection}");
            Require(hud.PauseButton.targetGraphic.material.shader != shader, "Pause glass should stay untinted");
            if (i != 0) hues.Add(panel.material.GetVector("_LiquidHue"));
        }
        Require(hues.Count == 6 && panel.material == panel.defaultMaterial, "Expected six hues and a clean reset");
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
