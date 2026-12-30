using System;
using System.IO;
using System.Linq;
using S.AppServices;
using S.Battle;
using S.Core;
using S.Core.Balance;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Run with -batchmode -quit -executeMethod EnemyRosterCheck.Run
public static class EnemyRosterCheck
{
    static readonly string[][] Rows =
    {
        new[] { "HornGuard", "CrownCobra" },
        new[] { "HookneckCrest", "HookcapTwin" },
        new[] { "HookneckSoft", "Clamp", "FinwheelSoft", "FinwheelFins", "Foldwing", "Stingray", "TwinMoon" },
        new[] { "BoulderPlated", "BoulderSoft", "HookcapTripod" }
    };

    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidDataException(reason);
    }

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only");
        var catalog = GameDataCatalog.Current;
        int scenes = 0;
        string[] order = null;
        foreach (var file in Directory.GetFiles("Assets/_Game/Res/Scene/Arena", "*.unity").OrderBy(p => p))
        {
            EditorSceneManager.OpenScene(file.Replace('\\', '/'));
            var game = Object.FindAnyObjectByType<BattleSession>();
            if (!game) continue;
            var roster = game.roster;
            string[] names = roster.Select(s => s.model.name).ToArray();
            order ??= names;
            Check(order.SequenceEqual(names), file + " changed save index order");
            Check(roster.Length == Rows.Sum(r => r.Length) && names.Distinct().Count() == names.Length, file);
            var normal = new EnemyRegistry.SpawnPool();
            var elites = new EnemyRegistry.SpawnPool();
            var bosses = new EnemyRegistry.SpawnPool();
            EnemyRegistry.FillPools(roster, catalog, normal, elites, bosses);
            Check(bosses.TotalWeight == Rows[(int)EnemyTier.Boss].Length, "Boss pool");
            Check(names[10] == "Battle_Model_HornGuard" && names[13] == "Battle_Model_CrownCobra", "Boss save slots");
            var boss = bosses.At(0);
            Check(EnemyRegistry.ResolveSavedSpec(roster, new BattleEnemy.Snapshot { boss = true, rosterIndex = 0 }) == boss,
                "Legacy boss migration");
            Check(normal.TotalWeight > 0 && elites.TotalWeight > 0, "Empty spawn pool");
            int Tickets(EnemyRegistry.SpawnPool pool, EnemySpec s) =>
                Enumerable.Range(0, pool.TotalWeight).Count(t => pool.At(t) == s);
            foreach (var s in roster)
            {
                var name = s.model.name;
                Check(Rows[(int)s.tier].Any(n => "Battle_Model_" + n == name), name + " tier");
                Check(Tickets(bosses, s) == (s.boss ? 1 : 0), name + " boss tickets");
                var saved = new BattleEnemy.Snapshot { boss = s.boss, rosterIndex = Array.IndexOf(roster, s) };
                Check(EnemyRegistry.ResolveSavedSpec(roster, saved) == s, name + " restore");
                Check(!s.model.transform.Find("Rig/InkBurst") &&
                    s.model.GetComponentsInChildren<Renderer>(true).Length == 1, name + " extra death mesh");
                Check(s.size == 1f && Mathf.Approximately(s.CombatSize, 1.20f), name + " combat scale");
                var row = catalog.GetEnemyStats(name, (EnemyArchetypeRole)s.role, s.elite, s.boss);
                Check(row.ModelKey == name && row.Boss == s.boss && row.Elite == s.elite &&
                    row.Role == (EnemyArchetypeRole)s.role, name + " stats");
                Check(Tickets(normal, s) == (s.elite ? 0 : row.DrawWeight), name + " regular weight");
                Check(Tickets(elites, s) == (s.tier == EnemyTier.Elite ? row.DrawWeight : 0), name + " elite weight");
                Check(s.impactTime > 0 && s.impactTime < 1, name + " release");
                foreach (var c in new[] { s.walk, s.attack, s.hit, s.death })
                {
                    Check(c && c.length > 0 && c.name.Contains(row.Id), name + " wrong clip");
                    Check(AnimationUtility.GetCurveBindings(c).All(b => s.model.transform.Find(b.path)), c.name + " unbound bone");
                }
                if (scenes == 0) CheckRetarget(s, game.GetComponent<BattlePlayerView>());
                if (s.role == EnemyRole.Ranged)
                {
                    Check(row.ShotRecoil > 0, name + " recoil");
                    CheckContraction(s, game.GetComponent<BattlePlayerView>());
                }
            }
            int weight = normal.TotalWeight;
            normal.Add(boss, 0);
            Check(weight == normal.TotalWeight, "Zero weight must be excluded");
            scenes++;
        }
        Check(scenes >= 6, "Missing game scenes");
        for (int i = 1; i <= 4; i++)
        {
            var rules = new SpawnRules();
            rules.Apply(catalog.GetSpawnRule("Map0" + i));
            CheckTimeline(rules, false, i);
            CheckTimeline(rules, true, i);
        }
        Debug.Log($"ENEMY ROSTER PASS {scenes} scenes, all spawn tickets, 4 maps in normal and trial modes");
    }

    static void CheckHitDirections(EnemyMotion motion, EnemySpec spec, Transform root, SkinnedMeshRenderer skin, float height)
    {
        // Compare identical poses so breathing, compression and asymmetric meshes cancel out.
        var mesh = new Mesh();
        try
        {
            Vector3 Centre(Vector3 direction, bool lethal = false)
            {
                root.rotation = Quaternion.Euler(0f, 37f, 0f);
                motion.Reset(912);
                if (!lethal) motion.Hit();
                motion.React(direction, DamageKind.Direct, false, lethal);
                for (int i = 1; i <= 5; i++)
                {
                    root.rotation = Quaternion.Euler(0f, 37f + 7f * i, 0f);
                    motion.Sample(lethal ? spec.death : spec.hit, i / 60f, 1f / 60f, Vector3.zero, Vector3.forward);
                }
                skin.BakeMesh(mesh);
                var sum = Vector3.zero;
                foreach (var point in mesh.vertices) sum += point;
                return skin.transform.TransformPoint(sum / mesh.vertexCount);
            }

            var finishing = Centre(Vector3.left, true) - Centre(Vector3.right, true);
            Check(finishing.x < -.05f * height, root.name + " missing finishing blow");
            var rest = Centre(Vector3.zero);
            for (int i = 0; i < 8; ++i)
            {
                var push = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                var delta = Vector3.ProjectOnPlane(Centre(push) - rest, Vector3.up);
                Check(Vector3.Dot(delta, push) > .01f * height && Vector3.Dot(delta.normalized, push) > .8f,
                    $"{root.name} wrong hit response for {push}, mesh moved {delta:F4}");
            }
        }
        finally { Object.DestroyImmediate(mesh); }
    }

    static void CheckRetarget(EnemySpec spec, BattlePlayerView view)
    {
        var obj = Object.Instantiate(spec.model);
        try
        {
            var root = obj.transform;
            if (!obj.GetComponent<Animator>()) obj.AddComponent<Animator>();
            var skin = root.Find("Body").GetComponent<SkinnedMeshRenderer>();
            float height = S.World.EnemyInkSplash.MeasureBody(root, skin).y;
            int count = root.GetComponentsInChildren<Renderer>(true).Length;
            using var motion = new EnemyMotion(root, spec, height, view.MotionSource, null);
            var bounce = root.Find("Rig/Root/Bounce");
            var core = bounce.Find("Core");
            var joints = core.GetComponentsInChildren<Transform>();
            var pins = joints.Where(j => j.name.StartsWith("Leg.", StringComparison.Ordinal) ||
                j.name.StartsWith("Knee.", StringComparison.Ordinal) || j.name.StartsWith("Foot.", StringComparison.Ordinal)).ToArray();
            var sockets = pins.Select(j => j.localPosition).ToArray();
            void CheckSockets()
            {
                for (int k = 0; k < pins.Length; ++k)
                    Check((pins[k].localPosition - sockets[k]).sqrMagnitude < 1e-10f,
                        obj.name + " displaced joint " + pins[k].name);
            }
            var reference = root.Find("Qingci motion/Rig/Root/Bounce/Hips");
            Check(reference && reference.Find("Chest/Head") && reference.Find("Leg.L/Foot.L"), obj.name + " character rig");
            Check(root.GetComponentsInChildren<Renderer>(true).Length == count, obj.name + " extra renderer");
            CheckHitDirections(motion, spec, root, skin, height);
            const int frames = 144;
            // TwinMoon expresses motion in millimetres of drift, not joint angles.
            var crescent = core.Find("Upper");
            float Difference(Pose a, Pose b) => crescent
                ? 1000f * Vector3.Distance(a.position, b.position)
                : Quaternion.Angle(a.rotation, b.rotation);
            var first = new Pose[frames];
            var squash = new float[frames];
            float idle = 0f, stride = 0f, reaction = 1f, mismatch = 0f, spread = 0f;
            for (int pass = 0; pass < 3; pass++)
            {
                root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var random = UnityEngine.Random.state;
                motion.Reset(pass == 2 ? 174 : 3541);
                Check(skin.enabled && (bounce.localScale - Vector3.one).sqrMagnitude < .0001f, obj.name + " pool scale");
                for (int i = 0; i < frames; ++i)
                {
                    const float dt = 1f / 48f;
                    float turn = i < 60 ? 0f : i < 85 ? 47f : -9f;
                    var velocity = i >= 35 && i < 100 ? Vector3.forward * 2.6f : Vector3.zero;
                    root.rotation = Quaternion.Euler(0f, turn, 0f);
                    root.position += root.rotation * velocity * dt;
                    if (i == 118) motion.Hit();
                    motion.Sample(spec.walk, 0f, dt, velocity, Vector3.forward);
                    CheckSockets();
                    foreach (var joint in joints)
                        Check((joint.position - root.position).sqrMagnitude < 9f * height * height, obj.name + " invalid pose");
                    var sample = new Pose(crescent ? crescent.localPosition : Vector3.zero, core.localRotation);
                    float y = bounce.localScale.y;
                    if (pass == 0)
                    {
                        first[i] = sample;
                        squash[i] = y;
                        if (i < 35) idle = Mathf.Max(idle, Difference(sample, first[0]));
                        if (i > 35 && i < 100) stride = Mathf.Max(stride, Difference(sample, first[34]));
                        if (i >= 118 && i < 126) reaction = Mathf.Min(reaction, y / squash[117]);
                    }
                    else if (pass == 1)
                    {
                        mismatch = Mathf.Max(mismatch, Difference(sample, first[i]));
                        Check(Mathf.Abs(y - squash[i]) < .001f, obj.name + " stale spring after reset");
                    }
                    else spread = Mathf.Max(spread, Difference(sample, first[i]));
                }
                if (pass == 2 && pins.Length > 0)
                {
                    foreach (var clip in new[] { spec.attack, spec.hit, spec.death })
                    for (int f = 0; f <= Mathf.CeilToInt(clip.length * 30f); f++)
                    {
                        motion.Sample(clip, Mathf.Min(clip.length, f / 30f), f == 0 ? 0f : 1f / 30f,
                            Vector3.zero, Vector3.forward);
                        if (skin.enabled) CheckSockets();
                    }
                }
                Check(UnityEngine.Random.state.Equals(random), obj.name + " consumed gameplay RNG");
                motion.Sample(spec.death, spec.death.length, .125f, Vector3.zero, Vector3.forward);
                Check(!skin.enabled, obj.name + " death channel");
            }
            Check(mismatch < .15f && spread > 1f, obj.name + " individual gait " + mismatch + "/" + spread);
            Check(idle > .05f && stride > 2f && reaction < .98f, obj.name + " missing idle, run or hit response");
            if (pins.Length >= 6 || core.Find("Dome") || core.Find("Tail/Tip"))
            {
                CheckSlope(motion, spec, skin);
                CheckSockets();
            }
            CheckDeathFloor(motion, spec, skin, bounce, Vector3.up);
            if (spec.hoverHeight > 0f)
                CheckDeathFloor(motion, spec, skin, bounce, new Vector3(.22f, 1f, -.13f));
            CheckAppendages(motion, spec, root, core);
            if (core.Find("Dome")) CheckJelly(motion, spec, skin, bounce, height);
            Debug.Log($"ENEMY MOTION {spec.model.name} idle={idle:F2} stride={stride:F2} hit={reaction:F3} " +
                $"spread={spread:F2} replay={mismatch:F3}");
        }
        finally { Object.DestroyImmediate(obj); }
    }

    static void CheckAppendages(EnemyMotion motion, EnemySpec spec, Transform root, Transform core)
    {
        string[] paths = spec.model.name switch
        {
            "Battle_Model_HornGuard" => new[] { "Helm", "Helm/Horn", "Helm/Guard.L", "Helm/Guard.R" },
            "Battle_Model_CrownCobra" => new[] { "NeckLow", "NeckLow/NeckHigh", "NeckLow/NeckHigh/Head", "Tail", "Tail/Tip" },
            "Battle_Model_Stingray" => new[] { "Wing.L", "Wing.R", "Wing.L/Tip.L", "Wing.R/Tip.R", "Tail/Whip", "Tail/Whip/Sting" },
            "Battle_Model_TwinMoon" => new[] { "Upper", "Lower" },
            _ => null
        };
        if (paths == null) return;
        motion.Reset(381);
        var bones = paths.Select(p => core.Find(p)).ToArray();
        var rest = bones.Select(t => t.localRotation).ToArray();
        var sockets = bones.Select(t => t.localPosition).ToArray();
        var coreRest = core.localRotation;
        bool drift = spec.model.name == "Battle_Model_TwinMoon";
        var excursion = new float[paths.Length];
        for (int i = 0; i <= (drift ? 108 : 90); ++i)
        {
            bool walk = i < 48;
            bool hit = drift && i >= 91;
            var clip = walk ? spec.walk : hit ? spec.hit : spec.attack;
            motion.Sample(clip, walk ? 0f : Mathf.Min(clip.length, (i - (hit ? 91 : 48)) / 24f),
                1f / 24f, walk ? Vector3.forward * 1.4f : Vector3.zero, Vector3.forward);
            for (int k = 0; k < paths.Length; k++)
            {
                float angle = Quaternion.Angle(rest[k], bones[k].localRotation);
                if (drift)
                {
                    float mm = 1000f * Vector3.Distance(sockets[k], bones[k].localPosition);
                    Check(angle < .1f && Quaternion.Angle(coreRest, core.localRotation) < .1f && mm < 22f,
                        "TwinMoon rotation or excessive drift " + paths[k]);
                    excursion[k] = Mathf.Max(excursion[k], mm);
                }
                else excursion[k] = Mathf.Max(excursion[k], angle);
            }
        }
        for (int k = 0; k < paths.Length; k++)
            Check(excursion[k] > 1f, root.name + " inactive joint " + paths[k]);
    }

    static void CheckDeathFloor(EnemyMotion motion, EnemySpec spec, SkinnedMeshRenderer skin, Transform bounce, Vector3 normal)
    {
        var mesh = new Mesh();
        try
        {
            var root = skin.transform.parent;
            root.SetPositionAndRotation(Vector3.up * spec.hoverHeight, Quaternion.identity);
            var ground = new Plane(normal, Vector3.zero);
            motion.Reset(29);
            const float dt = 1f / 48f;
            for (int f = 0; f <= 18; f++)
                motion.Sample(spec.attack, f * spec.attack.length * spec.impactTime / 18f, dt,
                    Vector3.zero, Vector3.forward, ground);
            Vector3 initial = bounce.localScale;
            bool flyer = spec.hoverHeight > 0f;
            var facing = bounce.rotation;
            var vertices = new System.Collections.Generic.List<Vector3>();
            bool moon = root.name.Contains("TwinMoon");
            bool bee = root.name.Contains("Foldwing");
            var bones = skin.bones;
            var weights = skin.sharedMesh.boneWeights;
            int Index(string name) => Array.FindIndex(bones, bone => bone.name == name);
            int core = Index("Core"), lower = Index("Lower"), upper = Index("Upper");
            int tail = Index("Tail"), sting = Index("Sting");
            float Gap(int bone, float sign = 1f)
            {
                float floor = float.PositiveInfinity;
                var matrix = skin.transform.localToWorldMatrix;
                for (int i = 0; i < vertices.Count; ++i)
                    if (weights[i].boneIndex0 == bone)
                        floor = Mathf.Min(floor, sign * ground.GetDistanceToPoint(matrix.MultiplyPoint3x4(vertices[i])));
                return floor;
            }
            float minimum = 1f, previous = 1f;
            for (int f = 0; f < 48; ++f)
            {
                motion.Sample(spec.death, f * dt, dt, Vector3.zero, Vector3.forward, ground);
                float t = f * dt;
                if (flyer)
                {
                    bool contact = t >= motion.BurstTime;
                    Check(skin.enabled != contact, root.name + " burst timing " + t);
                    if (moon) Check(Quaternion.Angle(facing, bounce.rotation) < .1f, "TwinMoon body rotation");
                    if (!contact && f != 8) continue;
                    // Bake the hidden pose too. This is the exact mesh used by the shell effect.
                    skin.BakeMesh(mesh, false);
                    mesh.GetVertices(vertices);
                    float gap = float.PositiveInfinity;
                    foreach (var v in vertices) gap = Mathf.Min(gap, ground.GetDistanceToPoint(skin.transform.TransformPoint(v)));
                    float x = bounce.localScale.x / initial.x;
                    float y = bounce.localScale.y / initial.y;
                    if (!contact)
                    {
                        Check(gap > .04f && x * x * y < .96f, root.name + " airborne compression");
                        continue;
                    }
                    Check(y < .8f && x > .8f, root.name + " impact squash");
                    if (moon)
                    {
                        float bottom = Gap(core), top = -Gap(core, -1f);
                        Check(bottom < -.1f && top > .1f && Mathf.Abs(bottom + top) < .12f, "TwinMoon immersion");
                        foreach (int bone in new[] { upper, lower })
                            Check(Mathf.Abs(Gap(bone)) < .005f && -Gap(bone, -1f) < .20f, "TwinMoon crescent off ground");
                    }
                    else
                    {
                        Check(Mathf.Abs(gap) < .005f, root.name + " burst off ground " + gap);
                        if (bee) Check(Gap(tail) < .025f && Gap(sting) > Gap(tail), "Foldwing balancing on sting");
                    }
                    return;
                }
                if (!skin.enabled)
                {
                    Check(f == 32, root.name + " body hide timing " + f);
                    break;
                }
                float expected = 1f - .20f * Mathf.SmoothStep(0f, 1f, t / .5f)
                    + .40f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.515f, 16f / 24f, t));
                Check((bounce.localScale - initial * expected).sqrMagnitude < 1e-8f,
                    root.name + " death curve mismatch at " + t);
                float ratio = bounce.localScale.y / initial.y;
                if (f < 24) Check(ratio > .8001f && ratio <= previous + .0001f, root.name + " early compression " + f);
                if (f == 24) Check(Mathf.Abs(ratio - .80f) < .0001f, root.name + " 0.5 s compression");
                Check(ratio >= .799f && ratio <= 1.201f, root.name + " death scale " + ratio);
                if (ratio > previous + .001f) Check(minimum <= .807f, root.name + " premature rebound");
                minimum = Mathf.Min(minimum, ratio);
                previous = ratio;
                if (minimum > .81f) continue;
                skin.BakeMesh(mesh, false);
                mesh.GetVertices(vertices);
                var world = skin.transform.localToWorldMatrix;
                float low = float.PositiveInfinity;
                foreach (var v in vertices) low = Mathf.Min(low, ground.GetDistanceToPoint(world.MultiplyPoint3x4(v)));
                Check(low > -.005f && low < .01f, root.name + " death floor " + low);
            }
            Check(!skin.enabled && minimum <= .807f && previous > 1.12f, root.name + " death collapse");
        }
        finally { Object.DestroyImmediate(mesh); }
    }

    static void CheckSlope(EnemyMotion motion, EnemySpec spec, SkinnedMeshRenderer skin)
    {
        var mesh = new Mesh();
        try
        {
            var root = skin.transform.parent;
            root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var vertices = new System.Collections.Generic.List<Vector3>();
            motion.Reset(948);
            var slope = new Plane(new Vector3(.22f, 1f, -.13f), Vector3.zero);
            for (int i = 0; i < 24; ++i)
            {
                root.rotation = Quaternion.Euler(0, i * 6f, 0);
                motion.Sample(spec.walk, 0f, 1f / 48f, Vector3.zero, Vector3.forward, slope);
                skin.BakeMesh(mesh, false);
                mesh.GetVertices(vertices);
                float gap = float.PositiveInfinity;
                var world = skin.transform.localToWorldMatrix;
                foreach (var v in vertices)
                    gap = Mathf.Min(gap, slope.GetDistanceToPoint(world.MultiplyPoint3x4(v)));
                Check(gap > -.001f && gap < .008f, spec.model.name + " slope contact " + gap);
            }
        }
        finally { Object.DestroyImmediate(mesh); }
    }

    static void CheckJelly(EnemyMotion motion, EnemySpec spec, SkinnedMeshRenderer skin, Transform bounce, float height)
    {
        var mesh = new Mesh();
        try
        {
            var vertices = new System.Collections.Generic.List<Vector3>();
            var root = skin.transform.parent;
            root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            motion.Reset(95);
            float shortest = 2f, longest = 0f, flat = 1f;
            for (int i = 0; i < 128; ++i)
            {
                var velocity = i < 91 ? Vector3.forward * 2.8f : Vector3.zero;
                motion.Sample(spec.walk, 0f, 1f / 48f, velocity, Vector3.forward);
                skin.BakeMesh(mesh, false);
                mesh.GetVertices(vertices);
                var m = root.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                float floor = float.PositiveInfinity;
                foreach (var v in vertices) floor = Mathf.Min(floor, m.MultiplyPoint3x4(v).y / height);
                Check(Mathf.Abs(floor) < .006f, spec.model.name + " slime lost floor " + floor);
                var scale = bounce.localScale;
                Check(Mathf.Abs(scale.x * scale.y * scale.z - 1f) < .001f, spec.model.name + " jelly volume");
                if (i >= 15 && i < 91)
                {
                    shortest = Mathf.Min(shortest, scale.z);
                    longest = Mathf.Max(longest, scale.z);
                    flat = Mathf.Min(flat, scale.y);
                }
            }
            Check(longest - shortest > .17f && flat < .9f && Mathf.Abs(bounce.localScale.z - 1f) < .09f,
                spec.model.name + " crawl extension or settle");
        }
        finally { Object.DestroyImmediate(mesh); }
    }

    static void CheckContraction(EnemySpec s, BattlePlayerView view)
    {
        var obj = Object.Instantiate(s.model);
        try
        {
            if (!obj.GetComponent<Animator>()) obj.AddComponent<Animator>();
            var bounce = obj.transform.Find("Rig/Root/Bounce");
            var bindUp = bounce.up;
            var skin = obj.transform.Find("Body").GetComponent<SkinnedMeshRenderer>();
            float height = S.World.EnemyInkSplash.MeasureBody(obj.transform, skin).y;
            using var motion = new EnemyMotion(obj.transform, s, height, view.MotionSource, null);
            motion.Reset(123);
            Check(Vector3.Dot(bindUp, bounce.up) > .9999f, "FBX rest rotation changed");
            Check(Vector3.Dot(motion.Muzzle - bounce.position, obj.transform.up) > .3f, "Muzzle below ring");
            var ring = bounce.Find("Core/Ring");
            var bind = ring.localRotation;
            var bones = bounce.GetComponentsInChildren<Transform>()
                .Where(t => t.name.StartsWith("Leg") || t.name.StartsWith("Foot")).ToArray();
            Check(bones.Length == 4, "Expected two legs and feet");
            var rest = bones.Select(t => new Pose(t.localPosition, t.localRotation)).ToArray();
            float previous = 1;
            for (int i = 0; i <= 40; i++)
            {
                float phase = i / 40f;
                motion.Sample(s.attack, s.attack.length * phase, .025f, Vector3.right, Vector3.forward);
                var scale = ring.localScale;
                Check((bounce.localScale - Vector3.one).sqrMagnitude < .00001f &&
                    (ring.parent.localScale - Vector3.one).sqrMagnitude < .00001f, "Legs contracted");
                Check(Quaternion.Angle(bind, ring.localRotation) <= 12f, "Ring over-rotation");
                if (Mathf.Abs(phase - s.impactTime) < .013f)
                    Check(scale.x < .72f && Quaternion.Angle(bind, ring.localRotation) > 9f, "Missing ring windup");
                Check(Mathf.Abs(scale.x - scale.y) + Mathf.Abs(scale.x - scale.z) < .0001f, "Anisotropic contraction");
                if (phase <= s.impactTime) Check(scale.x <= previous + .0001f, "Early rebound");
                previous = scale.x;
                for (int k = 0; k < bones.Length; k++)
                    Check((bones[k].localPosition - rest[k].position).sqrMagnitude < .000001f &&
                        Quaternion.Angle(bones[k].localRotation, rest[k].rotation) < .1f &&
                        (bones[k].localScale - Vector3.one).sqrMagnitude < .00001f, "Leg moved on " + bones[k].name);
            }
            Check(Mathf.Abs(previous - 1) < .0001f, "Scale not restored");
        }
        finally { Object.DestroyImmediate(obj); }
    }

    static void CheckTimeline(SpawnRules rules, bool trial, int stage)
    {
        var run = new RunDirector(rules, trial, stage);
        var spec = GameDataCatalog.Current.Adventure[stage];
        int count = 0;
        for (int t = 1; t <= spec.Seconds * 1.25f + 5; t++)
        {
            run.Tick(1, 0, out _, out int elites, out bool boss);
            Check(boss == (t == spec.Seconds * 1.25f), "time fallback " + stage);
            if (elites > 0)
            {
                Check(elites == 1 && count < spec.Elites.Length && run.Progress * 100 >= spec.Elites[count], "elite threshold");
                count++;
            }
        }
        Check(count == spec.Elites.Length, "missed elite");
    }
}
