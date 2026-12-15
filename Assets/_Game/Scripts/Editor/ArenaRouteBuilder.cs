using System;
using System.Collections.Generic;
using System.Linq;
using S.Battle;
using S.EditorTools.Balance;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace S.EditorTools
{
    public static class ArenaRouteBuilder
    {
        const string Prefix = "Assets/_Game/Res/Scene/Arena/Arena_Scene_Map0";

        // Only run explicitly on new scene copies. Keep prefab links and the shared terrain intact.
        public static void BakeVariants()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            for (int map = 2; map <= 4; map++)
            {
                string path = Prefix + map + ".unity";
                var scene = EditorSceneManager.OpenScene(path);
                var game = UnityEngine.Object.FindFirstObjectByType<BattleSession>();
                var grove = scene.GetRootGameObjects().Single(o => o.name.Contains("ObstacleGrove")).transform;
                var random = new System.Random(1833 * map);
                float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
                float Floor(Vector2 p)
                {
                    if (!game.ground.Raycast(new Ray(new Vector3(p.x, 90, p.y), Vector3.down), out var hit, 160))
                        throw new Exception("Missing terrain at " + p);
                    return hit.point.y;
                }
                int pillar = 0, tree = 0, rock = 0;
                var occupied = new List<Vector2>();
                Vector2 start = map == 2 ? new Vector2(0,-24) : map == 3 ? new Vector2(-5,-21) : new Vector2(0,-12);
                game.transform.position = new Vector3(start.x, Floor(start) + .08f, start.y);
                foreach (Transform item in grove.Cast<Transform>().OrderBy(t => t.name.Contains("Tree") || t.name.Contains("Stone") ? 1 : 0))
                {
                    bool wood = item.name.Contains("Tree");
                    bool stone = item.name.Contains("Stone") || item.name.Contains("Shoal");
                    Vector2 p;
                    if (!wood && !stone)
                    {
                        float angle = pillar * Mathf.PI * 2 / 7;
                        p = map == 2 ? new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * 12f :
                            new Vector2((pillar % 2 == 0 ? 1 : -1) * (map == 3 ? 22 : 32), pillar * 10 - 28);
                        pillar++;
                    }
                    else if (map == 3 && wood && tree < 18)
                    {
                        p = new Vector2((tree % 3 - 1) * 10 + Range(-1,1), (tree / 3) * 8 - 15);
                        tree++;
                    }
                    else if (map == 4 && stone && rock < 16)
                    {
                        p = new Vector2((rock % 2 == 0 ? 1 : -1) * Range(12,21), (rock / 2) * 7 - 23);
                        rock++;
                    }
                    else
                    {
                        do p = new Vector2(Range(-118,118), Range(-118,118));
                        while (p.magnitude < 31 || (p-start).sqrMagnitude < 90 ||
                               occupied.Exists(other => (p-other).sqrMagnitude < 52));
                    }
                    occupied.Add(p);
                    item.localPosition = new Vector3(p.x, Floor(p) - (stone || wood ? .035f : .55f), p.y);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(item);
                }
                if (pillar < 5 || (map == 3 && tree < 18) || (map == 4 && rock < 16))
                    throw new Exception($"Incomplete layout {map} / {pillar} / {tree} / {rock}");
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new Exception(path);
                if (!scenes.Any(s => s.path == path)) scenes.Add(new EditorBuildSettingsScene(path,true));
                Debug.Log($"MAP BAKE PASS {map}: {occupied.Count} obstacles");
            }
            EditorBuildSettings.scenes = scenes.ToArray();
            BalanceCatalogBuilder.ValidateAndBuild();
        }
    }
}
