using System;
using System.Collections;
using System.Linq;
using S.Battle;
using S.Battle.UI;
using S.Core;
using S.Infrastructure.Flow;
using S.Player;
using UnityEditor;
using Unity.Profiling;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace S.EditorTools.Audio
{
    // -batchmode -executeMethod S.EditorTools.Audio.SfxPlayCheck.Run (without -quit)
    public static class SfxPlayCheck
    {
        const string Pending = "S.SfxPlayCheck";
        static IEnumerator test;
        static double deadline;
        static int frame = -1;
        static SfxRuntime runtime;

        public static void Run()
        {
            Check(Application.isBatchMode, "Use Unity batch mode");
            EditorApplication.delayCall += () =>
            {
                EditorSceneManager.OpenScene("Assets/_Game/Res/Scene/Arena/Arena_Scene_PracticeRange.unity");
                SessionState.SetBool(Pending, true);
                EditorApplication.EnterPlaymode();
            };
        }

        [InitializeOnLoadMethod]
        static void Register() => EditorApplication.update += Tick;

        static void Tick()
        {
            if (!SessionState.GetBool(Pending, false) || !Application.isPlaying) return;
            int code = 0;
            try
            {
                if (test == null)
                {
                    deadline = EditorApplication.timeSinceStartup + 240;
                    test = Exercise();
                }
                Check(EditorApplication.timeSinceStartup < deadline, "SFX play timeout");
                if (frame == Time.frameCount) return;
                frame = Time.frameCount;
                if (test.MoveNext()) return;
                Debug.Log("SFX PLAY PASS");
            }
            catch (Exception ex) { Debug.LogException(ex); code = 1; }
            SessionState.SetBool(Pending, false);
            EditorApplication.Exit(code);
        }

        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static SfxStats Stats(SfxId id) => runtime.Stats[(int)id];
        static int Count(SfxId id) => Stats(id).started;
        static SfxVoicePool Pool(SfxBus group) => runtime.Pools[(int)group];

        static void CheckHost()
        {
            Check(Object.FindObjectsByType<SfxRuntime>().Length == 1 && SfxRuntime.Instance == runtime, "Duplicate host");
            Check(Object.FindObjectsByType<AudioListener>().Length == 1, "Listener count");
            Check(runtime.Pools.Sum(p => p.voices.Length) == 25, "Voice budget");
            Check(runtime.Pools.SelectMany(p => p.voices).All(v => v.source.GetComponent<SettingsAudioChannel>()),
                "Missing volume channel");
        }

        static IEnumerator Exercise()
        {
            Time.captureDeltaTime = 1f / 60f;
            yield return null;
            runtime = SfxRuntime.Instance;
            var game = Object.FindAnyObjectByType<BattleSession>();
            Check(runtime && game && game.IsPractice && runtime.Session == game.Sounds && runtime.Catalog, "Range binding");
            // In-memory only. Do not save or change player preferences.
            GameSettings.Current.sound = GameSettings.Current.music = 100;
            GameSettings.Current.master = 100;
            GameSettings.Current.muteInBackground = false;
            AudioListener.volume = 1;
            CheckHost();
            Debug.Log($"SFX boot {runtime.LoadMilliseconds:F2}ms, sampleRate={AudioSettings.outputSampleRate}");
            Check(Count(SfxId.GrassLoop) == 0, "Range ambience leak");
            var clips = runtime.Catalog.rules[(int)SfxId.CardSelect].clips;
            var original = clips[0];
            try
            {
                clips[0] = null;
                game.Sounds.Play(SfxId.CardSelect);
                game.Sounds.Play(SfxId.CardSelect);
                Check(Stats(SfxId.CardSelect).missing == 2 && Count(SfxId.CardSelect) == 0, "Missing clip");
            }
            finally { clips[0] = original; }
            var view = game.GetComponent<BattlePlayerView>();
            for (int i = 0; i < 12 && game.EquippedFrame != Part.DewCore; i++) game.CyclePracticeWeapon();
            Check(game.EquippedFrame == Part.DewCore, "Flute fixture");
            var aim = game.Range.Targets[1].Aim;
            view.RestoreView(false);
            game.Gun.Tick(2);
            game.TryFireWeapon(aim);
            game.TryFireWeapon(aim);
            Check(Count(SfxId.Flute1P) == 1 && Count(SfxId.Flute3P) == 0, "First-person fire/cooldown");
            view.RestoreView(true);
            game.Gun.Tick(2);
            game.TryFireWeapon(aim);
            Check(Count(SfxId.Flute3P) == 1, "Third-person fire");
            CheckFireModes(game, aim);
            int fluteShots = Count(SfxId.Flute3P);
            game.CyclePracticeWeapon();
            game.Gun.Tick(2);
            game.TryFireWeapon(aim);
            Check(Stats(SfxId.Flute1P).requests + Stats(SfxId.Flute3P).requests == 1 + fluteShots, "Unexpected other frame sound");

            var rng = UnityEngine.Random.state;
            for (int i = 0; i < 100; i++)
            {
                int last = Stats(SfxId.Flute1P).lastIndex;
                game.Sounds.Play(SfxId.Flute1P);
                Check(Stats(SfxId.Flute1P).lastIndex != last, "Repeated variation");
            }
            Check(Count(SfxId.Flute1P) == 101 && Pool(SfxBus.Player).Peak == 3, "Shared fire cap");
            Check(UnityEngine.Random.state.Equals(rng), "Audio consumed gameplay RNG");
            game.Pause();
            float paused = Time.unscaledTime;
            while (Time.unscaledTime - paused < .08f) yield return null;
            Check(Pool(SfxBus.Player).voices.All(v => !v.Active), "Pause tail");
            game.Sounds.Play(SfxId.Flute1P);
            Check(Count(SfxId.Flute1P) == 101, "Shot during pause");
            game.Resume();

            CheckSettings(game);
            var previous = game.Sounds;
            var load = SceneManager.LoadSceneAsync(SceneFlowService.ArenaMap01Name);
            while (!load.isDone) yield return null;
            yield return null;
            game = Object.FindAnyObjectByType<BattleSession>();
            if (game.Screen == ScreenState.Contract) game.SelectContract(-1);
            Check(game.Playing && runtime.Session == game.Sounds, "Map binding");
            CheckHost();
            previous.Play(SfxId.Flute1P);
            previous.End();
            Check(Stats(SfxId.Flute1P).requests == 0 && Count(SfxId.GrassLoop) == 1 && runtime.Session == game.Sounds,
                "Old session or duplicate loop");
            game.enabled = false;
            var motion = game.GetComponent<LandscapeWalkTest>();
            motion.enabled = false;
            foreach (var actor in Object.FindObjectsByType<BattleEnemy>()) actor.gameObject.SetActive(false);

            var tests = new[] { Movement(game, motion), Pressure(game), Cards(game), Enemies(game), Music(game), Reload(game) };
            foreach (var part in tests)
                while (part.MoveNext()) yield return null;
        }

        static void CheckFireModes(BattleSession game, Vector3 aim)
        {
            // Feed the production trigger and shot group without simulating mouse input.
            var fire = (Action<Shot, Vector3?>)typeof(BattleSession)
                .GetMethod("FireGroup", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .CreateDelegate(typeof(Action<Shot, Vector3?>), game);
            int start = Count(SfxId.Flute3P);
            int Mode(AttackMode mode, bool held)
            {
                Check(game.Gun.SelectMode(mode), "Flute mode " + mode);
                game.Gun.Tick(2);
                int groups = 0;
                for (int frame = 0; frame < 60; ++frame)
                {
                    game.Gun.Tick(1f / 60f);
                    if (!game.Gun.Trigger(frame == 0, held, 1f / 60f, out var shot)) continue;
                    fire(shot, aim);
                    groups++;
                }
                return groups;
            }

            Check(Mode(AttackMode.Single, true) == 1 && Mode(AttackMode.Burst3, false) == 3, "Single/burst");
            int automatic = Mode(AttackMode.FullAuto, true);
            Check(automatic > 3 && Count(SfxId.Flute3P) == start + 4 + automatic, "Trigger group count");
            game.Gun.StartReload();
            game.TryFireWeapon(aim);
            Check(Count(SfxId.Flute3P) == start + 4 + automatic, "Shot under reload");
            game.Gun.Tick(2);
            var rack = game.Run.Equipment;
            var original = rack[0];
            try
            {
                rack[0] = new ChainItem(Part.SeedCore);
                game.Gun.Refresh();
                game.TryFireWeapon(aim);
                Check(Count(SfxId.Flute3P) == start + 5 + automatic, "Ammo changed frame sound");
            }
            finally { rack[0] = original; game.Gun.Refresh(); }
            Debug.Log("SFX FIRE PASS");
        }

        static void CheckSettings(BattleSession game)
        {
            var settings = GameSettings.Current;
            settings.master = 80;
            settings.sound = 50;
            settings.muteInBackground = true;
            runtime.SendMessage("OnApplicationFocus", true);
            game.Sounds.Play(SfxId.RollStart);
            var voice = Pool(SfxBus.Player).voices.Single(v => v.Active);
            float expected = runtime.Catalog.rules[(int)SfxId.RollStart].gain;
            Check(Mathf.Abs(voice.source.volume * AudioListener.volume - .4f * expected) < .0001f, "Double volume scaling");
            runtime.SendMessage("OnApplicationFocus", false);
            Check(AudioListener.volume == 0f, "Background mute");
            game.Sounds.Play(SfxId.RollStart);
            runtime.SendMessage("OnApplicationFocus", true);
            settings.sound = 0;
            game.Sounds.Play(SfxId.RollStart);
            Check(Count(SfxId.RollStart) == 1 && Stats(SfxId.RollStart).muted == 2, "Mute or replay");
            settings.master = settings.sound = 100;
            settings.muteInBackground = false;
            runtime.SendMessage("OnApplicationFocus", true);
            runtime.SetMuted(true);
            Check(!voice.Active && !voice.source.clip, "Clear on disable");
            runtime.SetMuted(false);
            Debug.Log("SFX SETTINGS PASS");
        }

        static IEnumerator Movement(BattleSession game, LandscapeWalkTest motion)
        {
            for (int i = 0; i < 90; i++)
            {
                motion.Walk(Vector2.up, Time.deltaTime, false, false);
                yield return null;
            }
            int steps = Count(SfxId.GrassStep);
            Check(steps > 0, "Missing grass contact");
            for (int i = 0; i < 35; i++)
            {
                motion.Walk(Vector2.zero, Time.deltaTime, false, false);
                yield return null;
            }
            Check(steps == Count(SfxId.GrassStep), "Footstep at rest");
            motion.Walk(Vector2.up, Time.deltaTime, true, false);
            yield return null;
            game.Pause();
            float target = Time.unscaledTime + .45f;
            while (Time.unscaledTime < target) yield return null;
            var ambience = Pool(SfxBus.Ambience).voices.Single().source;
            float gain = runtime.Catalog.rules[(int)SfxId.GrassLoop].gain;
            Check(ambience.loop && Mathf.Abs(ambience.volume - gain * .25f) < .001f, $"Ambience duck: screen={game.Screen} active={Pool(SfxBus.Ambience).voices[0].Active}, mix={Pool(SfxBus.Ambience).Mix}, gain={gain}, source={ambience.volume}, loop={ambience.loop}, setting={GameSettings.Current.sound}");
            Check(Count(SfxId.RollStart) == 1 && Count(SfxId.RollUnfold) == 0, "Roll paused");
            game.Resume();
            target = Time.unscaledTime + .45f;
            for (int i = 0; i < 37; i++)
            {
                motion.Walk(Vector2.up, Time.deltaTime, true, false);
                yield return null;
            }
            Check(Count(SfxId.RollStart) == 1 && Count(SfxId.RollUnfold) == 1 &&
                Count(SfxId.GrassStep) == steps, "Roll stage/step leak");
            while (Time.unscaledTime < target) yield return null;
            Check(Mathf.Abs(ambience.volume - gain) < .001f && Count(SfxId.GrassLoop) == 1, $"Resume loop: gain={gain}, source={ambience.volume}, loop={ambience.loop}, state={game.Screen}");
            for (int i = 0; i < 10; i++) { motion.Walk(Vector2.zero, Time.deltaTime, false, false); yield return null; }
            steps = Count(SfxId.GrassStep);
            for (int i = 0; i < 20; i++) { motion.Walk(Vector2.up, Time.deltaTime, false, i == 0); yield return null; }
            Check(steps == Count(SfxId.GrassStep), "Airborne footstep");
            for (int i = 0; i < 40; i++) { motion.Walk(Vector2.zero, Time.deltaTime, false, false); yield return null; }
            Debug.Log("SFX MOVEMENT PASS");
        }

        static IEnumerator Pressure(BattleSession game)
        {
            Vector3 at = game.eyes.transform.position;
            for (int i = 0; i < 100; i++) game.Sounds.Play(SfxId.DewXp);
            for (int i = 50; i >= 1; i--) game.Sounds.PlayAt(SfxId.InkSplash, at + Vector3.forward * (.1f * i));
            game.Sounds.PlayAt(SfxId.InkSplash, at + Vector3.forward * 40);
            for (int i = 5; i >= 1; --i)
                runtime.Request(SfxId.BomberWarn, at + Vector3.right * i, i % 4, new SfxOwner(game, 1, i));
            var danger = Pool(SfxBus.Danger);
            Check(danger.voices.All(v => v.Active && v.current.distanceSq < 17 && v.source.spatialBlend == 1f)
                && danger.Peak == 4, "Nearest four warnings");
            for (int i = 1; i <= 5; ++i) game.Sounds.StopWarning(new SfxOwner(game, 1, i));
            Check(danger.voices.All(v => !v.Active), "Stale warning");
            for (int i = 1; i <= 4; ++i) runtime.Request(SfxId.BomberWarn, at, 3, new SfxOwner(game, 1, i));
            float combined = danger.voices.Sum(v => v.source.volume);
            Check(Mathf.Abs(combined - runtime.Catalog.rules[(int)SfxId.BomberWarn].gain * danger.Mix) < .001f,
                "Simultaneous danger peak");
            for (int i = 1; i <= 4; ++i) game.Sounds.StopWarning(new SfxOwner(game, 1, i));
            Check(Count(SfxId.DewXp) == 1 && Stats(SfxId.DewXp).merged == 99, "XP burst");
            yield return null;
            Check(Count(SfxId.InkSplash) == 1 && Stats(SfxId.InkSplash).merged == 49 &&
                Stats(SfxId.InkSplash).distant == 1, "Ink merge");
            int before = game.Run.Xp;
            for (int i = 0; i < 10; i++) yield return null;
            BattlePickup.Drop(game, game.transform.position + Vector3.up * .55f, 1);
            for (int i = 0; i < 5; i++) yield return null;
            Check(game.Run.Xp == before + 1 && Count(SfxId.DewXp) == 2, "Real dew reward");
            runtime.SetGroupMuted(SfxBus.Player, true);
            game.Sounds.Play(SfxId.RollStart);
            runtime.SetGroupMuted(SfxBus.Player, false);
            Check(Stats(SfxId.RollStart).muted == 1, "Per-bus mute");

            // Warm both immediate and coalesced request paths before measuring allocations.
            for (int i = 0; i < 32; i++)
            {
                game.Sounds.Play(SfxId.Flute1P);
                game.Sounds.PlayAt(SfxId.Melee, at);
            }
            var recorder = new ProfilerRecorder(ProfilerCategory.Memory, "GC.Alloc", 2048,
                ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
            recorder.Start();
            long probe = GC.GetAllocatedBytesForCurrentThread();
            var allocation = new byte[4096];
            bool counterWorks = GC.GetAllocatedBytesForCurrentThread() - probe >= allocation.Length;
            GC.KeepAlive(allocation);
            recorder.Stop();
            bool recorderWorks = recorder.Count > 0;
            recorder.Reset();
            recorder.Start();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                game.Sounds.Play(SfxId.Flute1P);
                game.Sounds.PlayAt(SfxId.Melee, at);
                game.Sounds.Play(SfxId.DewXp);
            }
            long delta = GC.GetAllocatedBytesForCurrentThread() - bytes;
            recorder.Stop();
            int allocations = recorder.Count;
            recorder.Dispose();
            Debug.Log($"SFX allocator calibration: counter={counterWorks}, recorder={recorderWorks}, bytes={delta}, GC.Alloc samples={allocations}");
            Check(counterWorks || recorderWorks, "No working allocation counter");
            Check((!counterWorks || delta == 0) && (!recorderWorks || allocations == 0), "Managed allocation in SFX requests");
            Debug.Log("SFX PRESSURE PASS: 600 requests, no allocations");
            CheckGameplayIsolation(game);
        }

        static void CheckGameplayIsolation(BattleSession game)
        {
            var saved = UnityEngine.Random.state;
            var enemy = game.roster.First(s => !s.elite);
            string Simulate(Sfx sounds)
            {
                UnityEngine.Random.InitState(16403);
                var run = new RunState(1729);
                var gun = new GunRuntime(run.Equipment);
                int hearts = 0, magnets = 0, fired = 0;
                for (int i = 0; i < 100; ++i)
                {
                    gun.Tick(.15f);
                    if (!gun.TryFire(out _)) continue;
                    sounds.Play(SfxId.Flute1P);
                    fired++;
                    run.AddXp(1);
                    if (game.RollHeartDrop(enemy)) hearts++;
                    if (game.RollMagnetDrop()) magnets++;
                    sounds.PlayAt(SfxId.InkSplash, game.eyes.transform.position);
                }
                return $"{fired}:{hearts}:{magnets}:{run.Level}:{run.Xp}:{string.Join(",", run.Roll())}:" +
                    JsonUtility.ToJson(gun.Capture());
            }

            try
            {
                string active = Simulate(game.Sounds);
                runtime.SetMuted(true);
                Check(active == Simulate(game.Sounds), "Mute affects simulation");
                runtime.SetMuted(false);
                Check(active == Simulate(new Sfx()), "Absent service affects simulation");
                Debug.Log("SFX ISOLATION PASS");
            }
            finally
            {
                runtime.SetMuted(false);
                UnityEngine.Random.state = saved;
            }
        }

        static IEnumerator Cards(BattleSession game)
        {
            game.Collect(game.Run.Need);
            var choice = game.Hud.GetComponentInChildren<BattleItemChoiceView>(true);
            var card = choice.transform.Find("Card_0").GetComponent<Button>();
            var skip = choice.transform.Find("SkipButton").GetComponent<Button>();
            Check(!game.Playing && Count(SfxId.LevelUp) == 1 && Count(SfxId.CardReveal) == 1, "First entrance");
            card.onClick.Invoke();
            Check(Stats(SfxId.CardSelect).requests == 0, "Early click");
            choice.ToggleDescription();
            float start = Time.unscaledTime;
            while (Time.unscaledTime - start < 1.1f) yield return null;
            Check(Count(SfxId.CardReveal) == 3 && Stats(SfxId.CardReveal).lastIndex == 2 && Time.timeScale == 0, "Reveal timing");
            choice.Show(game.Offers, false, game.Choose);
            card.onClick.Invoke();
            Check(Stats(SfxId.CardSelect).requests == 0, "Selected into a full bag");
            choice.ShowLevel(game);
            card.onClick.Invoke();
            card.onClick.Invoke();
            start = Time.unscaledTime;
            while (Time.unscaledTime - start < .3f) yield return null;
            Check(Count(SfxId.CardSelect) == 1 && Count(SfxId.CardFly) == 0, "Double select / early badge");
            while (!game.Playing) yield return null;
            Check(Count(SfxId.CardFly) == 1 && Count(SfxId.CardExit) == 0, "Badge fly");
            // A single large XP payment creates two rewards, with one level cue.
            var ec = game.Catalog.Economy;
            int level = game.Run.Level + 1;
            game.Collect(game.Run.Need + ec.XpQuadA * level * level + ec.XpLinearB * level + ec.XpConstC);
            Check(game.Run.Pending == 2 && Count(SfxId.LevelUp) == 2, "Multiple levels");
            var first = game.Offers;
            skip.onClick.Invoke();
            skip.onClick.Invoke();
            while (ReferenceEquals(first, game.Offers)) yield return null;
            start = Time.unscaledTime;
            while (Time.unscaledTime - start < 1.1f) yield return null;
            Check(Count(SfxId.CardReveal) == 7 && Count(SfxId.CardExit) == 1 && Count(SfxId.LevelUp) == 2, "Skip or repeat");
            skip.onClick.Invoke();
            while (!game.Playing) yield return null;
            Check(Count(SfxId.CardExit) == 2 && Count(SfxId.CardSelect) == 1 && Count(SfxId.CardFly) == 1, "Skip feedback");
            game.OpenChestReward(0, null);
            for (int i = 0; i < 60; i++) yield return null;
            Check(Count(SfxId.CardReveal) == 7 && Count(SfxId.LevelUp) == 2, "Chest played level cues");
            game.Choose(-1);
            yield return null;
            Check(game.Playing, "Chest did not close");
            Debug.Log("SFX CARDS PASS");
        }

        static IEnumerator Enemies(BattleSession game)
        {
            // A flat lane with no obstacles, in reach of a bomber. Keep the death/reward path intact.
            game.GetComponent<CharacterController>().enabled = false;
            var origin = game.transform.position;
            origin.y = game.ground.bounds.max.y + 30;
            var lane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            lane.transform.position = origin;
            lane.transform.localScale = Vector3.one * 6;
            game.ground = lane.GetComponent<MeshCollider>();
            game.transform.position = origin + Vector3.forward * 1.5f;
            game.pickupRadius = .05f;
            Physics.SyncTransforms();
            yield return null;
            var bomber = game.roster.First(s => s.role == EnemyRole.Bomber);
            int slot = Array.IndexOf(game.roster, bomber);
            var probe = game.SpawnAt(bomber, false, origin);
            var warning = new BomberWarning();
            int previous = Count(SfxId.BomberWarn);
            warning.Begin(game.Sounds, probe, 1f);
            warning.Tick(game.Sounds, probe, .85f, 1f);
            warning.Tick(game.Sounds, probe, 1.01f, 1f);
            Check(Count(SfxId.BomberWarn) == previous + 2 && Stats(SfxId.BomberWarn).lastIndex == 3,
                "Slow frame played stale beats");
            warning.Cancel(game.Sounds);
            game.Retire(probe, bomber);
            int blasts = Count(SfxId.BomberBlast), ink = Count(SfxId.InkSplash);
            foreach (int hz in new[] { 30, 60, 140 })
            {
                Time.captureDeltaTime = 1f / hz;
                yield return null;
                int warnings = Count(SfxId.BomberWarn);
                var enemy = game.SpawnAt(bomber, false, origin);
                bool interrupted = false;
                int seen = 0;
                while (!enemy.IsDead)
                {
                    yield return null;
                    int now = Count(SfxId.BomberWarn) - warnings;
                    if (now != seen)
                    {
                        Check(now == seen + 1 && Stats(SfxId.BomberWarn).lastIndex == seen, "Warning order");
                        float due = game.Sounds.WarningTimes[seen] * bomber.attack.length * bomber.impactTime;
                        float age = enemy.Capture(slot).attackAge;
                        Check(age >= due - .0001f && age <= due + 1f / hz + .0001f,
                            $"Warning outside its attack frame: {hz} Hz, age={age}, marker={due}");
                        seen = now;
                    }
                    if (!interrupted && hz == 60 && seen == 2)
                    {
                        interrupted = true;
                        game.Pause();
                        for (int i = 0; i < 18; i++) yield return null;
                        Check(Count(SfxId.BomberWarn) == warnings + 2, "Paused attack ticked");
                        game.Resume();
                        var save = enemy.Capture(slot);
                        game.Retire(enemy, bomber);
                        enemy = game.SpawnAt(bomber, false, save.position);
                        save.status.frozen = .2f;
                        enemy.Restore(save);
                        for (int i = 0; i < 10; ++i) yield return null;
                        Check(Count(SfxId.BomberWarn) == warnings + 2, "Restored warning replay");
                        enemy.Hit(1);
                    }
                }
                Check(seen == 4 && Count(SfxId.BomberBlast) == ++blasts, "Bomber release " + hz);
                while (enemy.gameObject.activeSelf) yield return null;
                Check(Count(SfxId.InkSplash) == ink, "Self-explosion also played ink");
            }
            Time.captureDeltaTime = 1f / 60f;
            yield return null;
            var victim = game.SpawnAt(bomber, false, origin);
            while (!victim.Capture(slot).attacking) yield return null;
            int atDeath = Count(SfxId.BomberWarn);
            victim.Hit(victim.MaxHp);
            while (victim.gameObject.activeSelf) yield return null;
            Check(Count(SfxId.BomberWarn) == atDeath && Count(SfxId.BomberBlast) == blasts &&
                Count(SfxId.InkSplash) == ink + 1, "Early kill / death ink");
            var melee = game.roster.First(s => !s.elite && s.role == EnemyRole.Melee);
            int start = Count(SfxId.Melee);
            var actor = game.SpawnAt(melee, false, origin);
            while (Count(SfxId.Melee) == start) yield return null;
            game.Retire(actor, melee);
            var ranged = game.roster.First(s => s.role == EnemyRole.Ranged);
            start = Count(SfxId.Ranged);
            actor = game.SpawnAt(ranged, false, origin - Vector3.forward * 6);
            while (Count(SfxId.Ranged) == start) yield return null;
            game.Retire(actor, ranged);
            Debug.Log("SFX ENEMIES PASS");
        }

        static IEnumerator Music(BattleSession game)
        {
            var music = new[] { runtime.transform.Find("Music A").GetComponent<AudioSource>(),
                                runtime.transform.Find("Music B").GetComponent<AudioSource>() };
            bool Playing(string cue) => music.Any(s => s.clip && s.clip.name == cue && s.volume > 0);
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!Playing("Map01") && Time.realtimeSinceStartup < deadline) yield return null;
            Check(Playing("Map01"), "Map music not bound");
            var settings = GameSettings.Current;
            settings.music = 0;
            foreach (var source in music) source.GetComponent<SettingsAudioChannel>().SetMusic(true);
            var loop = Pool(SfxBus.Ambience).voices[0].source;
            Check(music.All(s => s.volume == 0) && loop.volume > 0, "Music silenced effects");
            settings.music = 100;
            foreach (var source in music) source.GetComponent<SettingsAudioChannel>().SetMusic(true);
            int starts = Count(SfxId.GrassLoop);
            runtime.SetGroupMuted(SfxBus.World, true);
            var spec = game.roster.First(e => e.boss);
            var boss = game.SpawnAt(spec, true, game.transform.position + Vector3.forward * 12);
            boss.enabled = false;
            deadline = Time.realtimeSinceStartup + 5f;
            while (!Playing(SceneMusicPlayer.BossCue) && Time.realtimeSinceStartup < deadline) yield return null;
            Check(Playing(SceneMusicPlayer.BossCue), "Boss cue not bound");
            game.Retire(boss, spec);
            runtime.SetGroupMuted(SfxBus.World, false);
            deadline = Time.realtimeSinceStartup + 5f;
            while (Playing(SceneMusicPlayer.BossCue) && Time.realtimeSinceStartup < deadline) yield return null;
            Check(!Playing(SceneMusicPlayer.BossCue) && Playing("Map01") && Count(SfxId.GrassLoop) == starts &&
                loop.loop, "Boss music failed to return or restarted ambience");
            Debug.Log("SFX MUSIC PASS");
        }

        static IEnumerator Reload(BattleSession game)
        {
            int cycles = Array.IndexOf(Environment.GetCommandLineArgs(), "-sfxLong") >= 0 ? 10 : 1;
            for (int i = 0; i < cycles; i++)
            {
                foreach (string scene in new[] { SceneFlowService.ArenaName("Map02"), SceneFlowService.StartRoomName,
                    SceneFlowService.PracticeRangeName, SceneFlowService.ArenaMap01Name })
                {
                    var old = runtime.Session;
                    var op = SceneManager.LoadSceneAsync(scene);
                    while (!op.isDone) yield return null;
                    yield return null;
                    CheckHost();
                    old?.End();
                    Check((runtime.Session == null) == (scene == SceneFlowService.StartRoomName), "Binding " + scene);
                    Check(Pool(SfxBus.Ambience).voices.Single().Active == (scene == SceneFlowService.ArenaMap01Name),
                        "Loop leak " + scene);
                }
            }
            Debug.Log("SFX RELOAD PASS cycles=" + cycles);
        }
    }
}
