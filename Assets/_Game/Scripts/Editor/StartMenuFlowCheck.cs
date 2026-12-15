using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using S.Battle;
using S.Core;
using S.Battle.UI;
using S.UI;
using S.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class StartMenuFlowCheck
{
    const string Pending = "StartMenuFlowCheck.Pending";
    const string Menu = "Assets/_Game/Res/Scene/Arena/Arena_Scene_StartMenu.unity";
    const string Room = "Assets/_Game/Res/Scene/StartRoom/StartRoom_Scene_Interior.unity";
    const string Arena = "Assets/_Game/Res/Scene/Arena/Arena_Scene_Map01.unity";
    static IEnumerator steps;
    static double deadline;
    static string waitingFor;

    public static void Run()
    {
        Check(Application.isBatchMode, "Run workspace/tools/test.ps1 -Suite StartMenu");
        var enabled = EditorBuildSettings.scenes.Where(scene => scene.enabled).ToArray();
        Check(enabled.Length >= 3 && enabled[0].path == Menu && enabled[1].path == Room && enabled[2].path == Arena, "Build scene order");
        EditorSceneManager.OpenScene(Menu);
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register() => EditorApplication.update += Tick;

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    static void Tick()
    {
        if (!SessionState.GetBool(Pending, false) || !Application.isPlaying) return;
        try
        {
            if (steps == null)
            {
                deadline = EditorApplication.timeSinceStartup + 90;
                steps = Exercise();
            }
            Check(EditorApplication.timeSinceStartup < deadline, "Timed out waiting for " + waitingFor);
            if (steps.MoveNext()) return;
            Debug.Log("START MENU FLOW PASS");
            SessionState.SetBool(Pending, false);
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            SessionState.SetBool(Pending, false);
            EditorApplication.Exit(1);
        }
    }

    static IEnumerator ExerciseOrb(CharacterController walker, int pass)
    {
        var orb = Object.FindFirstObjectByType<StartRoomCrystalOrb>();
        Check(orb && !orb.TryInteract(), "Orb activated at the entrance");
        var inner = orb.transform.Find("InnerOrbit");
        var outer = orb.transform.Find("OuterOrbit");
        var start = inner.localRotation;
        var target = inner.position + Vector3.back * .95f;
        while (Vector2.Distance(new Vector2(walker.transform.position.x, walker.transform.position.z),
                                new Vector2(target.x, target.z)) > .12f)
        {
            var step = target - walker.transform.position;
            step.y = 0;
            walker.Move(Vector3.ClampMagnitude(step, 3f * Time.deltaTime));
            yield return null;
        }
        float interactAt = Time.time + (pass == 0 ? .2f : 2.6f);
        while (Time.time < interactAt) yield return null;
        Check(Quaternion.Angle(inner.localRotation, start) > 5f, "Orb idle did not play");
        var innerBefore = inner.localRotation;
        var outerBefore = outer.localRotation;
        var positionBefore = outer.localPosition;
        var roomCamera = Camera.main;
        var eyePosition = roomCamera.transform.localPosition;
        var eyeRotation = roomCamera.transform.localRotation;
        var walkInput = walker.GetComponent<S.Player.LandscapeWalkTest>();
        Check(orb.TryInteract() && !orb.TryInteract(), "Orb interaction gate");
        Check(Quaternion.Angle(innerBefore, inner.localRotation) < .1f &&
              Quaternion.Angle(outerBefore, outer.localRotation) < .1f &&
              Vector3.Distance(positionBefore, outer.localPosition) < .0001f, "Orb jumped on interact");
        while (!orb.IsDocked) yield return null;
        var config = new SerializedObject(orb);
        foreach (var field in new[]{"inner", "outer"})
        {
            var ring = config.FindProperty(field);
            var pivot = (Transform)ring.FindPropertyRelative("pivot").objectReferenceValue;
            var angles = ring.FindPropertyRelative("dockAngles").vector3Value;
            Check(Quaternion.Angle(pivot.localRotation, Quaternion.Euler(angles)) < .1f &&
                  Vector3.Distance(pivot.localPosition, config.FindProperty("localCenter").vector3Value) < .0001f,
                  "Orb missed its docking pose");
        }
        var center = config.FindProperty("localCenter").vector3Value;
        var lift = config.FindProperty("dockedLift").floatValue;
        float period = config.FindProperty("dockedPeriod").floatValue;
        foreach (var ring in new[]{inner, outer})
        {
            var orientation = ring.localRotation;
            float maxLift = 0f;
            bool descended = false;
            float until = Time.time + period * 1.3f;
            while (Time.time < until)
            {
                var offset = ring.localPosition - center;
                Check(Mathf.Abs(offset.x) + Mathf.Abs(offset.z) < .0001f &&
                      offset.y >= -.0001f && offset.y <= lift + .0001f &&
                      Quaternion.Angle(ring.localRotation, orientation) < .1f, "Docked orbit left its bounds");
                maxLift = Mathf.Max(offset.y, maxLift);
                descended |= maxLift - offset.y > .4f * lift;
                yield return null;
            }
            Check(lift > 0f && descended, "Room orb must visibly hover after docking");
        }
        Check(orb.IsDocked && !orb.TryInteract(), "Docked orb accepted a second interaction");
        var page = Object.FindFirstObjectByType<OrbGrowthPage>();
        Check(page && !walkInput.enabled && Cursor.visible, "Growth page input");
        Button Option(string key) => page.GetComponentsInChildren<Button>().Single(b => b.name == key);
        Check(Option("Purse").interactable && !Option("Bell").interactable, "Magic item defaults");
        Option("配件屏蔽").onClick.Invoke();
        var part = Option("Part 0");
        part.onClick.Invoke();
        Check(part.GetComponentInChildren<Text>().text.Contains("已屏蔽"), "Block part");
        part.onClick.Invoke();
        Option("下一页").onClick.Invoke();
        Check(Option("Part 0").GetComponentInChildren<Text>().text == Parts.Name(Parts.Available[16]), "Part page");
        Option("魔法物品").onClick.Invoke();
        var orbPosition = roomCamera.WorldToViewportPoint(orb.transform.TransformPoint(center));
        Check(orbPosition.z > 0 && orbPosition.x > .1f && orbPosition.x < .4f, "Orb framing");
        Option("返回  Esc").onClick.Invoke();
        Check(!walkInput.enabled && !page.GetComponent<CanvasGroup>().interactable, "Returning camera owns input");
        while (!walkInput.enabled) yield return null;
        Check(!page.gameObject.activeSelf && walkInput.enabled &&
              Vector3.Distance(eyePosition, roomCamera.transform.localPosition) < .001f &&
              Quaternion.Angle(eyeRotation, roomCamera.transform.localRotation) < .1f, "Return to room");
        Check(orb.TryInteract() && page.gameObject.activeSelf, "Reopen growth page");
        orb.ClosePage();
        while (!walkInput.enabled) yield return null;
        // Return to the clear central aisle before continuing toward the portal.
        while (walker.transform.position.x < -.1f)
        {
            walker.Move(Vector3.right * (3f * Time.deltaTime));
            yield return null;
        }
    }

    static IEnumerator VerifyTrial(TrialLoadout preset, BattleSession battle, Shot shot)
    {
        Check(battle.Director.WaveSize == battle.waves.endCount && battle.Director.Cap == battle.waves.endCap &&
                Mathf.Approximately(battle.Director.Interval, battle.waves.endInterval), "Trial opens at final wave density");
            var gun = battle.Gun;
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        object Call(string method, params object[] args) => typeof(BattleSession).GetMethod(method, flags).Invoke(battle,args);
        var ground = (Vector3)Call("GroundBelow", battle.transform.position + battle.transform.forward * 5);
        BattleEnemy Spawn(Vector3 position)
        {
            var enemy = (BattleEnemy)Call("SpawnAt", battle.roster[0], false, position);
            typeof(BattleEnemy).GetField("speed", flags).SetValue(enemy,0f);
            typeof(BattleEnemy).GetProperty("Hp").SetValue(enemy,10000f);
            Physics.SyncTransforms();
            return enemy;
        }
        Shot[] Flying() => Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None)
            .Select(p => (Shot)typeof(BattleProjectile).GetField("shot", flags).GetValue(p)).ToArray();
        battle.enabled = false;
        switch (preset.Name)
        {
            case "扇面磁网":
                Check(shot.Kind == Part.Magnet && shot.Pellets == 3 && gun.ExtraShots.Single().Kind == Part.DewCore, preset.Name);
                break;
            case "燃烬花火":
                Check(shot.Kind == Part.GrenadeCore && shot.Burn > 0 && shot.Links.Single().Right.Kind == Part.DewCore && shot.Links.Single().Right.Burn > 0, preset.Name);
                break;
            case "孢潮回声":
                var wave = gun.ExtraShots.Single();
                Check(shot.Kind == Part.SeedCore && shot.Burst == 4 && shot.Pierce > 0 && shot.Plague > 0 &&
                    wave.Kind == Part.HornCore && wave.Plague > 0, preset.Name);
                var infected = Spawn(ground);
                Call("FireGroup",shot,(Vector3?)infected.Aim);
                var layers = typeof(BattleEnemy).GetField("plagueLayers",flags);
                float timeout = Time.time + 1.5f;
                while ((int)layers.GetValue(infected) < 5 && Time.time < timeout) yield return null;
                Check((int)layers.GetValue(infected) >= 5, "One volley stacks plague from seeds and wave");
                float afterVolley = infected.Hp;
                timeout = Time.time + 1.2f;
                while (infected.Hp == afterVolley && Time.time < timeout) yield return null;
                Check(infected.Hp < afterVolley, "Stacked plague deals lingering damage");
                break;
            case "冰棱合奏":
                gun.Tick(1f);
                Check(shot.Kind == Part.DewCore && shot.Burst == 4 && shot.Freeze > 0 &&
                    gun.TryFire(out var focus) && focus.Kind == Part.FocusCore && focus.Freeze > 0, preset.Name);
                break;
            case "四重星落":
                var relay = shot.Links.Single();
                Check(shot.Kind == Part.Gravity && shot.Burst == 1 && Mathf.Approximately(relay.KillChance,.8f) &&
                    relay.Right.Kind == Part.Gravity && relay.Right.Burst == 4 && relay.Right.Links.Length == 0, preset.Name);
                relay.KillChance = 1; // Exercise the successful outcome after verifying the configured probability.
                Vector3[] Wells() => Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None)
                    .Where(p => p.name == "引力场粒子").Select(p => p.transform.position).ToArray();
                var victim = Spawn(ground + battle.transform.right);
                float initialHp = victim.Hp;
                int killsBefore = battle.Kills;
                Call("FireGroup", shot, (Vector3?)ground);
                float until = Time.time + 2;
                while (victim.Hp == initialHp && Time.time < until) yield return null;
                var firstWell = Wells();
                Check(victim.Hp > 0 && victim.Hp < initialHp && firstWell.Length == 1 &&
                    Flying().All(s => s.Kind != Part.Gravity), "Impact and nonlethal pulse only create the primary well");
                typeof(BattleEnemy).GetProperty("Hp").SetValue(victim,1f);
                until = Time.time + 2;
                while (Wells().Length < 5 && Time.time < until) yield return null;
                var drops = Wells().Where(p => p != firstWell[0]).ToArray();
                Check(battle.Kills == killsBefore + 1 && drops.Length == 4, "Gravity kill releases four secondary wells");
                for (int i = 0; i < drops.Length; i++)
                    for (int j = 0; j < i; j++)
                        Check(Vector3.ProjectOnPlane(drops[i]-drops[j],Vector3.up).magnitude > 1f,
                            "Gravity burst impacts must be spatially separated");
                break;
            case "引火哨队":
                var dummy = Spawn(ground + battle.transform.forward * 3);
                Call("FireGroup",shot,(Vector3?)ground);
                float end = Time.time + 3;
                bool fan = false, burning = false;
                var burnEnd = typeof(BattleEnemy).GetField("burnEnd",flags);
                while (Time.time < end && !(fan && burning))
                {
                    fan |= Flying().Count(s => s.Kind == Part.DewCore && s.Burn > 0 && s.Lightning > 0 &&
                        s.Links.Any(l => l.Right.Kind == Part.SeedCore)) >= 3;
                    burning |= (float)burnEnd.GetValue(dummy) > Time.time;
                    yield return null;
                }
                Check(fan && burning,"Summoned allies fire modified spread volleys and ignite the target");
                break;
            case "雷光织梭":
                Check(shot.Kind == Part.ChargeLaser && shot.Lightning > 0 && shot.Links.Single().Right.Kind == Part.Magnet, preset.Name);
                var target = Spawn(ground);
                var neighbour = Spawn(ground + battle.transform.right * 2.5f);
                float health = neighbour.Hp;
                Call("FireGroup",shot,(Vector3?)target.Aim);
                float stop = Time.time + .9f;
                var polarities = new HashSet<bool>();
                while (Time.time < stop)
                {
                    foreach (var round in Flying())
                        if (round.Kind == Part.Magnet) polarities.Add(round.Positive);
                    yield return null;
                }
                Check(polarities.Count == 2 && neighbour.Hp < health && target.Hp < 10000f,
                    "Repeated laser pulses launch opposite magnetic rounds and arc to a nearby enemy");
                break;
            default: throw new InvalidOperationException("Missing trial check " + preset.Name);
        }
    }

    static IEnumerator Exercise()
    {
        for (int pass = 0; pass < 2; pass++)
        {
            var control = Object.FindFirstObjectByType<StartMenuPlay>();
            Check(control && SceneManager.GetActiveScene().buildIndex == 0, "Start scene missing");
            var button = control.GetComponent<Button>();
            var events = EventSystem.current;
            waitingFor = "menu input";
            while (!events || !events.currentInputModule)
            {
                yield return null;
                events = EventSystem.current;
            }
            yield return null;
            Check(!events.currentSelectedGameObject, "Opening the menu should leave all buttons unselected");
            Check(Cursor.visible && Cursor.lockState == CursorLockMode.None, "Menu cursor");
            float expectedNight = 0f;
            void SetDepartureTime()
            {
                var clock = Camera.main.GetComponent<StartMenuDayNightCycle>();
                clock.SetCycleTime(clock.Duration * (pass == 0 ? .4f : .6f));
                expectedNight = clock.NightAmount;
            }
            if (pass == 0)
            {
                var settings = control.transform.parent.Find("Settings").GetComponent<Button>();
                var quit = control.transform.parent.Find("Quit").GetComponent<Button>();
                var playMark = button.transform.Find("Mint dot").GetComponent<Image>();
                var settingsMark = settings.transform.Find("Mint dot").GetComponent<Image>();
                Check(!playMark.enabled && !settingsMark.enabled && !quit.transform.Find("Mint dot").GetComponent<Image>().enabled, "No initial selection markers");
                var hover = new PointerEventData(events);
                ExecuteEvents.Execute(settings.gameObject, hover, ExecuteEvents.pointerEnterHandler);
                Check(events.currentSelectedGameObject == settings.gameObject && settingsMark.enabled, "Hover selects");
                ExecuteEvents.Execute(settings.gameObject, hover, ExecuteEvents.pointerExitHandler);
                Check(!events.currentSelectedGameObject && !settingsMark.enabled, "Leaving hover clears focus");
                var module = (StandaloneInputModule)events.currentInputModule;
                var previousInput = module.inputOverride;
                var input = events.gameObject.AddComponent<StartMenuCheckInput>();
                // Batch mode has no focused Game view. Enable the same navigation path as a player window.
                bool wasFocused = events.isFocused;
                try
                {
                    events.SendMessage("OnApplicationFocus", true);
                    module.inputOverride = input;
                    input.vertical = -1f;
                    waitingFor = "first navigation press";
                    while (!events.currentSelectedGameObject) yield return null;
                    Check(events.currentSelectedGameObject == button.gameObject, "First press focuses Start Game");
                    input.vertical = 0f;
                    var nextPress = EditorApplication.timeSinceStartup + 0.18;
                    while (EditorApplication.timeSinceStartup < nextPress) yield return null;
                    input.vertical = -1f;
                    waitingFor = "second navigation press";
                    while (events.currentSelectedGameObject == button.gameObject) yield return null;
                    Check(events.currentSelectedGameObject == settings.gameObject, "Second press moves to Settings");
                    input.vertical = 0f;
                }
                finally
                {
                    module.inputOverride = previousInput;
                    events.SendMessage("OnApplicationFocus", wasFocused);
                    Object.Destroy(input);
                }
                ExecuteEvents.Execute(button.gameObject, hover, ExecuteEvents.pointerExitHandler);
                Check(events.currentSelectedGameObject == settings.gameObject,
                    "Pointer exit preserves keyboard focus");
                Canvas.ForceUpdateCanvases();
                var surface = settings.targetGraphic;
                var before = surface.canvasRenderer.GetMesh().vertices;
                yield return null;
                Canvas.ForceUpdateCanvases();
                Check(!before.SequenceEqual(surface.canvasRenderer.GetMesh().vertices), "Selected surface moves");
                waitingFor = "continuous dew motion";
                while (settingsMark.material.GetFloat("_FocusTime") < 1f) yield return null;
                settings.onClick.Invoke();
                Check(!settingsMark.enabled, "Modal hides the menu marker");
                var panel = Object.FindFirstObjectByType<MenuSettingsPanel>();
                Check(panel && !events.currentSelectedGameObject && !button.interactable && !quit.interactable, "Settings modal focus");
                foreach (var icon in panel.GetComponentsInChildren<Image>(true))
                    if (icon.material.shader == settingsMark.material.shader)
                        Check(icon.material.GetFloat("_FocusTime") < 0f, "Settings arrows must stay static");
                Button Action(string name) => panel.GetComponentsInChildren<Button>().Single(b => b.name == name);
                var cap = panel.transform.Find("Settings layout/Settings sheet/画面选项/帧率上限");
                var value = cap.Find("Value viewport/当前值").GetComponent<Text>();
                var startCap = value.text;
                cap.Find("下一项").GetComponent<Button>().onClick.Invoke();
                Check(value.text != startCap, "Frame rate selector");
                var chosenCap = value.text;
                Action("分辨率列表").onClick.Invoke();
                var list = panel.GetComponentInChildren<ScrollRect>();
                Check(list && !events.currentSelectedGameObject && list.content.childCount > 0, "Resolution list");
                var option = list.content.GetChild(0).GetComponent<Button>();
                option.onClick.Invoke();
                waitingFor = "resolution list closing";
                while (panel.GetComponentInChildren<ScrollRect>()) yield return null;
                foreach (var title in new[] { "音效", "操控及按键", "通用设置" })
                {
                    Action(title).onClick.Invoke();
                    var samplePage = panel.transform.Find("Settings layout/Settings sheet/" + title + "选项");
                    Check(samplePage.gameObject.activeInHierarchy, "Preview page " + title);
                    var field = samplePage.GetComponentsInChildren<SettingsValueSlide>()[0];
                    var caption = field.transform.Find("当前值").GetComponent<Text>();
                    string old = caption.text;
                    field.transform.parent.Find("下一项").GetComponent<Button>().onClick.Invoke();
                    Check(caption.text != old, "Preview selector " + title);
                }
                Action("画面").onClick.Invoke();
                Check(value.text == chosenCap, "Tab switching preserves the draft");
                Action("返回").onClick.Invoke();
                Check(!panel.gameObject.activeSelf && !events.currentSelectedGameObject, "Returning to the main menu clears focus");
                settings.onClick.Invoke();
                Check(value.text == startCap && Action("保存"), "Cancel discards the draft");
                Action("返回").onClick.Invoke();
                Canvas.ForceUpdateCanvases();
                var rt = (RectTransform)button.transform;
                var pointer = new PointerEventData(events) {
                    position = RectTransformUtility.WorldToScreenPoint(button.GetComponentInParent<Canvas>().worldCamera, rt.TransformPoint(rt.rect.center)),
                    button = PointerEventData.InputButton.Left
                };
                var hits = new List<RaycastResult>();
                events.RaycastAll(pointer, hits);
                Check(hits.Count > 0 && hits[0].gameObject == control.gameObject, "Button does not receive pointer hits");
                SetDepartureTime();
                ExecuteEvents.Execute(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
            }
            else
            {
                SetDepartureTime();
                button.Select();
                ExecuteEvents.Execute(events.currentSelectedGameObject, new BaseEventData(events), ExecuteEvents.submitHandler);
            }
            Check(!button.interactable, "Repeated activation is still possible");
            waitingFor = "start room";
            while (SceneManager.GetActiveScene().path != Room) yield return null;
            var portal = Object.FindFirstObjectByType<StartRoomPortal>();
            Check(portal && !GameObject.Find("Qingci") && !Object.FindFirstObjectByType<BattleSession>(), "Room contents");
            yield return null;
            var scenery = Object.FindFirstObjectByType<LandscapeDayNight>();
            Check(scenery && Mathf.Abs(scenery.NightBlend - expectedNight) < .12f, "Room lost menu time of day");
            var skyPhase = RenderSettings.skybox.GetFloat("_Night");
            Check(Mathf.Abs(scenery.NightBlend - skyPhase) < .002f &&
                  Mathf.Abs(Shader.GetGlobalFloat("_ArenaNightBlend") - skyPhase) < .002f,
                  "Room lighting and exterior sky differ");
            var walker = Camera.main.GetComponentInParent<CharacterController>();
            Check(walker && !GameObject.Find("Portal caption") && !GameObject.Find("Enter arena"), "Room interaction");
            Check(!portal.TryInteract(), "Portal activated from the entrance");
            waitingFor = "crystal orb idle and docking";
            var orbCheck = ExerciseOrb(walker, pass);
            while (orbCheck.MoveNext()) yield return null;
            var core = GameObject.Find("SM_Portal_EnergyCore").GetComponent<Renderer>();
            Check(core.sharedMaterial.shader.name == "S/StartRoom/Portal", "Vortex material");
            var outer = GameObject.Find("SM_Portal_Ring_OuterRose").transform.parent;
            var middle = GameObject.Find("SM_Portal_Ring_MidIvory").transform.parent;
            var outerStart = outer.localPosition;
            var middleStart = middle.localPosition;
            waitingFor = "walking to portal";
            var approach = new Vector3(core.bounds.center.x, walker.transform.position.y, core.bounds.center.z - .9f);
            while (Vector2.Distance(new Vector2(walker.transform.position.x, walker.transform.position.z),
                                    new Vector2(approach.x, approach.z)) > .15f)
            {
                var step = approach - walker.transform.position;
                step.y = 0;
                walker.Move(Vector3.ClampMagnitude(step, 3f * Time.deltaTime));
                yield return null;
            }
            Check((outer.localPosition - outerStart - (middle.localPosition - middleStart)).sqrMagnitude > .000001f,
                "Portal rings did not move independently");
            Check(portal.TryInteract() && !portal.TryInteract(), "Nearby portal interaction");
            waitingFor = "random battle";
            while (SceneManager.GetActiveScene().path == Room) yield return null;
            var battle = Object.FindFirstObjectByType<BattleSession>();
            Check(battle && battle.Playing && battle.Run != null && battle.Hp > 0 && Object.FindFirstObjectByType<BattleHudView>(), "First arena failed to start");
            Check(!Object.FindFirstObjectByType<StartMenuPlay>() && Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length == 1, "Menu objects survived load");
            if (pass == 0)
            {
                battle.Restart();
                waitingFor = "restarted battle";
                while (battle) yield return null;
                Check(Object.FindFirstObjectByType<BattleSession>().Stage == 1 && Object.FindFirstObjectByType<BattleSession>().Playing, "Restart target");
                var back = SceneManager.LoadSceneAsync(0);
                waitingFor = "return to menu for submit check";
                while (!back.isDone) yield return null;
            }
        }

        foreach (var preset in TrialLoadout.All)
        {
            deadline = EditorApplication.timeSinceStartup + 30;
            waitingFor = "trial " + preset.Name;
            var menuLoad = SceneManager.LoadSceneAsync(0);
            while (!menuLoad.isDone) yield return null;
            var control = Object.FindFirstObjectByType<StartMenuPlay>();
            var canvas = control.GetComponentInParent<Canvas>().rootCanvas;
            var entry = canvas.transform.Find("流派体验").GetComponent<Button>();
            var entryRect = (RectTransform)entry.transform;
            Check(entryRect.anchorMax == Vector2.right && entryRect.anchorMin == Vector2.right, "Trial corner anchor");
            entry.onClick.Invoke();
            var picker = canvas.transform.Find("流派选择");
            Check(picker.gameObject.activeSelf && !EventSystem.current.currentSelectedGameObject && !control.GetComponent<Button>().interactable, "Trial modal");
            picker.Find("返回").GetComponent<Button>().onClick.Invoke();
            Check(!picker.gameObject.activeSelf && !EventSystem.current.currentSelectedGameObject, "Trial cancel");
            entry.onClick.Invoke();
            var card = picker.Find(preset.Name);
            while (!card.gameObject.activeSelf)
            {
                var nextPage = picker.Find("下一页").GetComponent<Button>();
                Check(nextPage.interactable, "Trial is missing from pages");
                nextPage.onClick.Invoke();
            }
            Check(card.Find("配件图标").GetComponent<Image>().sprite && card.Find("组合弹图标").GetComponent<Image>().sprite, "Missing trial ammo art");
            card.GetComponent<Button>().onClick.Invoke();
            while (SceneManager.GetActiveScene().path != Room) yield return null;
            yield return null;
            var portal = Object.FindFirstObjectByType<StartRoomPortal>();
            var walker = Camera.main.GetComponentInParent<CharacterController>();
            walker.enabled = false;
            var destination = GameObject.Find("SM_Portal_EnergyCore").transform.position;
            walker.transform.position += destination - Camera.main.transform.position;
            walker.enabled = true;
            Check(portal.TryInteract(), "Trial portal");
            while (SceneManager.GetActiveScene().path == Room) yield return null;
            var battle = Object.FindFirstObjectByType<BattleSession>();
            var expected = new RunState(0);
            preset.Equip(expected);
            Check(battle.Playing && battle.Run.Level == 20 && battle.Run.Pending == 0 && battle.Run.Xp == 0 && battle.Run.FreeBagSlots == expected.Bag.Length &&
                battle.Run.WaterPoints == 0 && battle.Gun.Ammo == battle.Gun.Capacity, "Trial starting state");
            Check(battle.Run.ActiveSlots == GunStats.For(preset.Frame).Slots &&
                battle.Run.Equipment.Select(x => (x?.Kind,x?.Level)).SequenceEqual(
                    expected.Equipment.Select(x => (x?.Kind,x?.Level))), "Trial weapon and rack");
            Check(battle.Gun.TryFire(out var shot) && shot.Level == 3, "Trial first shot");
            var firing = VerifyTrial(preset, battle, shot);
            while (firing.MoveNext()) yield return null;
        }

        var returnToMenu = SceneManager.LoadSceneAsync(0);
        while (!returnToMenu.isDone) yield return null;
        Object.FindFirstObjectByType<StartMenuPlay>().GetComponent<Button>().onClick.Invoke();
        while (SceneManager.GetActiveScene().path != Room) yield return null;
        var normalArena = SceneManager.LoadSceneAsync(2);
        while (!normalArena.isDone) yield return null;
        var normal = Object.FindFirstObjectByType<BattleSession>();
        Check(normal.Run.Equipment.Count(x => x != null) == 1 && normal.Run.Equipment[0].Kind == Part.DewCore &&
            normal.Run.Level == 1 && normal.Run.Equipment[0].Level == 1 && normal.Gun.Ammo == 50 && normal.Director.WaveSize == normal.waves.startCount, "Normal start after trial");
    }
}

public sealed class StartMenuCheckInput : BaseInput
{
    public float vertical;
    public override float GetAxisRaw(string axisName) => axisName == "Vertical" ? vertical : 0f;
    public override bool GetButtonDown(string buttonName) => false;
    public override bool mousePresent => false;
}
