#if ARENA_ROUTE_SMOKE && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using S.AppServices;
using S.Core;
using S.UI;
using UnityEngine;

namespace S.Battle
{
    // Compiled only by ArenaBuildGuard.BuildSmokePlayer. The release build contains no test driver.
    sealed class RouteSmoke : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartTest()
        {
            var host = new GameObject("Route test");
            DontDestroyOnLoad(host);
            host.AddComponent<RouteSmoke>();
        }

        void Update()
        {
            if (Time.realtimeSinceStartup > 100) Application.Quit(2);
        }

        IEnumerator Start()
        {
            yield return null;
            StartMenuPlay.LoadStartRoom();
            while (SceneLoadingView.IsLoading) yield return null;
            RunContext.Begin();
            var seen = new HashSet<string>();
            RunState run = null;
            for (int stage = 1; stage <= 4; stage++)
            {
                while (SceneLoadingView.IsLoading) yield return null;
                var game = FindAnyObjectByType<BattleSession>();
                if (!game || stage != game.Stage || !seen.Add(game.MapId) || (run != null && run != game.Run))
                    throw new Exception("Unexpected route or inventory at " + stage);
                if (game.Screen == ScreenState.Contract) game.SelectContract(-1);
                Debug.Log($"PLAYER MAP {stage} {game.MapId}");
                run = game.Run;
                if (stage == 1)
                {
                    game.waves.BossLimit = 2;
                    game.waves.RepeatSeconds = 1.5f;
                }
                if (stage == 4) game.waves.BossLimit = 3;
                game.waves.bossAt = 0;
                int rounds = stage == 1 ? 2 : 1;
                for (int round = 1; round <= rounds; round++)
                {
                    while (!game.Boss) yield return null;
                    if (game.CanExit) throw new Exception("Exit during encounter");
                    int charges = run.FusionCharges;
                    game.Boss.Hit(float.MaxValue);
                    if (run.FusionCharges != charges + 1) throw new Exception("Missing fusion charge");
                    if (stage == 4) break;
                    while (game.Screen != ScreenState.Upgrade) yield return null;
                    if (game.Offers.Length != 5) throw new Exception("Missing reward");
                    yield return new WaitForSecondsRealtime(1.6f);
                    game.Choose(0);
                    game.Choose(1);
                    game.ConfirmChest();
                    if (!game.CanExit || !game.ExitPortal) throw new Exception("Missing exit after reward");
                }
                if (stage == 4)
                {
                    while (game.Clearing) yield return null;
                    if (!game.CanExit || game.AlternatePortal || run.FreeBagSlots != run.Bag.Length - 8 ||
                        !game.Travel() || game.Screen != ScreenState.Victory)
                        throw new Exception("Wrong final portal");
                    var report = FindAnyObjectByType<S.Battle.UI.BattleSettlementView>();
                    var back = report.layout.Find("Return").GetComponent<UnityEngine.UI.Button>();
                    while (!back.interactable) yield return null;
                    back.onClick.Invoke();
                    while (SceneLoadingView.IsLoading) yield return null;
                    if (!FindAnyObjectByType<StartRoomPortal>() || report)
                        throw new Exception("Missing tavern arrival");
                    Debug.Log("WINDOWS ROUTE PLAY PASS");
                    Application.Quit(0);
                    yield break;
                }
                yield return null;
                if (!game.Travel()) throw new Exception("Transfer failed");
                while (game) yield return null;
            }
        }
    }
}
#endif
