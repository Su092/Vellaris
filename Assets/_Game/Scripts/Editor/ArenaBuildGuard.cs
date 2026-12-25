using System;
using System.IO;
using System.Linq;
using S.Battle;
using S.Core.Balance;
using S.Core.Spawning;
using S.Infrastructure.Flow;
using S.World;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace S.EditorTools
{
    public sealed class ArenaBuildGuard : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public static void ValidatePool()
        {
            var pool = GameDataCatalog.Current.MapPool;
            _ = new MapRoute(pool, 0);
            foreach (var id in pool)
            {
                string name = SceneFlowService.ArenaName(id);
                var matches = EditorBuildSettings.scenes.Where(s => s.enabled &&
                    Path.GetFileNameWithoutExtension(s.path) == name && File.Exists(s.path));
                if (matches.Count() != 1) throw new BuildFailedException("缺少唯一启用的场景 " + name);
            }
        }

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null) return;
            var pool = GameDataCatalog.Current.MapPool;
            var id = pool.FirstOrDefault(key => SceneFlowService.ArenaName(key) == scene.name);
            if (id == null) return;
            var games = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleSession>()).ToArray();
            if (games.Length != 1 || games[0].MapId != id || games[0].IsPractice || games[0].IsTestBattle)
                throw new BuildFailedException(id + " 的地图 ID 或战斗入口错误");
            var game = games[0];
            if (!game.ground || !game.ground.GetComponent<LandscapePlayArea>() || !game.hudPrefab ||
                !game.roster.Any(enemy => enemy.boss) || game.roster.Any(enemy => enemy.boss && !enemy.model))
                throw new BuildFailedException(id + " 缺少地形、HUD 或首领模型");
            var rewards = new SerializedObject(game).FindProperty("worldRewards");
            foreach (var field in new[] { "portalPrefab", "chestPrefab", "stationPrefab", "stationGuideMaterial" })
                if (!rewards.FindPropertyRelative(field).objectReferenceValue)
                    throw new BuildFailedException(id + " 缺少交互资源 " + field);
            Debug.Log("ARENA SCENE PASS " + id);
        }

        public static void BuildWindows() => Build(false);
        public static void BuildSmokePlayer() => Build(true);

        static void Build(bool smoke)
        {
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                target = BuildTarget.StandaloneWindows64,
                locationPathName = smoke ? "Builds/RouteSmoke/RouteSmoke.exe" : "Builds/FourMaps/Balabababa.exe",
                extraScriptingDefines = smoke ? new[] { "ARENA_ROUTE_SMOKE" } : Array.Empty<string>(),
                options = BuildOptions.None
            });
            if (result.summary.result != BuildResult.Succeeded) throw new BuildFailedException("Windows build failed");
            Debug.Log("WINDOWS FOUR MAP BUILD PASS");
        }
    }
}
