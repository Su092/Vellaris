using System;
using System.Collections;
using System.IO;
using System.Linq;
using S.Battle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class DewOrbPlayCheck
{
    const string Running = "DewOrbPlayCheck.Running";
    static IEnumerator steps;
    static double deadline;
    public static void Run() => Begin(false);
    public static void RunHeart() => Begin(true);
    static void Begin(bool heart)
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Run workspace/tools/test.ps1 -Suite DewOrb");
        EditorSceneManager.OpenScene("Assets/_Game/Res/Scene/Arena/Arena_Scene_Map01.unity");
        SessionState.SetBool("DewOrbPlayCheck.Heart", heart);
        SessionState.SetBool(Running, true);
        EditorApplication.EnterPlaymode();
    }
    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Tick;
    static void Tick()
    {
        if (!SessionState.GetBool(Running,false) || !Application.isPlaying) return;
        try
        {
            if (steps == null) { deadline = EditorApplication.timeSinceStartup + 80; steps = SessionState.GetBool("DewOrbPlayCheck.Heart", false) ? HeartCandyCheck.Exercise(Object.FindFirstObjectByType<BattleSession>()) : Exercise(); }
            Check(EditorApplication.timeSinceStartup < deadline, "Dew pickup timed out");
            if (steps.MoveNext()) return;
            if (!SessionState.GetBool("DewOrbPlayCheck.Heart", false)) Debug.Log("DEW ORB PLAY PASS");
            SessionState.SetBool(Running,false);
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            SessionState.SetBool(Running,false);
            EditorApplication.Exit(1);
        }
    }
    static BattlePickup[] Drops() => Object.FindObjectsByType<BattlePickup>(FindObjectsSortMode.None);
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
    static IEnumerator CheckBurstTail(BattleEnemy enemy, int existingDrops, bool victory)
    {
        while (Drops().Length == existingDrops && enemy.gameObject.activeSelf) yield return null;
        Check(enemy.gameObject.activeSelf && Drops().Length == existingDrops + 1, "Expected one orb before the burst ends");
        float appeared = victory ? Time.unscaledTime : Time.time;
        while (enemy.gameObject.activeSelf) yield return null;
        float lead = (victory ? Time.unscaledTime : Time.time) - appeared;
        Check(lead >= .14f && lead <= .26f && Drops().Length == existingDrops + 1, "Unexpected burst tail or duplicate drop: " + lead);
        Debug.Log($"Dew appeared {lead:F3}s before {enemy.name} finished");
    }

    static IEnumerator Exercise()
    {
        // The 1.2083 s burst drops at 80%. At 30 Hz its 242 ms tail samples as
        // 8 frames (267 ms), outside the 140-260 ms contract. Keep the bounds, sample at 60 Hz.
        Time.captureDeltaTime = 1f/60f;
        var game = Object.FindFirstObjectByType<BattleSession>();
        BattleEnemy enemy;
        while (!(enemy = Object.FindFirstObjectByType<BattleEnemy>())) yield return null;
        game.enabled = false;
        var killPoint = enemy.transform.position;
        int kills = game.Kills;
        Check(enemy.Hit(enemy.MaxHp) && game.Kills == kills + 1, "Death not registered");
        Check(enemy.gameObject.activeSelf && Drops().Length == 0, "Orb appeared on lethal hit");
        game.Pause();
        int paused = Time.frameCount;
        while (Time.frameCount < paused + 5) yield return null;
        Check(enemy.gameObject.activeSelf && Drops().Length == 0, "Paused burst produced an orb");
        game.Resume();
        var timing = CheckBurstTail(enemy, 0, false);
        while (timing.MoveNext()) yield return null;
        Time.captureDeltaTime = 1f/30f;
        var orb = Drops().Single();
        var mesh = orb.GetComponent<MeshFilter>().sharedMesh;
        Check(AssetDatabase.GetAssetPath(mesh).EndsWith("Battle_Model_DewPearl.obj") &&
            orb.GetComponent<Renderer>().sharedMaterial.shader.name == "S/Battle/Dew Pearl", "Wrong pickup assets");
        var p = orb.transform.position;
        Check(Vector2.Distance(new Vector2(p.x,p.z),new Vector2(killPoint.x,killPoint.z)) < .1f, "Drop left death location");
        float min=p.y, max=p.y;
        int first=Time.frameCount;
        while (Time.frameCount-first < 65)
        {
            float y=orb.transform.position.y;
            min=Mathf.Min(min,y); max=Mathf.Max(max,y);
            yield return null;
        }
        Check(max-min > .025f && max-min < .05f && Drops().Length==1, "Invalid hover or duplicate drop");
        game.Pause();
        var frozen=orb.transform.position;
        paused=Time.frameCount;
        while(Time.frameCount<paused+5) yield return null;
        Check(orb.transform.position == frozen, "Hover moved while paused");
        game.Resume();
        int xp=game.Run.Xp;
        float baseRadius = game.pickupRadius;
        Check(baseRadius > 2.5f && baseRadius == game.Catalog.Player.PickupRadius, "Base pickup radius");
        game.pickupRadius=1000f;
        while(orb.gameObject.activeSelf || Object.FindAnyObjectByType<BattleMagnetPickup>()) yield return null;
        Check(game.Run.Xp==xp+8 && Drops().Length==0, "Incorrect pickup settlement");
        game.pickupRadius=baseRadius;
        BattlePickup.Drop(game,p,48);
        Check(Drops().Single()==orb, "Pooled pickup was not reused");
        first=Time.frameCount;
        while(Time.frameCount-first<10) yield return null;
        Check(Vector3.Distance(orb.transform.position,p)<.05f, "Reused pickup kept attraction");

        // Replace the high-value orb to keep the level-up modal out of this check.
        game.Crystals.Release(orb);
        var target = game.transform.position + Vector3.up * .55f;
        var far = target + Vector3.right * 100f;
        BattlePickup.Drop(game, far, 1);
        BattleHeartPickup.Drop(game, far);
        BattleMagnetPickup.Drop(game, far);
        int pulse = game.MagnetPulse;
        BattleMagnetPickup.Drop(game, target + Vector3.forward * 2.5f);
        while (game.MagnetPulse == pulse) yield return null;
        BattlePickup.Drop(game, far, 1);
        game.Pause();
        var frozenMagnet = orb.transform.position;
        first = Time.frameCount;
        while (Time.frameCount - first < 5) yield return null;
        Check(orb.transform.position == frozenMagnet, "Magnet moved during pause");
        game.Resume();
        first = Time.frameCount;
        while (Time.frameCount - first < 60) yield return null;
        Check(game.MagnetPulse == pulse + 1 && !Object.FindAnyObjectByType<BattleMagnetPickup>(), "Magnet chain");
        Check(!orb.gameObject.activeSelf && Drops().Length == 1 && game.Run.Xp == xp + 9, "Snapshot or XP settlement");
        var candy = Object.FindAnyObjectByType<BattleHeartPickup>();
        Check(candy && Vector3.Distance(candy.transform.position, target) < 1f, "Full HP candy was lost");
        game.DamagePlayer(5f);
        while (candy.gameObject.activeSelf) yield return null;
        Check(game.Hp == S.Core.PlayerDef.MaxHp, "Magnet broke healing");
        Debug.Log("MAGNET PICKUP PLAY PASS");
        // Sample the final burst at the same 60 Hz as the first burst above.
        Time.captureDeltaTime = 1f / 60f;
        game.TestFinalStage();
        game.waves.bossAt=0f;
        game.enabled=true;
        while (!game.Boss) yield return null;
        var boss=game.Boss;
        boss.Hit(boss.MaxHp);
        Check(game.Clearing && game.Playing && Drops().Length==1, "Final clear or Boss drop timing changed");
        timing = CheckBurstTail(boss, 1, false);
        while (timing.MoveNext()) yield return null;
        Check(Drops().Length==2 && game.Run.Xp==xp+9, "Boss drop did not finish before portal entry");
    }
}
