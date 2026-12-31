using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using S;
using S.Battle;
using S.Battle.UI;
using S.Core;
using S.Core.Spawning;
using S.Core.Balance;
using S.Core.Progression;
using S.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

public static class MapProgressionCheck
{
    const string Armed = "Arena.Progression.Armed";
    static IEnumerator test;
    static double deadline;
    static string step;

    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException(step + " / " + detail);
    }

    internal static void PrimeExitRoll(bool pair)
    {
        // Rewind to the matching draw so the actual reward flow performs the roll.
        for (int seed = 0; seed < 100; seed++)
        {
            UnityEngine.Random.InitState(seed);
            var state = UnityEngine.Random.state;
            if ((UnityEngine.Random.Range(0, 5) == 0) != pair) continue;
            UnityEngine.Random.state = state;
            return;
        }
        throw new InvalidOperationException("Missing exit roll");
    }

    static void CheckPortal(Transform portal, Material tavern = null)
    {
        var veil = portal.GetComponentsInChildren<MeshRenderer>().Single();
        var props = new MaterialPropertyBlock();
        veil.GetPropertyBlock(props);
        Check(!portal.GetComponent<StartRoomPortal>() && !portal.GetComponent<LODGroup>() &&
            veil.sharedMaterial.shader.name == "S/StartRoom/C1 Vortex" &&
            !ShaderUtil.ShaderHasError(veil.sharedMaterial.shader) && props.GetFloat("_BattleExit") == 1f,
            "expected frameless C1 vortex");
        Check(tavern ? veil.sharedMaterial == tavern && props.GetFloat("_MapPalette") == 0f &&
                !props.HasColor("_Current") && !props.HasColor("_Porcelain") : props.GetFloat("_MapPalette") == 1f,
            "wrong destination palette");
        var tint = Color.Lerp(tavern ? tavern.GetColor("_Current") : props.GetColor("_Current"), Color.white, .22f);
        var beam = portal.Find("Exit guide").GetComponent<LineRenderer>().startColor;
        beam.a = 1f;
        Check(Vector4.Distance(tint, beam) < .015f, "exit beam palette");
    }

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use batch mode");
        Rules();
        RunPlay();
    }

    public static void RunPlay()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use batch mode");
        EditorSceneManager.OpenScene("Assets/_Game/Res/Scene/StartRoom/StartRoom_Scene_Interior.unity");
        SessionState.SetBool(Armed,true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Tick;

    static void Tick()
    {
        if (!SessionState.GetBool(Armed,false) || !Application.isPlaying) return;
        try
        {
            if (test == null) { deadline = EditorApplication.timeSinceStartup + 120; test = Play(); }
            Check(EditorApplication.timeSinceStartup < deadline, "timeout");
            if (test.MoveNext()) return;
            Debug.Log("FOUR MAP PLAY PASS");
            SessionState.SetBool(Armed,false);
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            SessionState.SetBool(Armed,false);
            EditorApplication.Exit(1);
        }
    }

    static void CheckAdventureCurve(string[] ids)
    {
        var db = GameDataCatalog.Current;
        float baseHp = db.GetEnemyStats(null, EnemyArchetypeRole.Melee, false, false).BaseHp;
        foreach (string id in ids)
        {
            var rules = new SpawnRules();
            var map = db.GetSpawnRule(id);
            rules.Apply(map);
            float lastHp = 0, lastBoss = 0;
            for (int stage = 1; stage <= MapRoute.Length; stage++)
            {
                var director = new RunDirector(rules, stage: stage);
                Check(director.SpawnHealth(false, false, false) >= lastHp, "HP reset on arrival");
                var spec = db.Adventure[stage];
                director.Tick(spec.Seconds * .5f, 0, out _, out _, out _);
                var resumed = new RunDirector(rules, stage: stage);
                resumed.Restore(director.Capture());
                Check(Mathf.Approximately(resumed.Pressure, (stage - 1 + .325f) / MapRoute.Length) &&
                    resumed.Cap == director.Cap && resumed.WaveSize == director.WaveSize &&
                    resumed.SpawnHealth(true, true, false) == director.SpawnHealth(true, true, false),
                    "saved pressure " + id);
                resumed.Tick(spec.Seconds * .75f, 0, out _, out _, out bool due);
                float hp = resumed.SpawnHealth(false, false, false);
                float boss = resumed.SpawnHealth(true, true, false);
                Check(due && hp > lastHp && boss > lastBoss && resumed.Cap == spec.BossCap &&
                    Mathf.Approximately(hp, baseHp * (1 + map.NormalHpThreatBonus * stage / MapRoute.Length)), "difficulty curve " + id);
                lastHp = hp;
                lastBoss = boss;
            }
        }
        var run = new RunState(1);
        var economy = db.Economy;
        int cost = 0;
        for (int level = 1; level < economy.MaxLevel; level++)
            cost += economy.XpQuadA * level * level + economy.XpLinearB * level + economy.XpConstC;
        run.AddXp(cost - 1);
        Check(run.Level == RunState.MaxLevel - 1 && run.Xp == run.Need - 1, "last upgrade threshold");
        run.AddXp(1);
        run.AddXp(db.Economy.NormalXp);
        Check(run.Level == RunState.MaxLevel && run.Pending == RunState.MaxLevel - 1 && run.Xp == 0,
            "adventure upgrade cap");
    }

    public static void Rules()
    {
        PreparationCheck.Run();
        step = "route";
        S.EditorTools.ArenaBuildGuard.ValidatePool();
        var ids = S.Core.Balance.GameDataCatalog.Current.MapPool.ToArray();
        var required = Enumerable.Range(1, 8).Select(i => $"Map{i:00}").ToArray();
        Check(required.All(id => ids.Contains(id)), "missing official map");
        CheckAdventureCurve(ids);
        var openings = new HashSet<string>();
        var orders = new HashSet<string>();
        for (int seed = 0; seed < 1000; seed++)
        {
            var four = new MapRoute(ids.Take(4).ToArray(),seed);
            orders.Add(string.Join("/",Enumerable.Range(0,4).Select(i => four[i])));
            var a = new MapRoute(ids, seed);
            openings.Add(a[0]);
            var b = new MapRoute(ids.Reverse().ToArray(), seed);
            var branch = a.Choose(1, a[3]);
            Check(branch[0] == a[0] && branch[1] == a[3] && branch[2] == a[2] &&
                branch[3] == a[1] && !branch.CanOffer(2, a[0]), "portal route swap");
            Check(Enumerable.Range(0,4).All(i => a[i] == b[i]) &&
                Enumerable.Range(0,4).Select(i => a[i]).Distinct().Count() == 4, "seed or duplicates");
        }
        Check(openings.IsSupersetOf(required), "unreachable starting map");
        Check(orders.Count == 24,"missing permutations");
        foreach (var invalid in new[] { ids.Take(3).ToArray(), new[] {"A","B","C","A"} })
        {
            bool rejected = false;
            try { new MapRoute(invalid, 0); } catch (InvalidOperationException) { rejected = true; }
            Check(rejected,"invalid map pool accepted");
        }
        for (int stage = 1; stage <= MapRoute.Length; stage++)
        {
            var director = new RunDirector(new SpawnRules(), stage: stage);
            var t = director.Timeline;
            t.RecordKill(10000);
            director.Tick(1, 0, out _, out _, out _);
            Check(t.Capture().released == 60 && t.Capture().queued > 0, "kill smoothing");
            int count = 0;
            bool boss = false;
            while (!boss && director.Elapsed < t.Stage.Seconds)
            {
                director.Tick(1, 0, out _, out int elites, out boss);
                count += elites;
            }
            Check(boss && count == t.Stage.Elites.Length && Mathf.Approximately(director.Elapsed, t.Stage.Seconds * .8f), $"fastest route {stage} {count} at {director.Elapsed}");
            int cap = (int)(60 / t.Stage.BossInterval) * t.Stage.BossBatch;
            int water = 0, xp = 0;
            for (int i = 0; i <= cap; i++)
            {
                int w = 1, x = 8;
                t.LimitLoot(ref w, ref x);
                water += w;
                xp += x;
                if (i == 0) t.Restore(t.Capture());
            }
            Check(water == cap / 2 && xp == cap * 4, "boss loot limit");
        }
        for (int free = 0; free <= 2; free++)
        {
            var run = new RunState(31, 3, RunState.MaxLevel);
            while (run.FreeBagSlots > free) run.StoreReward(Parts.Available[0]);
            var reward = new RewardFlow(run, _ => false, 1);
            reward.Begin(RewardSource.MapBoss, null);
            Check(reward.Quota == 2 && !reward.Choose(-1),"boss quota");
            reward.Choose(0);
            reward.Choose(1);
            var slots = Enumerable.Range(0,2-free).Select(i=>new BagReplacement(i,run.Bag[i])).ToArray();
            var before = run.Bag.ToArray();
            Check(!reward.CommitBoss(new[] { default(BagReplacement) }) && before.SequenceEqual(run.Bag),"partial commit");
            Check(reward.CommitBoss(slots) && !reward.CommitBoss(slots) && run.FreeBagSlots == 0,"commit twice");
        }
        Debug.Log("MAP ROUTE AND REWARD RULES PASS");
    }

    static void CheckLiquid(BattleSession game)
    {
        var daylight = game.ground.GetComponent<S.World.LandscapeDaylight>();
        Color accent;
        if (daylight)
        {
            using var data = new SerializedObject(daylight);
            accent = Color.Lerp(data.FindProperty("colours.nearShade").colorValue,
                data.FindProperty("colours.nearLight").colorValue, .5f);
        }
        else
        {
            Check(game.MapId == "Map01", "missing daylight on " + game.MapId);
            accent = new Color(211f, 68f, 108.5f) / 255f;
        }
        Color.RGBToHSV(accent, out float hue, out _, out _);
        var material = game.Hud.GetComponentsInChildren<Image>(true).First(x => x.name == "Liquid").material;
        Check(material.shader == Resources.Load<Shader>("BattleLiquidPreview"),
            $"incorrect liquid shader on {game.MapId}: {material.shader.name}");
        Color actual = material.GetVector("_LiquidHue");
        var expected = Color.HSVToRGB(hue, 1f, 1f);
        Check(actual == expected, $"incorrect liquid hue on {game.MapId}: {actual} vs {expected}");
        Debug.Log($"UI hue {game.MapId} {hue * 360f:F1} degrees, test={game.IsTestBattle}");
    }

    static IEnumerator Play()
    {
        step = "room map tests";
        yield return null;
        var room = Object.FindAnyObjectByType<StartRoomKeyPrompt>();
        room.OpenTests();
        var panel = GameObject.Find("Map tests").transform.Find("Conversation");
        var previews = new HashSet<(Texture, Rect)>();
        foreach (string id in S.AppServices.RunContext.AvailableMaps())
        {
            var tile = panel.Find(id);
            Check(tile && tile.GetComponent<Button>().IsInteractable(), "missing test button " + id);
            var preview = tile.Find("Preview")?.GetComponent<RawImage>();
            Check(preview && preview.texture && previews.Add((preview.texture, preview.uvRect)),
                "missing or duplicate preview " + id);
        }
        panel.Find("Map08").GetComponent<Button>().onClick.Invoke();
        while (SceneLoadingView.IsLoading) yield return null;
        var single = Object.FindAnyObjectByType<BattleSession>();
        Check(single.IsTestBattle && single.FinalStage && single.MapId == "Map08", "single map mode");
        CheckLiquid(single);
        var sound = S.SfxRuntime.Instance;
        var oldSession = single.Sounds;
        single.Restart();
        while (SceneLoadingView.IsLoading) yield return null;
        single = Object.FindAnyObjectByType<BattleSession>();
        Check(single.IsTestBattle && single.MapId == "Map08", "test restart");
        Check(sound.Session == single.Sounds && sound.Session != oldSession &&
            !sound.Pools[(int)S.SfxBus.Ambience].voices[0].Active, "restart retained sound session");
        CheckLiquid(single);
        RoomTestVisit.ReturnToLobby();
        while (SceneLoadingView.IsLoading) yield return null;

        Check(sound.Session == null && sound.Pools.All(p => p.voices.All(v => !v.Active)), "lobby sound leak");
        step = "room";
        yield return null;
        var setup = S.AppServices.PreparationStore.Load();
        setup.SetPickupRadiusBonus(1.25f);
        S.AppServices.PreparationStore.Save(setup);
        var portal = Object.FindAnyObjectByType<StartRoomPortal>();
        var tavernVeil = portal.transform.Find("C1_MoonGate").GetComponent<MeshRenderer>().sharedMaterial;
        Check(tavernVeil, "missing tavern veil");
        var controller = Camera.main.GetComponentInParent<CharacterController>();
        controller.enabled = false;
        var portalCenter = portal.InteractionPoint;
        controller.transform.position = new Vector3(portalCenter.x, controller.transform.position.y, portalCenter.z - .9f);
        controller.enabled = true;
        Physics.SyncTransforms();
        var flags = controller.Move(Vector3.forward * 1.5f);
        Check((flags & CollisionFlags.Sides) != 0 && controller.transform.position.z < portalCenter.z,
            "player walked through the start portal");
        S.AppServices.RunContext.TestSeed = 731;
        Check(portal.TryInteract() && !portal.TryInteract() && SceneLoadingView.PortalActive, "start portal");
        var seen = new HashSet<string>();
        string expectedMap = null;
        RunState run = null;
        int water = 0, kills = 0;
        float hp = 0, elapsed = 0;
        double damage = 0;
        Part active = default;
        for (int stage = 1; stage <= 4; stage++)
        {
            step = "enter stage " + stage;
            BattleSession game;
            while (!(game = Object.FindAnyObjectByType<BattleSession>()) || SceneLoadingView.IsLoading) yield return null;
            Check(game.Screen != ScreenState.Contract && game.ContractOffers == null && game.Contract == null,
                "contracts suspended");
            Check(game.Playing && !game.IsTestBattle && game.Stage == stage && seen.Add(game.MapId), "route or HUD");
            Check(expectedMap == null || game.MapId == expectedMap, "wrong portal destination");
            Check(game.Director.Pressure >= (stage - 1f) / MapRoute.Length &&
                game.Director.Pressure < stage / (float)MapRoute.Length, "route pressure");
            CheckLiquid(game);
            Check(sound.Session == game.Sounds &&
                sound.Pools[(int)S.SfxBus.Ambience].voices[0].Active == (game.MapId == "Map01"), "arrival ambience");
            Debug.Log($"Map test {stage} {game.MapId}");
            Check(Mathf.Approximately(game.pickupRadius, game.Catalog.Player.PickupRadius + 1.25f), "pickup bonus lost or stacked");
            int expected = stage == 1 ? 0 : 2;
            var guides = Object.FindObjectsByType<StationGuide>().Where(g => g.name == "Chest guide").ToArray();
            Check(game.UnopenedChests == expected && guides.Length == expected, "unopened chest transfer");
            if (stage > 1)
                Check(Vector3.Distance(guides[0].transform.position, guides[1].transform.position) >= 3f, "stacked chests");
            foreach (var guide in guides)
            {
                var beam = guide.GetComponent<LineRenderer>();
                Check(beam.enabled && beam.startColor.g > .5f && beam.startColor.b < .25f, "gold chest beacon");
                Check(Vector3.Distance(game.transform.position, beam.transform.position) > 2.5f, "chest at entry");
            }
            if (stage == 1)
            {
                run = game.Run;
                game.DamagePlayer(12);
                game.OpenChestReward(0, null);
                Check(run.WaterPoints == game.Catalog.Economy.ChestOpenWater + 20, "Magic purse");
                game.Choose(0);
                game.Choose(game.Offers.Length);
                game.ConfirmChest();
                active = game.GetComponent<BattlePlayerView>().WeaponPrefab.Frame;
                Check(active != Part.DewCore, "second weapon");
            }
            else
            {
                Check(run == game.Run && run.WaterPoints == water && hp == game.Hp && kills == game.Kills, "state lost");
                if (stage == 2)
                {
                    var shields = game.Shields.Capture();
                    Check(shields.Length == 2 && game.Shield == 10f &&
                        Math.Abs(shields[1].remaining - shields[0].remaining - 1.25) < .001, "Shield transfer timers");
                    Debug.Log("SHIELD TRANSFER PASS");
                }
                Check(game.TotalElapsed >= elapsed && game.Director.Elapsed < 4 && game.DamageFor(active) == damage,"time or damage lost");
                Check(game.Menus.WeaponChoices.Count(game.OwnsWeapon) == 2 &&
                    game.GetComponent<BattlePlayerView>().WeaponPrefab.Frame == active, "dual loadout lost");
            }
            Check(!game.Travel(), "exit too early");
            step = "trigger " + stage;
            if (stage == 1)
            {
                var elite = game.roster.First(e => e.elite && !e.boss);
                game.SpawnAt(elite,false,game.transform.position + Vector3.forward * 10).Hit(float.MaxValue);
                game.SpawnAt(elite,false,game.transform.position - Vector3.forward * 10).Hit(float.MaxValue);
            }
            game.waves.bossAt = 0f;
            while (!game.Boss) yield return null;
            var boss = game.Boss;
            Check(!boss.transform.Find("Boss guide"), "Boss should have no guide beam");
            Check(game.Contours.TracksBoss(boss.BodyRenderer), "Missing boss contour");
            int before = game.Kills;
            int reveals = sound.Stats[(int)S.SfxId.CardReveal].requests;
            var deathGround = game.GroundBelow(boss.transform.position);
            boss.Hit(float.MaxValue, Vector3.zero, active);
            Check(game.UnopenedChests == 2, "chest count after boss death");
            Check(run.FusionCharges == stage, "boss fusion grant");
            var saved = S.AppServices.PreparationStore.Load();
            Check(saved.Has(MagicItem.Bell) && saved.Has(MagicItem.Prism) && saved.Equipped == MagicItem.Purse,
                "Magic unlocks must persist without auto-equipping");
            if (stage == 2) Check(run.WaterPoints == water + game.Catalog.Economy.BossWater, "boss payout");
            Check(game.Kills == before + 1 && !boss.Hit(1),"kill count");
            if (stage == 4)
            {
                step = "tavern portal";
                Check(game.Playing && game.Clearing && !game.Travel(), "settled on boss death");
                while (game.Clearing) yield return null;
                Check(game.CanExit && game.ExitPortal && !game.AlternatePortal && game.Offers == null &&
                    !Object.FindAnyObjectByType<BattleSettlementView>(), "final exit before settlement");
                CheckPortal(game.ExitPortal, tavernVeil);
                Check(game.DamageFor(active) > damage,"final blow");
                int finalKills = game.Kills;
                controller = game.GetComponent<CharacterController>();
                controller.enabled = false;
                game.transform.position = game.ExitPortal.position - game.ExitPortal.forward * 1.1f;
                controller.enabled = true;
                Physics.SyncTransforms();
                game.InteractNearby();
                Check(game.Screen == ScreenState.Victory && SceneLoadingView.PortalActive && !game.Travel(),
                    "final portal interaction");
                var overlay = Object.FindAnyObjectByType<SceneLoadingView>().GetComponent<Image>().material;
                Check(overlay.GetFloat("_MapPalette") == 0f &&
                    overlay.GetColor("_Current") == tavernVeil.GetColor("_Current") &&
                    overlay.GetColor("_Porcelain") == tavernVeil.GetColor("_Porcelain"), "return overlay palette");
                Debug.Log("TAVERN PORTAL PALETTE PASS");
                var origin = overlay.GetVector("_Origin");
                var gate = game.ExitPortal.GetComponentInChildren<MeshRenderer>().transform;
                var position = gate.position;
                float fade = Time.unscaledTime + .45f;
                while (Time.unscaledTime < fade) yield return null;
                Check(sound.Pools.All(p => p.voices.All(v => !v.Active)), "victory sound leak");
                Debug.Log("SFX PROGRESSION PASS");
                Check(!SceneLoadingView.Covered, "skipped expansion");
                var report = Object.FindAnyObjectByType<BattleSettlementView>();
                float expansion = overlay.GetFloat("_Expand");
                while (!SceneLoadingView.Covered)
                {
                    Check(gate.position == position && overlay.GetVector("_Origin") == origin, "portal moved");
                    Check(overlay.GetFloat("_Expand") >= expansion, "portal expansion reversed");
                    expansion = overlay.GetFloat("_Expand");
                    Check(report.layout.GetComponent<CanvasGroup>().alpha == 0f, "early settlement");
                    yield return null;
                }
                Check(overlay.GetFloat("_Expand") == 1f, "incomplete expansion");
                Debug.Log("FIXED PORTAL EXPANSION PASS");
                Check(game && report && !Object.FindAnyObjectByType<StartRoomHud>() &&
                    report.layout.Find("Summary/Kills/Value").GetComponent<Text>().text == finalKills.ToString(),
                    "missing report during transfer");
                var back = report.layout.Find("Return").GetComponent<Button>();
                while (!back.interactable) yield return null;
                report.statistics.onClick.Invoke();
                Check(report.breakdown.gameObject.activeSelf && game && SceneLoadingView.PortalActive,
                    "left arena before dismissing damage details");
                back.onClick.Invoke();
                while (game) yield return null;
                Check(SceneLoadingView.PortalActive && !report, "missing outward dissolve");
                while (SceneLoadingView.IsLoading) yield return null;
                var tavern = Object.FindAnyObjectByType<StartRoomHud>();
                Check(tavern && tavern.GetComponent<S.Player.LandscapeWalkTest>().enabled &&
                    Time.timeScale == 1f, "tavern controls not restored");
                Debug.Log("PORTAL EXPAND -> SETTLEMENT -> TAVERN REVEAL PASS");
                yield break;
            }
            step = "reward " + stage;
            while (game.Screen != ScreenState.Upgrade) yield return null;
            Check(game.Reward == RewardSource.MapBoss && game.Offers.Distinct().Count() == 5, "boss choices");
            var offers = game.Offers;
            game.Choose(-1);
            Check(offers == game.Offers && !game.Travel(),"skipped");
            float until = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            var view = game.Hud.transform.Find("Boss reward");
            var claim = view.GetComponentsInChildren<Button>().Single(b => b.name == "ConfirmChest");
            var cards = view.GetComponentsInChildren<Button>().Where(b => b.name.StartsWith("Card_") && b.interactable).ToArray();
            Check(cards.Length == 5,"card count " + cards.Length);
            cards[0].onClick.Invoke();
            cards[1].onClick.Invoke();
            Check(game.ChestPicks == 2 && claim.interactable && !cards[2].interactable,"toggle");
            view.GetComponentsInChildren<Button>().Single(b => b.name == "CloseButton").onClick.Invoke();
            Check(!claim.isActiveAndEnabled && game.Offers == offers && game.ChestPicks == 2, "close lost boss picks");
            view.GetComponentsInChildren<Button>().Single(b => b.name == "继续选择首领奖励").onClick.Invoke();
            Check(claim.isActiveAndEnabled && claim.interactable && game.Offers == offers && game.ChestPicks == 2,
                "reopening changed boss picks");
            if (stage == 2) while (run.FreeBagSlots > 0) run.StoreReward(Parts.Available[0]);
            Check(sound.Stats[(int)S.SfxId.CardReveal].requests == reveals, "boss replayed level cards");
            int free = run.FreeBagSlots;
            if (free >= 2) PrimeExitRoll(stage > 1);
            claim.onClick.Invoke();
            if (free < 2)
            {
                step = "overflow " + stage;
                Check(game.ReplacingParts, "missing replacement");
                while (!view.Find("Replacement layout")) yield return null;
                game.ArrangeBossBag();
                Check(game.Screen == ScreenState.Bag, "arrange");
                yield return null;
                Object.FindAnyObjectByType<UpgradeStationView>().layout.Find("Resume").GetComponent<Button>().onClick.Invoke();
                Check(game.Screen == ScreenState.Upgrade && game.Offers == offers && game.ChestPicks == 2,"rerolled");
                game.ConfirmChest();
                yield return null;
                yield return null;
                var layout = view.Find("Replacement layout");
                for (int i=0;i<2-free;i++) layout.Find("Bag " + i).GetComponent<Button>().onClick.Invoke();
                PrimeExitRoll(stage > 1);
                layout.Find("确认替换并领取").GetComponent<Button>().onClick.Invoke();
            }
            Check(game.CanExit && game.ExitPortal && run.FreeBagSlots == Math.Max(0,free-2),"exit locked");
            Check(Vector3.Distance(game.ExitPortal.position, deathGround) < .1f, "exit away from boss death");
            step = "travel " + stage;
            yield return null;
            Check(!game.Hud.transform.Find("Exit direction"), "unexpected exit label");
            var alternate = game.AlternatePortal;
            Check((alternate != null) == (stage > 1), "wrong portal count");
            CheckPortal(game.ExitPortal);
            var portalState = game.CaptureBattle().world;
            if (alternate)
            {
                CheckPortal(alternate);
                Check(Vector3.Distance(alternate.position, game.ExitPortal.position) >= 5f, "overlapping exits");
                Check(!seen.Contains(portalState.alternateMap) && portalState.alternateMap != game.NextMap,
                    "duplicate portal target");
            }
            var selected = alternate ? alternate : game.ExitPortal;
            expectedMap = alternate ? portalState.alternateMap : game.NextMap;
            Debug.Log($"PORTAL {stage} primary={game.NextMap} alternate={portalState.alternateMap} selected={expectedMap}");
            var exitBeam = selected.Find("Exit guide").GetComponent<LineRenderer>();
            Check(exitBeam && exitBeam.enabled && exitBeam.GetPosition(1).y > exitBeam.GetPosition(0).y, "missing exit beam");
            game.DamagePlayer(1000);
            Check(game.Playing,"unsafe after victory");
            hp = game.Hp; water = run.WaterPoints; kills = game.Kills;
            elapsed = game.TotalElapsed; damage = game.DamageFor(active);
            controller = game.GetComponent<CharacterController>();
            controller.enabled = false;
            // Approach from outside the solid door so the visibility ray hits the exit.
            game.transform.position = selected.position - selected.forward * 1.1f;
            controller.enabled = true;
            Physics.SyncTransforms();
            Check(Physics.Linecast(game.PlayerAimPosition, selected.position + Vector3.up, out var doorHit,
                BattleSession.MapMask, QueryTriggerInteraction.Ignore) && doorHit.transform == selected,
                "exit collision missing");
            var wall = new GameObject("Test wall").AddComponent<BoxCollider>();
            wall.size = new Vector3(2f, 3f, .08f);
            wall.transform.rotation = selected.rotation;
            wall.transform.position = (game.PlayerAimPosition + selected.position + Vector3.up) * .5f;
            Physics.SyncTransforms();
            game.InteractNearby();
            Check(game.Playing && string.IsNullOrEmpty(game.InteractionPrompt), "portal available through a wall");
            wall.enabled = false;
            Object.Destroy(wall.gameObject);
            yield return null;
            Check(!exitBeam.enabled && game.InteractionPrompt ==
                GameSettings.Caption(GameSettings.Key(GameAction.Interact)) + "  " + Loc.T("battle.enterPortal"),
                "exit prompt or beam at close range");
            Debug.Log("EXIT WALL AND BEAM PASS");
            if (stage == 1)
            {
                game.Shields.Add(7);
                game.Shields.Tick(1.25f);
                game.Shields.Add(3);
            }
            if (stage == 2) S.AppServices.RunContext.SimulateFailedArrival = true;
            game.InteractNearby();
            Check(game.Screen == ScreenState.Loading && SceneLoadingView.PortalActive && !game.Travel(),"portal interaction");
            while (game) yield return null;
            if (stage == 2)
            {
                step = "retry stage 3";
                while (!GameObject.Find("Transfer failed")) yield return null;
                Check(sound.Session == null && sound.Pools.All(p => p.voices.All(v => !v.Active)),
                    "rejected arrival bound sound");
                var rejected = S.AppServices.RunContext.Unclaimed;
                Check(rejected.Index == 2 && rejected.State == run, "pending transfer lost");
                Object.FindAnyObjectByType<SceneLoadingView>().Recover(false);
                while (SceneLoadingView.IsLoading) yield return null;
                Check(S.AppServices.RunContext.Unclaimed == null &&
                    Object.FindAnyObjectByType<BattleSession>().MapId == rejected.MapId, "retry changed route");
                Debug.Log("ARRIVAL RETRY PASS");
            }
        }
    }
}
