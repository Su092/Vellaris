using System;
using System.Collections;
using System.IO;
using System.Reflection;
using S.Battle;
using S.Core;
using S.Core.Balance;
using S.World;
using S.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Unity -batchmode -executeMethod QingciMotionCheck.Run (without -quit).
public static class QingciMotionCheck
{
    const string Key = "QingciMotionCheck";
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    static IEnumerator test;
    static double deadline;
    static T Read<T>(object o, string name) => (T)o.GetType().GetField(name, Private).GetValue(o);
    static void Write(object o, string name, object value) => o.GetType().GetField(name, Private).SetValue(o, value);

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Run in batch mode.");
        S.EditorTools.Balance.BalanceCatalogBuilder.CheckCurrent();
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-qcMap");
        string scene = index < 0 ? "WalkTest" : index + 1 < args.Length &&
            args[index + 1].StartsWith("Map") ? args[index + 1] : "Map01";
        EditorSceneManager.OpenScene("Assets/_Game/Res/Scene/Arena/Arena_Scene_" + scene + ".unity");
        CheckRoster(Object.FindAnyObjectByType<BattlePlayerView>());
        SessionState.SetBool(Key, true);
        // Let editor startup callbacks (including search indexing) finish before domain reload.
        EditorApplication.delayCall += () => EditorApplication.EnterPlaymode();
    }

    // Generic clips can change joint offsets even when an idle silhouette looks fine.
    // Check the actual weighted mesh as well as the bind lengths on every other rig.
    static void CheckRoster(BattlePlayerView view)
    {
        var roster = PlayerRoster.Load();
        var run = Read<AnimationClip>(view, "run");
        foreach (var character in roster.Characters)
        {
            if (character == roster.Default) continue;
            var instance = Object.Instantiate(character.model);
            var baked = new Mesh();
            try
            {
                var skin = instance.GetComponentInChildren<SkinnedMeshRenderer>();
                var bones = skin.bones;
                var rest = character.model.GetComponentInChildren<SkinnedMeshRenderer>().bones;
                var vertices = skin.sharedMesh.vertices;
                var triangles = skin.sharedMesh.triangles;
                var rig = new QingciRetarget(instance.transform, roster.Default.model);
                var hand = rig.Source.Find("Rig/Root/Bounce/Hips/Chest/Arm.R/Hand.R");
                var pose = new QingciElasticMotion(rig.Source, hand, null,
                    new ElasticMotionSettings { terrainFollow = 0f });
                var bounce = instance.transform.Find("Rig/Root/Bounce");
                var sourceBounce = rig.Source.Find("Rig/Root/Bounce");
                var foot = bounce.Find("Hips/Leg.L/Foot.L");
                float min = float.PositiveInfinity, max = float.NegativeInfinity, worst = 0f;
                var meshToBody = instance.transform.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                float lowest = float.PositiveInfinity, highest = float.NegativeInfinity;
                var excursion = new float[bones.Length];
                var directions = new[] { Vector3.back, Vector3.left + Vector3.forward, Vector3.left,
                    Vector3.left + Vector3.back, Vector3.right + Vector3.back, Vector3.right + Vector3.forward };
                for (int i = 0; i < 90 + 27 * directions.Length; i++)
                {
                    pose.Restore();
                    var clip = i < 18 ? view.Idle : run;
                    clip.SampleAnimation(rig.Source.gameObject, Mathf.Repeat(i / 24f, clip.length));
                    var dir = i < 18 ? Vector3.zero : i < 54 ? Vector3.forward : i < 90 ? Vector3.right :
                        directions[(i - 90) / 27].normalized;
                    bool jumping = i >= 65 && i <= 76;
                    var velocity = dir * PlayerDef.WalkSpeed;
                    if (jumping) velocity.y = 5f - (i - 65);
                    pose.Apply(1f / 24f, velocity, !jumping, i == 82, true,
                        Quaternion.Euler(45f * Mathf.Sin(i * .1f), 0, 0), i < 45 ? 0f : 1f);
                    rig.Apply(1f / 24f);
                    Check(bounce.localScale == sourceBounce.localScale, character.id + " missing elasticity");
                    for (int j = 0; j < bones.Length; j++)
                    {
                        if (bones[j] == bounce) continue;
                        excursion[j] = Mathf.Max(excursion[j], Quaternion.Angle(bones[j].localRotation, rest[j].localRotation));
                        Check(bones[j].localPosition == rest[j].localPosition, character.id + " joint " + bones[j].name);
                        Check(bones[j].localScale == rest[j].localScale, character.id + " scale " + bones[j].name);
                    }
                    if (i >= 26 && i < 54)
                    {
                        float z = instance.transform.InverseTransformPoint(foot.position).z;
                        min = Mathf.Min(min, z);
                        max = Mathf.Max(max, z);
                    }

                    skin.BakeMesh(baked);
                    var points = baked.vertices;
                    // Allow the first contact frame to finish untucking both legs.
                    if (!jumping && i != 77)
                    {
                        float sole = float.PositiveInfinity;
                        foreach (var point in points)
                            sole = Mathf.Min(sole, meshToBody.MultiplyPoint3x4(point).y);
                        lowest = Mathf.Min(lowest, sole);
                        highest = Mathf.Max(highest, sole);
                    }
                    for (int j = 0; j < triangles.Length; j++)
                    {
                        int a = triangles[j], b = triangles[j % 3 == 2 ? j - 2 : j + 1];
                        float lengthSq = (vertices[a] - vertices[b]).sqrMagnitude;
                        if (lengthSq < .002f * .002f) continue;
                        float ratio = (points[a] - points[b]).sqrMagnitude / lengthSq;
                        worst = Mathf.Max(worst, ratio);
                    }
                }
                // Freeze the reference pose after a compression impulse. The visible
                // ornaments must keep moving briefly, then return to the same pose.
                pose.Restore();
                view.Idle.SampleAnimation(rig.Source.gameObject, 0f);
                rig.Apply(0f, true);
                rig.Apply(0f);
                var idle = Array.ConvertAll(bones, bone => bone.localRotation);
                var scale = sourceBounce.localScale;
                sourceBounce.localScale = Vector3.Scale(scale, new Vector3(1.1f, .82f, 1.1f));
                for (int frame = 0; frame < 4; ++frame) rig.Apply(1f / 60f);
                sourceBounce.localScale = scale;
                rig.Apply(1f / 60f);
                var released = Array.ConvertAll(bones, bone => bone.localRotation);
                for (int frame = 0; frame < 60; ++frame) rig.Apply(1f / 60f);
                for (int j = 0; j < bones.Length; ++j)
                {
                    var name = bones[j].name;
                    if (name == "Hat" || name == "Helmet" || name.StartsWith("Horn.") || name.StartsWith("Plume."))
                    {
                        float minAngle = name == "Helmet" ? 2f : name.StartsWith("Plume.") ? 8f : 5f;
                        float maxAngle = name == "Helmet" ? 4.1f : name == "Hat" ? 9.1f :
                            name.StartsWith("Plume.") ? 17.1f : 12.1f;
                        Debug.Log($"ROSTER SWAY {character.id} {name} peak={excursion[j]:F2} deg");
                        Check(Quaternion.Angle(idle[j], released[j]) > .5f, character.id + " missing rebound " + name);
                        Check(Quaternion.Angle(idle[j], bones[j].localRotation) < .15f, character.id + " did not settle " + name);
                        Check(excursion[j] > minAngle && excursion[j] <= maxAngle, character.id + " sway " + name);
                    }
                }
                Debug.Log($"ROSTER MOTION {character.id} stride={max - min:F3} sole={lowest:F4}..{highest:F4} peakEdgeRatio={Mathf.Sqrt(worst):F2}");
                Check(lowest > -.012f && highest < .025f, character.id + " sole contact");
                Check(max - min > .085f, character.id + " lost its stride");
                Check(worst < 3f * 3f, character.id + " excessive skin stretch");
            }
            finally
            {
                Object.DestroyImmediate(baked);
                Object.DestroyImmediate(instance);
            }
        }
    }

    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Tick;

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false) || !Application.isPlaying) return;
        try
        {
            if (test == null)
            {
                deadline = EditorApplication.timeSinceStartup + 360;
                test = RunScenes();
            }
            Check(EditorApplication.timeSinceStartup < deadline, "Timeout");
            if (test.MoveNext()) return;
            Debug.Log("QINGCI MOTION PASS");
            SessionState.SetBool(Key, false);
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            SessionState.SetBool(Key, false);
            EditorApplication.Exit(1);
        }
    }

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    static IEnumerator RunScenes()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-qcCompare") >= 0)
        {
            var original = GameDataCatalog.Current;
            try
            {
                foreach (var variant in new[] { ("A", "4.35", "0.55"), ("B", "5.5", "0.65"), ("C", "6", "0.8") })
                {
                    EditorSceneManager.LoadSceneInPlayMode("Assets/_Game/Res/Scene/Arena/Arena_Scene_WalkTest.unity",
                        new LoadSceneParameters(LoadSceneMode.Single));
                    yield return null;
                    GameDataCatalog.UseDatabase(SprintVariant(variant.Item2, variant.Item3));
                    Debug.Log($"QINGCI COMPARE {variant.Item1} speed={PlayerDef.SprintSpeed} time={PlayerDef.SprintTime}");
                    var run = Exercise();
                    while (run.MoveNext()) yield return null;
                }
            }
            finally { GameDataCatalog.UseDatabase(original); }
            yield break;
        }
        var args = Environment.GetCommandLineArgs();
        bool all = Array.IndexOf(args, "-qcAll") >= 0;
        bool checkRoster = Array.IndexOf(args, "-qcRoster") >= 0;
        var roster = PlayerRoster.Load();
        string firstScene = SceneManager.GetActiveScene().path;
        for (int map = 0; map <= (all ? 4 : 0); ++map)
        {
            string path = map == 0 ? firstScene : $"Assets/_Game/Res/Scene/Arena/Arena_Scene_Map{map:D2}.unity";
            for (int i = 0; i < (checkRoster ? roster.Characters.Length : 1); i++)
            {
                var character = roster.Characters[i];
                if (checkRoster) roster.Select(character);
                if (map > 0 || i > 0)
                {
                    EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
                    yield return null;
                }
                deadline = EditorApplication.timeSinceStartup + 150;
                var exercise = Exercise();
                while (exercise.MoveNext()) yield return null;
                Debug.Log($"QINGCI SCENE PASS {SceneManager.GetActiveScene().name} {character.id}");
            }
        }
    }

    // Compare in memory only. Keep the checked-in TSV and build catalog untouched.
    static BalanceDatabase SprintVariant(string speed, string duration)
    {
        var tables = TsvBundle.Read(file =>
        {
            string text = File.ReadAllText(Path.Combine(GameDataCatalog.DefaultBalanceDirectory, file));
            if (file != "Player.tsv") return text;
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int first = TsvTable.Parse(file, text)[0].LineNumber - 1;
            var header = lines[0].TrimEnd().Split('\t');
            var row = lines[first].TrimEnd().Split('\t');
            row[Array.IndexOf(header, "sprintSpeed")] = speed;
            row[Array.IndexOf(header, "sprintTime")] = duration;
            lines[first] = string.Join("\t", row);
            return string.Join("\n", lines);
        });
        return BalanceDatabase.FromBundle(tables);
    }

    static IEnumerator Exercise()
    {
        bool inspect = Array.IndexOf(Environment.GetCommandLineArgs(), "-qcPose") >= 0;
        bool sequence = Array.IndexOf(Environment.GetCommandLineArgs(), "-qcSequence") >= 0;
        Time.captureDeltaTime = 1f / 60f;
        yield return null;
        var view = Object.FindAnyObjectByType<BattlePlayerView>();
        Check(view.Character == view.Roster.Selected, "Roster selection");
        var game = view.GetComponent<BattleSession>();
        var walk = view.GetComponent<LandscapeWalkTest>();
        var motor = view.GetComponent<CharacterController>();
        var model = Read<Transform>(view, "bodyRoot");
        var bounce = model.Find("Rig/Root/Bounce");
        var foot = bounce.Find("Hips/Leg.L/Foot.L");
        var locomotion = Read<QingciLocomotion>(view, "locomotion");
        var retarget = locomotion.Retarget;
        var motion = retarget?.Source.Find("Rig/Root/Bounce") ?? bounce;
        var chest = motion.Find("Hips/Chest");
        var hand = chest.Find("Arm.R/Hand.R");
        var freeArm = chest.Find("Arm.L");
        var prop = Read<Transform>(view, "weaponMount");
        var authoredAnchor = Read<Vector3>(view, "rightHandGrip");
        float weaponDrop = Read<float>(view, "thirdPersonWeaponDrop");
        var settings = Read<object>(view, "elasticMotion");
        float expectedDepth = (float)settings.GetType().GetField("palmDepth").GetValue(settings);
        var ball = view.transform.Find("Qingci roll squash/Qingci curled up").GetComponent<MeshRenderer>();
        var held = prop.GetComponentsInChildren<Renderer>(true);
        int curled = 0;
        int rollFrames = Mathf.RoundToInt(PlayerDef.SprintTime * 60f);
        float distance = 0f, measuredSpinDistance = 0f;
        float radius = Read<float>(Read<object>(view, "roll"), "radius");
        float spinFactor = (float)settings.GetType().GetField("rollSpin").GetValue(settings);
        int flightStart = 420 + rollFrames + 14;
        Vector3 inset = (Vector3)settings.GetType().GetField("palmInset").GetValue(settings);
        float highestGap = 0f, spinDegrees = 0f, maxSpeed = 0f;
        Quaternion lastSpin = Quaternion.identity;
        bool visibleBall = false;
        float maxGripError = 0, maxSwing = 0;
        float maxMuzzle = 0, maxFirst = 0;
        var horn = chest.Find("Head/Horn.L/Horn.Bend.L");
        var rig = locomotion.Elastic;
        var original = Read<Mesh>(view, "firstPersonHands");
        var skin = Read<SkinnedMeshRenderer>(view, "skin");
        var hands = Read<SkinnedMeshRenderer>(view, "handsSkin");
        bool HandsVisible() => hands.enabled && hands.sharedMesh == original && !hands.forceRenderingOff &&
            (skin == hands || !skin.enabled);
        Check(game.Playing && model.parent == view.transform && skin.sharedMesh == Read<Mesh>(view, "fullBody")
            && game.eyes.transform.localPosition.z < -1f, "Expected third person at battle start");
        // Run the real controller and late pose deterministically without OS keyboard input.
        view.enabled = walk.enabled = game.enabled = false;
        // Existing spawns keep chasing the player even while the wave driver is disabled.
        // Remove only these play-mode instances so the distance check has a reproducible lane.
        foreach (var enemy in Object.FindObjectsByType<BattleEnemy>())
            enemy.gameObject.SetActive(false);
        var step = (Action<Vector2,float,bool,bool>)Delegate.CreateDelegate(typeof(Action<Vector2,float,bool,bool>), walk,
            typeof(LandscapeWalkTest).GetMethod("Walk", Private));
        var update = (Action)Delegate.CreateDelegate(typeof(Action), view, typeof(BattlePlayerView).GetMethod("LateUpdate", Private));
        var restore = (Action)Delegate.CreateDelegate(typeof(Action), rig, rig.GetType().GetMethod("Restore"));
        float runLow = 1f, runHigh = 1f, rebound = 1f;
        float maxLean = 0, maxHorn = 0, minScale = 1, maxScale = 1, maxHand = 0, minHit = 1;
        bool leftGround = false, landed = false;
        Vector2[] dirs = {Vector2.up, Vector2.down, Vector2.left, Vector2.right,
            new(-1,1), new(1,1), new(-1,-1), new(1,-1)};
        float[] ranges = new float[8];
        float lo = 1f, hi = -1f;
        var terrain = Read<MeshCollider>(walk, "terrain");
        var otherFoot = bounce.Find("Hips/Leg.R/Foot.R");
        var feet = new[] { foot, otherFoot };
        var previousFoot = new Vector3[2];
        float totalSlip = 0f, maxFloorGap = 0f;
        int samples = 0;
        GameObject wall = null;
        // Keep the post-roll test sequence aligned when sprint duration changes.
        for (int frame = 0; frame < flightStart + 217; ++frame)
        {
            int i = frame < flightStart ? frame : frame - flightStart + 482;
            bool firstRoll = frame >= 420 && frame < 420 + rollFrames;
            float progress = (frame - 420) / (60f * PlayerDef.SprintTime);
            int index = (i - 45) / 45;
            bool cycling = i >= 45 && i < 405;
            var dir = cycling ? dirs[index].normalized : firstRoll ? Vector2.up : Vector2.zero;
            if (i >= 225 && i <= 405)
                Write(walk, "pitch", 5f + 33f * Mathf.Sin((i - 225) * Mathf.PI / 90f));
            if (i >= 650 && i <= 652) dir = Vector2.zero;
            else if (i >= 642 && i < 642 + rollFrames) dir = i < 662 ? Vector2.left : Vector2.right;
            if (i == 644) Write(view, "thirdPerson", true);
            if (i == 655) game.Pause();
            if (i == 659) game.Resume();
            if (i == 660) Write(view, "thirdPerson", false);
            if (i == 559)
            {
                // The disabled session no longer ticks hit grace from ambient enemy hits.
                float hp = game.Hp;
                Debug.Log($"QINGCI HIT hp={hp} grace={Read<float>(game, "grace")}");
                Write(game, "grace", 0f);
                game.DamagePlayer(5f, view.transform.right);
                Check(game.Hp < hp && Read<bool>(view, "hitPending"), "Damage did not reach pose");
            }
            if (i == 589) game.Pause();
            if (i == 593) game.Resume();
            if (i >= 579 && i < 604) view.transform.Rotate(0, 4, 0);
            if (i == 614) Write(view, "thirdPerson", false);
            if (i == 690)
            {
                Write(game, "grace", 0f);
                game.DamagePlayer(1f, -view.transform.right);
            }
            if (i == 40 && Array.IndexOf(Environment.GetCommandLineArgs(), "-qcProfile") >= 0)
            {
                Profile(update, settings, false);
                Profile(update, settings, true);
                Check(Read<bool>(rig, "applied"), "Pose did not resume");
            }
            if (i == 434)
            {
                var replacement = Read<BattleHeldWeapon>(view, "defaultWeapon");
                typeof(BattlePlayerView).GetMethod("EquipWeapon", Private).Invoke(view, new object[] { replacement });
                held = Read<BattleHeldWeapon>(view, "weapon").GetComponentsInChildren<Renderer>(true);
                foreach (var part in held) Check(part.forceRenderingOff, "Rebound prop visible inside roll");
            }
            if (i == 429)
            {
                // Exercise the camera-independent side clearance with a temporary parallel wall.
                wall = new GameObject("Motion test side wall");
                wall.transform.SetPositionAndRotation(view.transform.position - view.transform.right *
                    (motor.radius + .06f), view.transform.rotation);
                wall.AddComponent<BoxCollider>().size = new Vector3(.1f, 3f, 4f);
                Physics.SyncTransforms();
            }
            if (i == 431) Object.Destroy(wall);
            if (game.Playing) step(dir, 1f/60f, i == 420 || (i == 425 && PlayerDef.SprintCooldown > .1f) || i == 642, i == 482);
            float travel = Vector3.ProjectOnPlane(motor.velocity, Vector3.up).magnitude / 60f;
            if (firstRoll)
            {
                distance += travel;
                if (travel < PlayerDef.SprintSpeed / 60f * .9f)
                    Debug.Log($"QINGCI CONTACT frame={i} pos={view.transform.position} travel={travel:F3} flags={motor.collisionFlags}");
            }
            if (i == 651) Check(travel < .003f, "Sprint continued after release");
            if (i == 654) Check(travel > PlayerDef.WalkSpeed / 60f, "Sprint did not resume");
            if (i == 425 && PlayerDef.SprintCooldown > .1f)
                Check(Read<float>(walk, "sprintLeft") <= Mathf.Max(0, PlayerDef.SprintTime - .09f), "Cooldown ignored");
            Vector3 before = view.transform.position;
            Vector3 beforeScale = bounce.localScale;
            update();
            if (i == 562)
                Check(Vector3.Dot(bounce.Find("Hips/Chest").up, view.transform.right) > .1f,
                    "Hit from left did not lean right");
            if (i == 693)
                Check(model.localPosition.x < Read<Vector3>(view, "handsOffset").x + view.Roster.Qingci.handViewOffset.x - .025f,
                    "Hit from right did not move first-person hands left");
            if (i == 40 || i == 635)
            {
                var carry = Read<Quaternion>(view, "armRotation");
                Check(Quaternion.Angle(Quaternion.identity, carry) > .1f, "Missing idle swing at " + i);
                view.PlayShot(false);
            }
            if (i == 44 || i == 639)
                Check(Quaternion.Angle(Quaternion.identity, Read<Quaternion>(view, "armRotation")) < .01f,
                    "Idle swing during attack at " + i);
            var distanceToPort = Vector3.Distance(game.MuzzlePosition, Read<BattleHeldWeapon>(view, "weapon").Muzzle.position);
            if (model.parent == view.transform) maxMuzzle = Mathf.Max(maxMuzzle, distanceToPort);
            else maxFirst = Mathf.Max(maxFirst, distanceToPort);
            int stamp = Time.frameCount;
            do { yield return null; } while (stamp == Time.frameCount);
            if (!game.Playing) Check(bounce.localScale == beforeScale, "Pause changed body shape");
            Check(view.transform.position == before, "Pose moved the controller");
            if (i == 643) Check(!ball.enabled && HandsVisible(), "First person should not draw a shell");
            if (i == 657) Check(ball.enabled && skin.forceRenderingOff, "Paused roll lost during switch");
            if (i == 642 + rollFrames + 5) Check(!ball.enabled && !skin.forceRenderingOff && HandsVisible(), "Roll leaked to hands");
            if (i >= 35 && i < 614)
            {
                Check(skin.enabled && (skin == hands || !hands.enabled) && skin.sharedMesh == Read<Mesh>(view, "fullBody"),
                    "Third person model missing or duplicate hands");
                Check(model.parent == view.transform && Read<bool>(rig,"applied"), "Third person pose inactive at " + i);
                Check(float.IsFinite(foot.position.y), "Invalid foot");
                Vector3 palmAnchor = prop.position + prop.up * weaponDrop - prop.rotation * view.Character.points.gripOffset;
                Vector3 offset = Quaternion.Inverse(hand.rotation) *
                    (palmAnchor - hand.position - prop.rotation * (inset * model.localScale.x));
                if (i < 420 || i > 494)
                    maxGripError = Mathf.Max(maxGripError, retarget == null
                        ? Vector3.Distance(offset, authoredAnchor * (model.localScale.x * expectedDepth))
                        : Vector3.Distance(palmAnchor, retarget.Palm));
                if (ball.enabled)
                {
                    var scale = ball.transform.parent;
                    if (i == 430) Check(scale.localScale.x <= motor.radius, "Shell clipped test wall");
                    float gap = Mathf.Abs(scale.localPosition.y - scale.localScale.y - Read<Vector3>(view,"feetLocal").y);
                    highestGap = Mathf.Max(highestGap, gap);
                    if (visibleBall)
                    {
                        measuredSpinDistance += travel;
                        spinDegrees += Quaternion.Angle(lastSpin, ball.transform.rotation);
                    }
                    lastSpin = ball.transform.rotation;
                    maxSpeed = Mathf.Max(maxSpeed, Vector3.ProjectOnPlane(motor.velocity, Vector3.up).magnitude);
                }
                visibleBall = ball.enabled;
                if (firstRoll && progress >= .18f && progress <= .82f)
                {
                    Check(ball.enabled && skin.forceRenderingOff, "Shell missing");
                    foreach (var part in held) Check(part.forceRenderingOff, "Prop visible inside ball");
                    ++curled;
                }
                if (frame == 420 + rollFrames + 2)
                {
                    Check(!ball.enabled && !skin.forceRenderingOff, "Uncurl failed");
                    foreach (var part in held) Check(!part.forceRenderingOff, "Prop not restored");
                }
                if (i >= 410 && i <= 497 && inspect)
                {
                    Capture(game.eyes,model,i,false,3);
                    Capture(game.eyes,model,i,false,4);
                }
                if (cycling)
                {
                    for (int f = 0; f < feet.Length; ++f)
                    {
                        var pos = feet[f].position;
                        if (terrain && terrain.Raycast(new Ray(pos + Vector3.up * .3f, Vector3.down), out var floor, .65f))
                        {
                            float gap = pos.y - floor.point.y;
                            maxFloorGap = Mathf.Max(maxFloorGap, Mathf.Abs(gap));
                            if (gap < .09f && (i - 45) % 45 >= 7)
                            {
                                totalSlip += Vector3.ProjectOnPlane(pos - previousFoot[f], Vector3.up).magnitude;
                                samples++;
                            }
                        }
                        previousFoot[f] = pos;
                    }
                    if ((i-45)%45 == 0) {lo=1f; hi=-1f;}
                    if ((i-45)%45 >= 7)
                    {
                        var p = model.InverseTransformPoint(foot.position);
                        float along = (p.x+.24f)*dir.x + p.z*dir.y;
                        lo = Mathf.Min(lo,along);
                        hi = Mathf.Max(hi,along);
                        ranges[index] = hi-lo;
                    }
                }
                if (i >= 482 && !motor.isGrounded) leftGround = true;
                if (leftGround && motor.isGrounded) landed = true;
                if (i == 40 || i == 57 || i == 155 || i == 184 || i == 432 || i == 485 || i == 494 || i == 526 || i == 562)
                    Capture(game.eyes,model,i,false);
                if (sequence && i % 3 == 0 && (i >= 120 && i < 225 || i >= 390 && i < 579))
                    Capture(game.eyes,model,i,true);
                if (inspect && (i == 40 || i == 57 || i == 155 || i == 205 || i == 270 || i == 360 ||
                    i == 432 || i == 485 || i == 526 || i == 598))
                {
                    if (i != 432) Capture(game.eyes,model,i,false,5);
                    for (int angle = 0; angle < 3; ++angle) Capture(game.eyes, model, i, false, angle);
                }
                var grip = hand.localPosition;
                var shoulder = hand.parent.localPosition;
                Quaternion relaxed = freeArm.localRotation;
                Quaternion tilt = chest.localRotation, sway = horn.localRotation;
                var bodyScale = bounce.localScale;
                float squash = bodyScale.y;
                Check(squash >= .749f && squash <= 1.191f, "Body height out of bounds");
                // Sample a settled forward stride before the first reversal.
                if (i >= 65 && i < 90)
                {
                    runLow = Mathf.Min(runLow, squash);
                    runHigh = Mathf.Max(runHigh, squash);
                }
                // Leave most frames untouched so the next LateUpdate must remove the prior offsets.
                if (i < 482 && i % 8 != 0 || i >= 579) continue;
                restore();
                maxSwing = Mathf.Max(maxSwing,Quaternion.Angle(relaxed, freeArm.localRotation));
                var sampled = motion.localScale;
                float ratio = squash / sampled.y;
                float volume = (bodyScale.x / sampled.x) * ratio * (bodyScale.z / sampled.z);
                Check(Mathf.Abs(volume - 1f) < .001f, "Body deformation changed volume");
                maxHand = Mathf.Max(maxHand,Vector3.Distance(grip,hand.localPosition),
                    Vector3.Distance(shoulder,hand.parent.localPosition));
                maxLean = Mathf.Max(maxLean,Quaternion.Angle(tilt,chest.localRotation));
                maxHorn = Mathf.Max(maxHorn,Quaternion.Angle(sway,horn.localRotation));
                if (i >= 482 && i < 559)
                {
                    maxScale = Mathf.Max(maxScale, ratio);
                    if (landed)
                    {
                        minScale = Mathf.Min(minScale, ratio);
                        if (minScale < .94f) rebound = Mathf.Max(rebound, ratio);
                    }
                }
                if (i >= 559 && i < 579) minHit = Mathf.Min(minHit,ratio);
            }
        }
        Debug.Log($"GRIP {view.Character.id} thirdMax={maxMuzzle:F6}, firstMax={maxFirst:F6}");
        Check(maxMuzzle < .0001f && maxFirst < .0001f, "Shot origin drifted from the animated weapon port");
        Debug.Log($"BODY MOTION {view.Character.id} run={runLow:F3}..{runHigh:F3} rebound={rebound:F3}");
        Debug.Log($"QINGCI FEET samples={samples} lowFootTravel={totalSlip / Mathf.Max(1, samples):F4} maxJointGap={maxFloorGap:F4}");
        Debug.Log($"QINGCI RESULTS lean={maxLean:F1} horn={maxHorn:F1} jointTranslation={maxHand:F6} palmError={maxGripError:F6} freeArm={maxSwing:F1} jump={maxScale:F3} landing={minScale:F3} hit={minHit:F3} strides={string.Join(",", ranges)}");
        Check(HandsVisible() && model.parent == game.eyes.transform && !Read<bool>(rig,"applied"), "Hands not restored");
        Debug.Log($"QINGCI ROLL gap={highestGap:F6} spin={spinDegrees:F1} peakSpeed={maxSpeed:F3}");
        float expectedSpin = measuredSpinDistance * Mathf.Rad2Deg * spinFactor / radius;
        Debug.Log($"QINGCI DISTANCE measured={distance:F3} expected={PlayerDef.SprintTime * PlayerDef.SprintSpeed:F3} radius={radius:F3}");
        Check(highestGap < .0001f && expectedSpin > 0 && Mathf.Abs(spinDegrees - expectedSpin) < expectedSpin * .12f,
            "Ground contact or roll rotation");
        Check(maxSpeed >= PlayerDef.SprintSpeed * .96f &&
            Mathf.Abs(distance - PlayerDef.SprintTime * PlayerDef.SprintSpeed) < .12f, "Sprint speed or distance");
        Check(curled >= rollFrames * .58f && !ball.enabled, "Roll coverage");
        Check(maxGripError < .0001f && maxSwing > 8f, "Palm drift or missing arm motion");
        var fp = hand.TransformPoint(authoredAnchor) + game.eyes.transform.TransformVector(Read<Vector3>(view, "firstPersonWeaponOffset"));
        // The first-person framing offset is applied to the model after the mount is sampled.
        fp += game.eyes.transform.TransformVector(view.Roster.Qingci.points.gripOffset - view.Roster.Qingci.handViewOffset);
        var sight = view.Character.points.sightPoint;
        if (sight.y > 0f)
            Check(Mathf.Abs(view.transform.InverseTransformPoint(game.eyes.transform.position).y -
                Read<Vector3>(view, "feetLocal").y - sight.y) < .0001f, "First person sight height");
        if (retarget != null) Check(bounce.localScale == Vector3.one, "Body squash leaked to hands");
        Check(Vector3.Distance(prop.position, fp) < .0001f, "First person offset changed");
        Check(maxHand < .0001f && maxLean > 3f && maxHorn > 1f, "Pose bounds");
        Check(runHigh - runLow > .08f, "Missing stride elasticity");
        Check(leftGround && landed && maxScale > 1.14f && minScale < .80f && rebound > 1.03f &&
            minHit < .92f, "Jump/land/rebound/hit");
        foreach (float span in ranges) Check(span > .055f, "Stride missing");

        // Start just inside the play area and sprint directly out. Test only in play mode.
        var area = terrain.GetComponent<LandscapePlayArea>();
        float edgeInset = motor.radius + motor.skinWidth;
        Vector2 edge = area.ClampPosition(area.Centre + Vector2.up * area.Radius, edgeInset + .18f);
        var origin = new Vector3(edge.x, 150f, edge.y);
        Check(terrain.Raycast(new Ray(origin, Vector3.down), out var ground, 300f), "Missing boundary terrain");
        motor.enabled = false;
        view.transform.SetPositionAndRotation(ground.point + Vector3.up * .03f, Quaternion.identity);
        motor.enabled = true;
        Physics.SyncTransforms();
        // Wait out the previous sprint before testing with roll rendering off.
        settings.GetType().GetField("rollEnabled").SetValue(settings, false);
        for (int i = 0; i < Mathf.CeilToInt(PlayerDef.SprintCooldown * 60f) + 1; ++i)
            step(Vector2.zero, 1f / 60f, false, false);
        for (int i = 0; i < 12; ++i)
        {
            step(Vector2.up, 1f / 60f, i == 0, false);
            update();
            var pos = view.transform.position;
            Check(area.Contains(new Vector2(pos.x, pos.z), edgeInset - .0001f),
                "Sprint escaped play area");
            Check(!ball.enabled && !skin.forceRenderingOff, "Roll toggle did not restore hands");
        }
        Debug.Log("QINGCI BOUNDARY PASS");
    }

    static void Profile(Action update, object settings, bool active)
    {
        settings.GetType().GetField("enabled").SetValue(settings, active);
        for (int i = 0; i < 12; ++i) update();
        const int count = 120;
        var timer = new System.Diagnostics.Stopwatch();
        long before = GC.GetAllocatedBytesForCurrentThread();
        timer.Start();
        for (int i = 0; i < count; ++i) update();
        timer.Stop();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Debug.Log($"QINGCI PROFILE enabled={active} view_us={timer.Elapsed.TotalMilliseconds * 1000 / count:F1} allocated={bytes / count} B/call");
    }

    static void Capture(Camera lens, Transform model, int frame, bool sequence, int angle = -1)
    {
        if (angle < 0 && !sequence && Array.IndexOf(Environment.GetCommandLineArgs(), "-qcCapture") < 0) return;
        var previous = RenderTexture.active;
        var target = RenderTexture.GetTemporary(720, 540, 24);
        var old = lens.targetTexture;
        var pixels = new Texture2D(720,540,TextureFormat.RGB24,false);
        Vector3 position = lens.transform.position;
        Quaternion rotation = lens.transform.rotation;
        try
        {
            if (angle == 5)
            {
                var palm = model.Find("Rig/Root/Bounce/Hips/Chest/Arm.R/Hand.R");
                var offset = (lens.transform.position-palm.position).normalized;
                lens.transform.position = palm.position + offset*.52f;
                lens.transform.LookAt(palm.position);
            }
            else if (angle == 3)
            {
                var center = model.parent.position + Vector3.up * .55f;
                lens.transform.position = center + model.parent.rotation * new Vector3(1.52f,.46f,.9f);
                lens.transform.LookAt(center);
            }
            else if (angle == 1 || angle == 2)
            {
                var center = model.parent.TransformPoint(new Vector3(.14f,.55f,.15f));
                var offset = angle == 1 ? new Vector3(1.36f,.15f,.26f) : new Vector3(.93f,.26f,-1.18f);
                lens.transform.position = center + model.rotation * offset;
                lens.transform.LookAt(center);
            }
            else if (angle < 0 && frame != 40)
            {
                var focus = model.parent.position + .64f * Vector3.up;
                lens.transform.position = focus + model.rotation * new Vector3(.52f,.32f,1.7f);
                lens.transform.LookAt(focus);
            }
            lens.targetTexture = target;
            lens.Render();
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0,0,720,540),0,0);
            string folder = "Logs/Qingci/" + SceneManager.GetActiveScene().name;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-qcRoster") >= 0)
                folder += "/" + lens.GetComponentInParent<BattlePlayerView>().Character.id;
            Directory.CreateDirectory(folder);
            if (angle >= 0) File.WriteAllBytes($"{folder}/Pose{frame:D3}_{angle}.png",pixels.EncodeToPNG());
            else if (sequence) File.WriteAllBytes($"{folder}/Step{frame:D3}.jpg", pixels.EncodeToJPG(90));
            else File.WriteAllBytes($"{folder}/Frame{frame:D3}.png",pixels.EncodeToPNG());
        }
        finally
        {
            lens.transform.SetPositionAndRotation(position, rotation);
            lens.targetTexture = old;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(pixels);
        }
    }
}
