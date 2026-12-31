using System;
using System.Collections;
using System.Linq;
using S;
using S.Battle;
using S.Battle.UI;
using S.Core;
using S.Infrastructure.Flow;
using S.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class PracticeRangeCheck
{
    const string Armed = "PracticeRangeCheck.Active";
    static IEnumerator steps;
    static double deadline;

    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    public static void Rules()
    {
        var meter = new PracticeDamage();
        meter.Record(0, 125);
        meter.Record(.5, 2.5);
        meter.Record(.5, 7);
        meter.Record(1, 6);
        Check(meter.Current == 15.5 && meter.Total == 140.5 && meter.Peak == 134.5, "Rolling DPS");
        meter.Advance(2);
        Check(meter.Current == 0 && meter.Peak == 134.5, "Idle DPS");
        Check(meter.DisplayDps(20.99) == 15.5 && meter.DisplayDps(21) == 0, "Hold DPS for 20 seconds");
        meter.Record(22, 80.7);
        Check(meter.DisplayDps(22) == 80.7, "New sample after idle");
        meter.Reset();
        Check(meter.Total == 0 && meter.Peak == 0 && meter.DisplayDps(22) == 0, "Reset DPS");
        var run = new RunState(1);
        Check(run.StoreReward(Part.Amplifier) && run.Move(run.Equipment.Length, 1) &&
            run.Bag[0] == null, "Regular inventory must consume items");
        Check(EditorBuildSettings.scenes.Count(s => s.enabled &&
            s.path.EndsWith("/" + SceneFlowService.PracticeRangeName + ".unity")) == 1, "Range not in build");
    }

    public static void Run()
    {
        Check(Application.isBatchMode, "Use Unity batch mode");
        Rules();
        EditorSceneManager.OpenScene("Assets/_Game/Res/Scene/Arena/Arena_Scene_StartMenu.unity");
        SessionState.SetBool(Armed, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Tick;

    static void Tick()
    {
        if (!SessionState.GetBool(Armed, false) || !Application.isPlaying) return;
        try
        {
            if (steps == null) { steps = Exercise(); deadline = EditorApplication.timeSinceStartup + 100; }
            Check(EditorApplication.timeSinceStartup < deadline, "Range test timeout");
            if (steps.MoveNext()) return;
            SessionState.SetBool(Armed, false);
            Debug.Log("PRACTICE RANGE PLAY PASS");
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            SessionState.SetBool(Armed, false);
            EditorApplication.Exit(1);
        }
    }

    static IEnumerator CheckCoreEffects(BattleSession game)
    {
        var targets = game.Range.Targets;
        var center = targets[1];
        var origin = game.MuzzlePosition;
        var direction = (center.Aim - origin).normalized;
        float baseDamage = game.Catalog.GetWeapon(Part.DewCore).BaseDamage;
        float summonPower = 14f + .4f * baseDamage;
        bool Near(double actual, float expected) => Math.Abs(actual - expected) < .001;
        Shot Make(int tier, params Part[] items)
        {
            var rack = items.Select(p => new ChainItem(p) { Level = tier }).ToArray();
            var gun = new GunRuntime(rack);
            Check(gun.TryFire(out var shot), "Could not fire " + items.Last());
            shot.StartFlight();
            return shot;
        }
        void Hit(Shot shot, float amount) =>
            game.Contact(shot, center, center.Aim, -direction, direction, amount);

        var floor = game.GroundBelow(center.transform.position - game.transform.forward * 2f);
        for (int tier = 1; tier <= 3; ++tier)
        {
            game.Range.Reset();
            var split = Make(tier, Part.Split, Part.DewCore);
            split.Damage = 10f;
            float expected = new[] { 2.5f, 3.5f, 5f }[tier - 1];
            int before = game.FriendlyShots.CountActive;
            Hit(split, split.Damage);
            Check(game.FriendlyShots.CountActive == before + 3, "Split projectile count");
            float settle = Time.time + .7f;
            while (Time.time < settle) yield return null;
            Check(Near(center.Meter.Total, 10f) && Near(game.Range.Combined.Total, 10f + 3 * expected) &&
                targets[0].Meter.Total > 0 && targets[2].Meter.Total > 0 &&
                game.FriendlyShots.CountActive == before, $"Split hit {tier} total={game.Range.Combined.Total} center={center.Meter.Total} flying={game.FriendlyShots.CountActive}");

            game.Range.Reset();
            game.LaunchProjectile(split, floor + Vector3.up * 2, Vector3.down, false, false);
            settle = Time.time + .7f;
            while (Time.time < settle) yield return null;
            Check(targets.All(t => Near(t.Meter.Total, expected)) && game.FriendlyShots.CountActive == before,
                $"Split floor {tier} total={game.Range.Combined.Total} center={center.Meter.Total} flying={game.FriendlyShots.CountActive}");
            Debug.Log($"SPLIT PASS tier={tier}, three rounds, each={expected}, enemy + ground");
        }
        game.Range.Reset();
        var empty = Make(1, Part.Split, Part.DewCore);
        // Just one target within five metres. The three launches should converge, not overlap.
        var outside = game.GroundBelow(targets[0].transform.position - game.transform.right * 3.5f);
        game.Contact(empty, null, outside, Vector3.up, Vector3.down, 10f);
        var grouped = Object.FindObjectsByType<BattleProjectile>();
        Check(grouped.Length == 3 && grouped.Select(p => p.transform.position).Distinct().Count() == 3,
            "Split launch lanes");
        float limit = Time.time + .7f;
        while (Time.time < limit) yield return null;
        Check(Near(targets[0].Meter.Total, 7.5f) && Near(game.Range.Combined.Total, 7.5f), "Split single target");
        game.Range.Reset();
        game.Combat.AreaImpact(empty, floor, Vector3.up, Vector3.down, 4f, 10f);
        Check(game.FriendlyShots.CountActive == 3, "One split per area impact");
        limit = Time.time + .7f;
        while (Time.time < limit) yield return null;
        Check(targets.All(t => Near(t.Meter.Total, 10f + 2.5f / 3f)), "Area split damage");
        Debug.Log("SPLIT PASS single target and area");
        game.Range.Reset();
        var far = floor + Vector3.up * 12f;
        game.Contact(empty, null, far, Vector3.up, Vector3.down, empty.Damage);
        var free = Object.FindObjectsByType<BattleProjectile>();
        Check(free.Length == 3 && free.All(p => p.transform.position.y > far.y && p.transform.forward.y > 0f) &&
            Vector3.Dot(free[0].transform.forward, free[1].transform.forward) < .5f, "Split fallback direction");
        float cutoff = Time.time + .9f;
        while (Time.time < cutoff) yield return null;
        Check(game.Range.Combined.Total == 0 && game.FriendlyShots.CountActive == 0, "Split fallback acquired distant targets");
        Debug.Log("SPLIT PASS no local target");

        game.Range.Reset();
        var focus = Make(1, Part.Plague, Part.Split, Part.FocusCore);
        game.Contact(focus, null, outside, Vector3.up, Vector3.down, 10f);
        Check(game.FriendlyShots.CountActive == 0 && Near(targets[0].Meter.Total, 7.5f) &&
            targets[0].Status.PlagueLayers == 3, "Split focus must hit immediately with attached status");
        game.Contact(Make(1, Part.FocusCore), targets[0], targets[0].Aim, -direction, direction, 1f);
        Check(Near(targets[0].Meter.Total, 7.5f + 1f + focus.FocusBurstRatio), "Split focus did not build marks");

        game.Range.Reset();
        Hit(focus, 10f);
        Check(Near(center.Meter.Total, 10f) && Near(game.Range.Combined.Total, 17.5f) &&
            targets[0].Meter.Total > 0 && targets[2].Meter.Total > 0, "Split beams stopped at their source target");

        game.Range.Reset();
        var laser = Make(1, Part.Split, Part.ChargeLaser);
        Hit(laser, 10f);
        Check(game.FriendlyShots.CountActive == 0, "Split laser fired droplets");
        limit = Time.time + .85f;
        while (Time.time < limit) yield return null;
        Check(Near(center.Meter.Total, 10f) && Near(game.Range.Combined.Total, 10f + 7.5f * laser.BeamTicks) &&
            targets[0].Meter.Total > 0 && targets[2].Meter.Total > 0,
            $"Split laser pulses total={game.Range.Combined.Total} center={center.Meter.Total}");
        Debug.Log("SPLIT PASS focus marks, status and laser pulses");

        game.Range.Reset();
        Vector3[] Wells() => Object.FindObjectsByType<ParticleSystem>()
            .Where(p => p.name == "引力场粒子").Select(p => p.transform.position).ToArray();
        void CheckWells(float areaScale, float fieldRadius)
        {
            var wells = Wells();
            Check(wells.Length == 4 && game.FriendlyShots.CountActive == 0,
                $"Expected four settled gravity fields, got {wells.Length}");
            for (int i = 0; i < wells.Length; i++)
                for (int j = 0; j < i; j++)
                {
                    var delta = Vector3.ProjectOnPlane(wells[i] - wells[j], Vector3.up);
                    Check(delta.magnitude >= 2f * GravityFieldParticles.CoreRadius(areaScale) &&
                        delta.magnitude < 2f * fieldRadius, $"Expected separate cores and overlapping fields, distance={delta.magnitude}");
                }
        }

        var gravity = Make(1, Part.Split, Part.Gravity);
        game.Contact(gravity, null, floor, Vector3.up, Vector3.down, 12f);
        Check(game.FriendlyShots.CountActive == 3, "Split gravity must launch three orbs");
        float started = Time.time;
        while (Time.time < started + 1f) yield return null;
        CheckWells(gravity.Area, 4f);
        while (Time.time < started + 4.25f) yield return null;
        // All four fields cover the centre. The three children share 25% of the original hit.
        Check(Near(center.Meter.Total, (12f + 3f) * 2.5f) && Wells().Length == 0,
            $"Overlapping gravity impacts and ticks, total={center.Meter.Total}");

        game.Range.Reset();
        var remote = game.GroundBelow(center.transform.position - game.transform.right * 5.15f);
        game.Contact(gravity, null, remote, Vector3.up, Vector3.down, 12f);
        started = Time.time;
        while (Time.time < started + 1f) yield return null;
        CheckWells(gravity.Area, 4f);
        while (Time.time < started + 4.25f) yield return null;
        Check(Near(center.Meter.Total, 2.5f), $"One child well impact and three ticks, total={center.Meter.Total}");

        game.Range.Reset();
        var wide = Make(3, Part.Caliber, Part.Split, Part.Gravity);
        Hit(wide, 12f);
        started = Time.time;
        while (Time.time < started + 1f) yield return null;
        CheckWells(wide.Area, 5f * wide.Area);
        while (Time.time < started + 6.25f) yield return null;
        Check(Near(center.Meter.Total, (12f + 6f) * 3.5f) && Wells().Length == 0,
            "Wide split gravity should clear its sites after the last tick");
        Debug.Log("SPLIT PASS separate gravity cores, overlapping damage, child ticks and enlarged radius");

        foreach (var kind in new[] { Part.FocusCore, Part.ChargeLaser })
        {
            game.Range.Reset();
            var shot = Make(2, Part.Bounce, kind);
            if (kind == Part.FocusCore) game.LaunchProjectile(shot, origin, direction, false, false);
            else game.SpecialAmmoService.TraceLaserPulse(shot, origin, direction);
            Check(targets.All(t => Near(t.Meter.Total, shot.Damage)), "Bounce recipients " + kind);
            if (kind == Part.FocusCore)
            {
                var segments = Object.FindObjectsByType<MeshRenderer>().Where(m => m.name == "Focus bounce" && m.enabled).ToArray();
                Check(segments.Length == 2 && segments.All(m => m.sharedMaterial == ((FocusRound)game.FocusImpactRound).beamMaterial &&
                    targets.Any(t => (t.Aim - m.transform.TransformPoint(Vector3.forward)).sqrMagnitude < .001f)),
                    "Focus bounce mesh endpoints");
            }
            else
            {
                var segments = Object.FindObjectsByType<LineRenderer>().Where(l => l.name == "Laser bounce" && l.enabled).ToArray();
                Check(segments.Length == 2 && segments.All(l => l.sharedMaterial == game.AmmoArt.ChargeLaser &&
                    targets.Any(t => (t.Aim - l.GetPosition(1)).sqrMagnitude < .001f)), "Laser bounce endpoints");
            }
        }
        game.Range.Reset();
        float turn = Vector3.Angle(Vector3.forward,
            PartFlight.TurnTowards(Vector3.forward, Vector3.right, .1f, FocusBeam.TrackingDegreesPerSecond));
        Check(Near(turn, 30f) && Near(Vector3.Angle(Vector3.forward,
            PartFlight.TurnTowards(Vector3.forward, Vector3.right, .1f)), 10f), "Focus-only homing turn rate");
        Debug.Log("BEAM BOUNCE AND TRACKING PASS");
        var lightning = Make(1, Part.Conductor, Part.Lightning, Part.DewCore);
        Hit(lightning, 10f);
        Check(Near(center.Meter.Total, 10f) && Near(targets[0].Meter.Total, 5.4f) &&
            Near(targets[2].Meter.Total, 5.4f), "Conductor extra hop");
        game.Range.Reset();
        game.Combat.AreaImpact(lightning, floor, Vector3.up, Vector3.down, 4f, 10f);
        Check(Near(game.Range.Combined.Total, 40.8f), "Only one lightning chain per explosion");
        game.Range.Reset();
        Hit(Make(2, Part.Bounce, Part.Split, Part.DewCore), 10f);
        Check(game.FriendlyShots.CountActive == 3, "Ricochets must not repeat the split");
        limit = Time.time + .7f;
        while (Time.time < limit) yield return null;
        // The shared 3.5 damage also bounces twice, just like the initial hit.
        Check(Near(game.Range.Combined.Total, (10f + 3.5f) * 3f) && game.FriendlyShots.CountActive == 0,
            "Split children must bounce without splitting again");
        game.Range.Reset();
        var marked = Make(1, Part.Burn, Part.Wildfire, Part.Plague, Part.Freeze, Part.Icicle, Part.DewCore);
        for (int i = 0; i < 5; i++) Hit(marked, 2f);
        Check(center.Frozen && center.Status.PlagueLayers == 5 && Near(center.Meter.Total, 12.7f) &&
            Near(game.Range.Combined.Total, 12.7f), "Five frost hits with independent statuses");
        float end = Time.time + 1.15f;
        while (Time.time < end) yield return null;
        Check(Near(center.Meter.Total, 12.7f + 2 * 2 * .18f * 1.35f + 5 * baseDamage * .08f) && center.Frozen,
            "Status tick rates or base damage");
        float thaw = center.Status.FrozenUntil;
        for (int i = 0; i < 5; i++) Hit(marked, .1f);
        Check(center.Status.FrozenUntil == thaw && Near(center.Status.Capture().burnDamage, 2f * .18f * 1.35f),
            "Weaker hits overwrote a burn or extended freeze");
        var poison = Make(1, Part.Plague, Part.DewCore);
        for (int i = 0; i < 30; i++) Hit(poison, .1f);
        Check(center.Status.PlagueLayers == 30 && Near(center.Status.Capture().plagueDamage, 30 * baseDamage * .08f),
            "Plague cap or excess damage");
        int active = game.FriendlyShots.CountActive;
        end = Time.time + .6f;
        while (Time.time < end && game.FriendlyShots.CountActive == active) yield return null;
        Check(!center.Frozen && game.FriendlyShots.CountActive > active, "Icicles on thaw");
        end = Time.time + .7f;
        while (Time.time < end) yield return null;
        game.Range.Reset();
        var trail = Make(1, Part.Trail, Part.DewCore);
        game.Combat.LeaveTrail(trail, origin, center.Aim);
        game.Combat.LeaveTrail(trail, center.Aim, origin);
        end = Time.time + 2.65f;
        while (Time.time < end) yield return null;
        Check(Near(center.Meter.Total, trail.Damage * .08f * 5), "Overlapping trail segments");
        game.Range.Reset();
        int starting = game.FriendlyShots.CountActive;
        var impact = Make(1, Part.DewCore, Part.ImpactRelay, Part.DewCore);
        for (int i = 0; i < 7; i++)
        {
            impact.StartFlight();
            Hit(impact, .1f);
        }
        Check(game.FriendlyShots.CountActive == starting + 4, "Impact relay cap");
        var boss = typeof(BattleEnemy).GetProperty(nameof(BattleEnemy.IsBoss));
        boss.SetValue(center, true);
        var kill = Make(1, Part.DewCore, Part.KillRelay, Part.DewCore);
        for (int i = 0; i < 3; i++) Hit(kill, .1f);
        Check(game.FriendlyShots.CountActive == starting + 4, "Early boss relay");
        Hit(kill, .1f);
        Check(game.FriendlyShots.CountActive == starting + 5, "Missing fourth boss hit");
        boss.SetValue(center, false);
        var back = Make(1, Part.ReturnShot, Part.DewCore);
        Hit(back, .1f);
        Hit(back, .1f);
        game.Combat.ReturnOnce(back, center.Aim, -direction);
        Check(game.FriendlyShots.CountActive == starting + 6, "Return must happen at most once");
        foreach (var kind in new[] { Part.Meteor, Part.SeedCore, Part.TwinLeaf })
        {
            var echo = Make(2, Part.ReturnShot, kind);
            int before = game.FriendlyShots.CountActive;
            game.Combat.ReturnOnce(echo, center.Aim, -direction);
            game.Combat.ReturnOnce(echo, center.Aim, -direction);
            Check(game.FriendlyShots.CountActive == before + 1, "One returning projectile " + kind);
        }
        end = Time.time + 1.1f;
        while (Time.time < end) yield return null;

        for (int tier = 1; tier <= 3; tier++)
        {
            game.Range.Reset();
            var meteor = Make(tier, Part.Meteor);
            game.Emit(meteor, targets[0].Aim, Vector3.forward, false, false);
            Check(Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None)
                .Count(l => l.name == "陨星预警") == 1 && game.Range.Combined.Total == 0, "One telegraph");
            float issued = Time.time;
            while (Time.time < issued + .55f) yield return null;
            Check(game.Range.Combined.Total == 0 && Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None)
                .Count(l => l.name == "陨星预警") == 1, "Meteor landed early " + tier);
            while (Time.time < issued + .95f) yield return null;
            Check(Near(targets[0].Meter.Total, meteor.Damage) && Near(center.Meter.Total, meteor.Damage) &&
                Near(targets[2].Meter.Total, tier == 1 ? 0f : meteor.Damage), "Meteor radius or damage " + tier);
        }
        game.Range.Reset();
        // Spawn without a carrier hit so every measured effect comes from the summon.
        SummonAgent Spawn(Shot carrier, float distance)
        {
            game.Range.Reset();
            carrier.SummonCore = game.Run.At(0); // use an owned slot for the lifetime check
            var at = center.transform.position - game.transform.forward * distance;
            game.Summons.OnImpact(carrier, at, Vector3.up);
            return game.Summons.Active.Single();
        }
        void Advance(SummonAgent agent, int ticks)
        {
            for (int i = 0; i < ticks; i++) agent.Tick(.01f);
        }

        var ram = Spawn(Make(1, Part.Amplifier, Part.FireRate, Part.Caliber, Part.Blast,
            Part.Burn, Part.Duration, Part.RamCore), 1.1f);
        Advance(ram, 240);
        Check(game.Range.Combined.Total == 0, "Early ram slam");
        Advance(ram, 8);
        Check(targets.All(t => Near(t.Meter.Total, summonPower * .85f * 1.15f * 1.2f) &&
            Near(t.Status.BurnEnd - Time.time, 3f * 1.3f) && t.AggroTarget == ram),
            "Ram attack rate, size, burn, attribution or duplicate area blasts");
        Advance(ram, 750);
        game.Range.Reset();
        Advance(ram, 75);
        Check(Near(center.Meter.Total, summonPower * 1.7f * 1.15f * 1.2f) && center.ForcedThreat == 100 &&
            center.Status.BurnEnd > Time.time, "Ram dash should hit once, apply parts and taunt");
        game.Summons.Clear();

        var puffer = Spawn(Make(1, Part.FireRate, Part.Overload, Part.Plague, Part.PufferCore), .65f);
        Advance(puffer, 71);
        Check(puffer.Stacks == 1 && center.Status.PlagueLayers == 1 && Near(center.Meter.Total, summonPower * .4f * 1.35f),
            "Puffer pulse or stack count");
        for (int i = 0; i < 49; i++) puffer.Hurt(.1f);
        Check(!puffer.Alive && puffer.Stacks == 50 && center.Status.PlagueLayers == 2 &&
            Near(center.Meter.Total, summonPower * (.4f + 3f) * 1.35f), "Puffer burst modifiers or recursion");
        game.Summons.Clear();

        var chain = Spawn(Make(3, Part.Lucky, Part.Lucky, Part.Lucky, Part.Lucky, Part.Critical, Part.Lightning, Part.PufferCore), .65f);
        Advance(chain, 81);
        Check(Near(center.Meter.Total, summonPower * .75f * 3.4f) && chain.Stacks == 1 &&
            targets.Where(t => t != center).All(t => Near(t.Meter.Total, summonPower * .75f * .65f) &&
                t.AggroTarget == chain), "Summon critical, lightning or secondary attribution");
        game.Summons.Clear();

        var mushroom = Spawn(Make(1, Part.FireRate, Part.Amplifier, Part.Plague, Part.Burn,
            Part.MushroomCore), 5f);
        Advance(mushroom, 89);
        end = Time.time + 1.5f;
        while (center.Meter.Total == 0 && Time.time < end) yield return null;
        Check(Near(center.Meter.Total, summonPower * .4f * 1.15f) && center.Status.PlagueLayers == 1 &&
            center.Status.BurnEnd > Time.time && center.AggroTarget == mushroom && game.Summons.Active.Count == 1,
            "Mushroom wave inheritance");
        game.Summons.Clear();
        game.Range.Reset();
        Debug.Log("SUMMON MODIFIERS PASS");
        Debug.Log("CORE COMBAT PASS");
    }

    static IEnumerator Exercise()
    {
        yield return null;
        var menu = Object.FindAnyObjectByType<StartMenuPlay>();
        var canvas = menu.GetComponentInParent<Canvas>().rootCanvas;
        menu.GetComponent<Button>().onClick.Invoke();
        var entry = canvas.GetComponentInChildren<SaveMenu>().range;
        Check(entry.interactable, "Menu entry");
        entry.onClick.Invoke();
        while (SceneLoadingView.IsLoading || !Object.FindAnyObjectByType<BattleSession>()) yield return null;
        yield return null;
        var game = Object.FindAnyObjectByType<BattleSession>();
        Check(game.IsPractice && game.Range != null && game.Playing, "Range boot");
        var targets = game.Range.Targets;
        Check(targets.Length == 3 && Object.FindObjectsByType<BattleEnemy>().Length == 3, "Practice target count");
        foreach (var actor in targets)
        {
            Check(actor.GetComponentsInChildren<MeshFilter>().All(m => m.sharedMesh), "Scarecrow mesh");
            Check(!Physics.Linecast(game.eyes.transform.position, actor.Aim, BattleSession.MapMask), "Blocked " + actor.name);
        }

        var dummy = targets[1];
        var position = dummy.transform.position;
        var figure = dummy.transform.Find("草扎偶");
        var box = dummy.GetComponent<BoxCollider>();
        var aim = dummy.Aim;
        var bounds = box.bounds;
        Check(dummy.Hit(1f, Vector3.left, reactionDirection: Vector3.right) && figure.localScale.y < 1f,
            "Missing hit compression");
        double hitTime = Time.timeAsDouble;
        while (Time.timeAsDouble < hitTime + .05) yield return null;
        Check(figure.up.x > .05f && dummy.Aim == aim && box.bounds == bounds, "Hit direction or moving hitbox");
        dummy.Hit(1f, Vector3.zero, kind: DamageKind.Burn);
        Check(figure.up.x > .05f, "Burn interrupted directional hit");
        game.Range.Reset();
        Check(figure.localRotation == Quaternion.identity && figure.localScale == Vector3.one,
            "Reset during hit reaction");
        game.TryFireWeapon(dummy.Aim);
        double end = Time.timeAsDouble + 2;
        while (Time.timeAsDouble < end && dummy.Meter.Total == 0) yield return null;
        Check(dummy.Meter.Total > 0, "Live projectile missed");
        game.Range.Reset();
        var shot = new Shot { Kind = Part.DewCore, SourceFrame = Part.DewCore, Burn = .5f, Duration = 1 };
        game.Contact(shot, dummy, dummy.Aim, Vector3.back, Vector3.forward, 200);
        game.Combat.ApplySecondaryHit(targets[0], 40, Part.DewCore, DamageKind.Blast);
        Check(dummy.Meter.Total == 200 && game.Range.Combined.Peak == 240 && dummy.PracticeBreaks > 0,
            "Overkill or multi-target accounting");
        end = Time.timeAsDouble + .8;
        while (Time.timeAsDouble < end) yield return null;
        Check(dummy.Meter.Total > 200 && dummy.Hp == dummy.MaxHp && game.Kills == 0 &&
            dummy.transform.position == position, "Status, movement or rewards");
        var stats = game.Hud.transform.Find("靶场统计");
        Check(stats && !stats.Find("全场"), "Unexpected summary panel");
        var label = stats.Find("单靶 1");
        var digitTemplate = stats.Find("Target").GetComponent<Text>();
        var total = label.Find("Total").GetComponent<Text>();
        var dps = label.Find("DPS").GetComponent<Text>();
        Check(label.Find("TotalLabel").GetComponent<Text>().text == Loc.T("practice.totalLabel") &&
            label.Find("DPSLabel").GetComponent<Text>().text == Loc.T("practice.dpsLabel") &&
            total.rectTransform.anchoredPosition.y > dps.rectTransform.anchoredPosition.y, "Target damage rows");
        foreach (var number in new[] { total, dps })
            Check(number.isActiveAndEnabled && number.text == "40" && number.font == digitTemplate.font &&
                number.fontSize == digitTemplate.fontSize && number.color == PartVisualLibrary.IvoryInk &&
                !number.GetComponent<Image>(), "Target damage digits");
        // Repeat the same damage outside the rolling window. Only the total changes.
        while (Time.timeAsDouble < end + .3) yield return null;
        targets[0].Hit(40, Vector3.forward);
        int hitFrame = Time.frameCount;
        while (Time.frameCount == hitFrame) yield return null;
        Check(total.text == "80" && dps.text == "40", "Stale total with unchanged DPS");
        game.Range.Reset();
        int resetFrame = Time.frameCount;
        while (Time.frameCount == resetFrame) yield return null;
        Check(!label.gameObject.activeSelf, "Reset should hide target damage");
        game.OpenStationLoadout();
        yield return null;
        var station = Object.FindAnyObjectByType<UpgradeStationView>();
        var run = game.Run;
        int start = run.Equipment.Length;
        var catalogue = station.layout.Find("Catalogue");
        Check(catalogue && !station.layout.Find("IconStyle") && !station.layout.Find("靶场装配"), "Catalogue controls");
        Check(run.Bag.All(p => p.Level == 3), "Practice catalogue should start at tier 3");
        var next = catalogue.Find("Next").GetComponent<Button>();
        foreach (bool core in new[] { true, false })
        {
            catalogue.Find(core ? "Cores" : "Plugins").GetComponent<Button>().onClick.Invoke();
            var indices = Enumerable.Range(0, Parts.Count).Where(i => Parts.IsBullet(Parts.Available[i]) == core).ToArray();
            Check(next.interactable == (indices.Length > 20), "Page navigation");
            for (int offset = 0; offset < indices.Length; offset += 20)
            {
                var visible = station.bag.Where(slot => slot.root.gameObject.activeSelf).ToArray();
                Check(visible.Select(slot => slot.target.Index - start).SequenceEqual(indices.Skip(offset).Take(20)),
                    "Catalogue page " + offset);
                var original = visible.Select(slot => slot.icon.sprite).ToArray();
                game.Menus.ToggleIconStyle();
                Check(PartVisualLibrary.CrayonIcons, "Activate crayon style");
                foreach (var slot in visible)
                    Check(BattleItemChoiceBuilder.ShowsIcon(slot.icon, run.At(slot.target.Index).Kind), "Switched icon " + slot.target.Index);
                game.Menus.ToggleIconStyle();
                Check(original.SequenceEqual(visible.Select(slot => slot.icon.sprite)), "Icon style round trip");
                if (next.interactable) next.onClick.Invoke();
            }
        }
        catalogue.Find(Parts.IsBullet(Parts.Available[0]) ? "Cores" : "Plugins").GetComponent<Button>().onClick.Invoke();
        for (int level = 1; level <= ItemFusion.MaxLevel; level++)
        {
            var tierButton = catalogue.Find("Tier " + level).GetComponent<Button>();
            tierButton.onClick.Invoke();
            Check(tierButton.image.color == Color.white, "Active tier button " + level);
            string numeral = PartVisualLibrary.TierLabel(level);
            Check(tierButton.GetComponentInChildren<Text>().text == numeral &&
                station.bag.Where(s => s.root.gameObject.activeInHierarchy)
                    .All(s => s.levelText.isActiveAndEnabled && s.levelText.text == numeral), "Tier labels " + level);
            Check(run.Bag.All(p => p.Level == level) && run.Bag.Select(p => p.Kind).SequenceEqual(Parts.Available),
                "Tier catalogue " + level);
        }
        station.QuickMove(start);
        station.QuickMove(start);
        Check(run.At(1).Level == ItemFusion.MaxLevel && run.At(1) != run.At(2) &&
            run.At(1) != run.Bag[0] && run.At(2).Kind == run.At(1).Kind, "Infinite copies");
        station.QuickMove(1);
        Check(run.At(1) == null && !game.MovePart(0, start), "Removal or only ammo lost");
        for (int i = 0; i < Parts.Count; i++)
            Check(game.MovePart(start + i, 1) && run.At(1).Kind == Parts.Available[i], "Replace " + i);
        Check(!game.MovePart(start, start + 1), "Modified catalogue");
        var gun = game.Gun;
        Check(station.weaponChoices.Select(w => w.Frame).SequenceEqual(S.Core.Balance.GameDataCatalog.Current.EnabledFrames), "Weapon count");
        foreach (var weapon in station.weaponChoices)
        {
            station.detail.ShowGun(station.nextWeapon, weapon);
            Check(station.detail.weaponEffect.gameObject.activeSelf &&
                !station.detail.tag.enabled && station.detail.description.text.Split('\n').Length == 4 &&
                station.detail.weaponEffect.text.Replace("\n", "") == S.GameText.WeaponEffect(weapon.Frame, true), "Weapon tooltip " + weapon.Frame);
            station.detail.Leave(station.nextWeapon);
            station.nextWeapon.onClick.Invoke();
            yield return null;
        }
        Check(station.weaponChoices.Count(game.OwnsWeapon) == 2 && game.Gun == gun &&
            run.At(2).Level == ItemFusion.MaxLevel, "Per-weapon loadouts");
        Check(game.Range.Combined.Total == 0 && Time.timeScale == 0f, "Paused range");
        var jelly = station.weaponChoices.Single(w => w.Frame == Part.JellyfishFrame);
        // Deliberately put the jellyfish in reserve before measuring its passive.
        var primary = station.weaponChoices[0];
        game.SelectStationWeapon(station.weaponChoices.Single(w => game.OwnsWeapon(w) && w != primary));
        game.SelectStationWeapon(jelly);
        game.SelectStationWeapon(primary);
        var assist = game.GunFor(jelly);
        int remaining = assist.Ammo;
        game.Resume();
        end = Time.timeAsDouble + 1.2;
        while (Time.timeAsDouble < end) yield return null;
        Check(assist.Ammo < remaining && game.Gun == gun && !game.Boss && game.Director.Elapsed == 0, "Companion and wave isolation");
        // Let the last bubble expire before measuring each primary weapon in isolation.
        var jellyRack = game.RackFor(jelly);
        var bubble = jellyRack[0];
        jellyRack[0] = null;
        assist.Refresh();
        end = Time.timeAsDouble + 3.7;
        while (Time.timeAsDouble < end) yield return null;
        Check(game.Range.Combined.Total > 0, "Stowed jellyfish spent ammo but never hit");
        game.Range.Reset();
        for (int i = 1; i < station.weaponChoices.Length; i++)
        {
            game.CyclePracticeWeapon();
            yield return null;
            var frame = station.weaponChoices[i].Frame;
            if (frame == Part.JellyfishFrame)
            {
                jellyRack[0] = bubble;
                assist.Refresh();
            }
            Check(game.Run.At(0).Kind == S.Core.Balance.GameDataCatalog.Current.GetWeapon(frame).DefaultAmmo, "Quick swap " + frame);
            game.Range.Reset();
            var kind = game.Run.At(0).Kind;
            var weapon = game.Catalog.GetWeapon(frame);
            float impact = weapon.BaseDamage * game.Catalog.GetAmmo(kind, 1).DamageMultiplier;
            var firedAt = Time.timeAsDouble;
            game.TryFireWeapon(kind == Part.GrenadeCore ? dummy.transform.position : dummy.Aim);
            Check(game.Gun.Ammo < game.Gun.Capacity || game.Gun.Channeling, "No shot from " + frame);
            end = Time.timeAsDouble + 3;
            while (Time.timeAsDouble < end && dummy.Meter.Total == 0) yield return null;
            Check(dummy.Meter.Total > 0, "No centre target damage from " + frame + " / " + kind);
            if (frame == Part.LeafFluteFrame)
            {
                for (int repeat = 0; repeat < 4; repeat++)
                {
                    game.Range.Reset();
                    game.Gun.Tick(1f / weapon.FireRate);
                    game.TryFireWeapon(dummy.transform.position);
                    end = Time.timeAsDouble + 1.5;
                    while (Time.timeAsDouble < end && dummy.Meter.Total == 0) yield return null;
                    Check(Math.Abs(dummy.Meter.Total - impact) < .001, "Low muzzle clearance, shot " + repeat);
                }
                Debug.Log("LEAF FLUTE GRENADE PASS");
            }
            if (frame == Part.SeedCore)
            {
                Check(Mathf.Approximately(game.Shield, impact * weapon.PassiveValue), "Only one pellet should grant shield during cooldown");
                var bar = game.Hud.transform.Find("Battle_Prefab_HPBar");
                var shield = bar.Find("Fill Mask/Shield Fill").GetComponent<Image>();
                var value = bar.Find("Shield Value").GetComponent<Text>();
                Check(value.enabled && value.alignment == TextAnchor.MiddleRight &&
                    value.text == Mathf.CeilToInt(game.Shield).ToString() &&
                    bar.Find("Health Value").GetComponent<Text>().text == "100 / 100", "Separate shield label");
                var rect = shield.rectTransform;
                Check(shield.gameObject.activeInHierarchy && rect.anchorMax == Vector2.one &&
                    Mathf.Abs(rect.anchorMin.x - (1f - game.Shield / PlayerDef.MaxHp)) < .0001f, "Right anchored shield");
                float hp = game.Hp;
                game.DamagePlayer(.1f);
                Check(Mathf.Approximately(game.Shield, impact * weapon.PassiveValue - .1f) && game.Hp == hp, "Shield before health");
                Check(Mathf.Abs(rect.anchorMin.x - (1f - game.Shield / PlayerDef.MaxHp)) < .0001f, "Shield absorption HUD");
                end = Time.timeAsDouble + PlayerDef.HitGrace + .05;
                while (Time.timeAsDouble < end) yield return null;
                game.DamagePlayer(game.Shield);
                Check(game.Shield == 0f && game.Hp == hp && !shield.gameObject.activeSelf && !value.enabled,
                    "Depleted shield should hide without changing health");
                game.Gun.Tick(1f);
                game.OnWeaponDamage(frame, 200f, false, dummy, false);
                Check(Mathf.Approximately(game.Shield, 10f) && value.text == "10", "Shield reactivation");
                double gained = Time.timeAsDouble;
                while (Time.timeAsDouble < gained + 4.9) yield return null;
                Check(game.Shield == 10f, "Early shield decay");
                while (Time.timeAsDouble < gained + 5.5) yield return null;
                Check(game.Shield > 0f && game.Shield < 10f && value.text == Mathf.CeilToInt(game.Shield).ToString() &&
                    Mathf.Abs(rect.anchorMin.x - (1f - game.Shield / PlayerDef.MaxHp)) < .0001f, "Shield fade HUD");
                while (Time.timeAsDouble < gained + 6.1) yield return null;
                Check(game.Shield == 0f && !shield.gameObject.activeSelf && !value.enabled, "Expired shield HUD");
                Debug.Log("SHIELD HUD PASS");
            }
            if (frame == Part.CrescentStaffFrame)
            {
                Check(kind == Part.MushroomCore && game.Summons.Active.Count == 1 &&
                    game.Summons.Active[0].Core == game.Run.At(0) && Mathf.Approximately(game.Summons.Active[0].Hp, 64f * 1.3f), "Crescent Staff did not summon its mushroom");
                var firstHit = dummy.Meter.Total;
                while (Time.timeAsDouble < end && dummy.Meter.Total == firstHit) yield return null;
                Check(Math.Abs(dummy.Meter.Total - firstHit - (14f + .4f * weapon.BaseDamage) * .4f) < .001, "Mushroom wave damage");
                game.Gun.Tick(1f);
                Check(game.Gun.TryFire(out var seed), "Additional summon carrier");
                var summons = game.Summons;
                var original = summons.Active[0];
                for (int j = 0; j < 4; j++)
                    summons.OnImpact(seed, dummy.Aim + Vector3.right * j, Vector3.up);
                Check(summons.Active.Count == 5 && original.Alive, "Crescent Staff cap per core");
                summons.OnImpact(seed, dummy.Aim + Vector3.right * 4, Vector3.up);
                Check(!original.Alive && summons.Active.Count == 5 && summons.Active.All(a => a.Alive),
                    "Full core should replace the expiring summon");

                // Give a newer summon less time than the oldest to distinguish lifetime from spawn order.
                var oldest = summons.Active[0];
                var shortest = summons.Active[3];
                shortest.Tick(.1f);
                summons.OnImpact(seed, dummy.Aim + Vector3.right * 5, Vector3.up);
                Check(!shortest.Alive && oldest.Alive && summons.Active.Count == 5 && !summons.Active.Contains(shortest),
                    "Replace the shortest remaining lifetime regardless of spawn order");
                summons.OnImpact(seed, dummy.Aim + Vector3.right * 6, Vector3.up);
                Check(!oldest.Alive && summons.Active.Count == 5 && summons.Active.All(a => a.Alive),
                    "Equal lifetimes should replace the oldest summon first");
                Debug.Log($"CRESCENT SUMMON PASS {kind} initial={firstHit} withWave={dummy.Meter.Total}");
                // Keep the persistent summon from scoring damage in the next weapon's test.
                game.Summons.Clear();
            }
            if (frame == Part.LilyBellStaffFrame)
            {
                for (int j = 0; j < 4; j++)
                {
                    game.Gun.Tick(1f / weapon.FireRate);
                    game.TryFireWeapon(dummy.Aim);
                }
                Check(Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None)
                    .Count(l => l.name == "陨星预警") == 5 && game.Gun.Ammo == game.Gun.Capacity - 25, "Fifth attack bonus meteor");
                end = Time.timeAsDouble + 1;
                while (Time.timeAsDouble < end) yield return null;
            }
            if (frame == Part.JellyfishFrame) { jellyRack[0] = null; assist.Refresh(); }
            // Finish the current attack before resetting meters for the next weapon.
            double settle = kind == Part.Bubble ? 3.6 : kind == Part.ChargeLaser ? .75 : .25;
            while (Time.timeAsDouble < firedAt + settle) yield return null;
        }
        game.CyclePracticeWeapon();
        Check(game.Gun == gun, "Quick swap failed to wrap");
        game.OpenStationLoadout();
        game.SelectStationWeapon(station.weaponChoices.Single(w => game.OwnsWeapon(w) && w != primary));
        game.SelectStationWeapon(station.weaponChoices.Single(w => w.Frame == Part.ButterflyConchFrame));
        game.SelectStationWeapon(primary);
        game.Resume();
        end = Time.timeAsDouble + 2.2;
        while (Time.timeAsDouble < end) yield return null;
        game.Range.Reset();
        int active = game.FriendlyShots.CountActive;
        dummy.Hit(200f, Vector3.zero, Part.ButterflyConchFrame);
        Check(game.FriendlyShots.CountActive == active + 1, "No passive butterfly on kill");
        end = Time.timeAsDouble + 1;
        while (Time.timeAsDouble < end && game.Range.Combined.Total == 200) yield return null;
        var conch = game.Catalog.GetWeapon(Part.ButterflyConchFrame);
        Check(Math.Abs(game.Range.Combined.Total - 200 - conch.BaseDamage * conch.PassiveValue) < .001, "Butterfly homing and damage");
        game.Range.Reset();
        Debug.Log("WEAPON PASSIVE PLAY PASS");
        var effects = CheckCoreEffects(game);
        while (effects.MoveNext()) yield return null;
        game.Pause();
        var pause = Object.FindAnyObjectByType<BattlePauseView>();
        Check(!pause.buttons[1].gameObject.activeSelf, "Unexpected defeat action");
        while (!pause.actions.interactable) yield return null;
        pause.buttons[3].onClick.Invoke();
        while (!Object.FindAnyObjectByType<StartMenuPlay>() || SceneLoadingView.IsLoading) yield return null;
        Check(!Object.FindAnyObjectByType<BattleSession>() && Time.timeScale == 1, "Range exit");
    }
}
