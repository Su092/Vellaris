using System;
using S.Battle;
using S.Infrastructure.Content;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace S
{
    [DefaultExecutionOrder(900)]
    internal sealed class SfxRuntime : MonoBehaviour
    {
        internal static SfxRuntime Instance { get; private set; }
        internal SfxCatalog Catalog { get; private set; }
        internal SfxVoicePool[] Pools { get; private set; }
        internal SfxStats[] Stats { get; private set; }
        internal Sfx Session { get; private set; }
        internal double LoadMilliseconds { get; private set; }
        readonly System.Random random = new System.Random();
        SfxRequest[] pending;
        double[] readyAt;
        int[] previous;
        bool[] warned;
        Transform listener;
        Scene scene;
        ScreenState state;
        bool initialized, muted, ready, meadow;
        bool[] disabledGroups;

        internal bool Muted => muted;
        internal bool GroupMuted(SfxBus bus) => disabledGroups[(int)bus];

        internal void SetGroupMuted(SfxBus bus, bool value)
        {
            if (GroupMuted(bus) == value) return;
            disabledGroups[(int)bus] = value;
            if (Session == null) return;
            if (value)
            {
                Pools[(int)bus].StopAll();
                if (bus == SfxBus.World) Array.Clear(pending, 0, pending.Length);
            }
            else if (bus == SfxBus.Ambience) StartAmbience();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetInstance() => Instance = null;

        void OnEnable()
        {
            Instance = this;
            SceneManager.activeSceneChanged += SceneChanged;
            SceneManager.sceneLoaded += Loaded;
        }

        void OnDisable()
        {
            SceneManager.activeSceneChanged -= SceneChanged;
            SceneManager.sceneLoaded -= Loaded;
            End(Session);
            if (Instance == this) Instance = null;
        }

        void Loaded(Scene loaded, LoadSceneMode mode)
        {
            if (loaded == scene) RefreshListener();
        }

        void RefreshListener()
        {
            var ears = FindAnyObjectByType<AudioListener>();
            listener = ears ? ears.transform : null;
        }

        void SceneChanged(Scene old, Scene active)
        {
            if (Session == null) return;
            if (scene != active) End(Session);
            else RefreshListener();
        }

        internal void Prepare()
        {
            if (initialized) return;
            initialized = true;
            double start = Time.realtimeSinceStartupAsDouble;
            GameObject root = null;
            try
            {
                var data = ContentCatalog.SoundEffects;
                if (!data || data.version != SfxCatalog.Version ||
                    data.rules?.Length != Enum.GetValues(typeof(SfxId)).Length ||
                    data.groups?.Length != Enum.GetValues(typeof(SfxBus)).Length)
                    throw new InvalidOperationException("Missing or incompatible Audio/SfxCatalog");
                int n = data.rules.Length;
                previous = new int[n];
                readyAt = new double[n];
                pending = new SfxRequest[n];
                Stats = new SfxStats[n];
                warned = new bool[n];
                Pools = new SfxVoicePool[data.groups.Length];
                disabledGroups = new bool[data.groups.Length];
                root = new GameObject("Sound effects");
                root.transform.SetParent(transform, false);
                for (int i = 0; i < Pools.Length; i++)
                {
                    var g = data.groups[i];
                    if (g == null || (int)g.id != i || g.capacity < 1)
                        throw new InvalidOperationException("Invalid SFX voice group " + i);
                    Pools[i] = new SfxVoicePool(root.transform, g);
                }
                Catalog = data;
                ready = true;
            }
            catch (Exception error)
            {
                if (root) Destroy(root);
                Debug.LogWarning("音效初始化失败，战斗继续运行。" + error.Message);
            }
            LoadMilliseconds = (Time.realtimeSinceStartupAsDouble - start) * 1000d;
        }

        internal void Begin(Sfx owner, Scene loaded, bool grass, ScreenState screen)
        {
            if (!ready) return;
            End(Session);
            scene = loaded;
            Session = owner;
            meadow = grass;
            RefreshListener();
            Array.Clear(Stats, 0, Stats.Length);
            Array.Clear(readyAt, 0, readyAt.Length);
            Array.Fill(previous, -1);
            Transition(screen);
            StartAmbience();
        }

        void StartAmbience()
        {
            if (meadow && !muted && !Finished)
                Request(SfxId.GrassLoop);
        }

        internal void End(Sfx owner)
        {
            if (owner == null || Session != owner) return;
            Silence();
            Session = null;
            listener = null;
            scene = default;
            meadow = false;
        }

        void Silence()
        {
            Array.Clear(pending, 0, pending.Length);
            foreach (var pool in Pools) pool.StopAll();
        }

        internal void SetMuted(bool value)
        {
            if (muted == value) return;
            muted = value;
            if (Session == null) return;
            if (muted) Silence();
            else StartAmbience();
        }

        bool Finished => state == ScreenState.Loading || state == ScreenState.Defeat || state == ScreenState.Victory;

        internal void Transition(ScreenState next)
        {
            state = next;
            bool playing = next == ScreenState.Playing;
            if (!playing) Array.Clear(pending, 0, pending.Length);
            foreach (var pool in Pools)
            {
                var g = pool.group;
                bool keep = g.id == SfxBus.UI || g.id == SfxBus.Ambience;
                pool.Transition(playing ? g.playGain : Finished ? g.resultGain : g.overlayGain, Finished || !playing && !keep);
            }
        }

        internal void Cancel(SfxId id, in SfxOwner owner, bool fade = false)
        {
            var rule = Catalog.rules[(int)id];
            if (rule != null) Pools[(int)rule.bus].Cancel(id, owner, fade);
        }

        internal void Request(SfxId id, Vector3 position = default, int step = 0,
            SfxOwner owner = default, float releaseTime = 0)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.Audio);
#endif
            int index = (int)id;
            ref var stats = ref Stats[index];
            stats.requests++;
            var rule = Catalog.rules[index];
            if (rule == null || rule.id != id || rule.clips == null || (uint)step >= rule.clips.Length)
            {
                Missing(id);
                return;
            }
            bool loop = rule.mode == SfxMode.Loop;
            if (muted || GroupMuted(rule.bus) || Finished || !loop && (GameSettings.Current.sound == 0 || AudioListener.volume <= 0f ||
                state != ScreenState.Playing && rule.bus != SfxBus.UI))
            {
                stats.muted++;
                return;
            }
            var request = new SfxRequest {
                rule = rule, step = step, owner = owner, position = position, releaseTime = releaseTime
            };
            if (rule.maxDistance > 0f)
            {
                if (!listener) { stats.muted++; return; }
                request.distanceSq = (position - listener.position).sqrMagnitude;
                if (request.distanceSq >= rule.maxDistance * rule.maxDistance) { stats.distant++; return; }
            }

            if (rule.bus == SfxBus.World)
            {
                ref var candidate = ref pending[index];
                if (candidate.rule != null)
                {
                    stats.merged++;
                    if (candidate.distanceSq <= request.distanceSq) return;
                }
                candidate = request;
                return;
            }
            Play(request);
        }

        void Missing(SfxId id)
        {
            int index = (int)id;
            Stats[index].missing++;
            if (warned[index]) return;
            warned[index] = true;
            Debug.LogWarning("跳过无效的音效或序号 " + id);
        }

        void Play(in SfxRequest request)
        {
            var rule = request.rule;
            int id = (int)rule.id;
            ref var stats = ref Stats[id];
            double time = rule.bus == SfxBus.UI ? Time.unscaledTimeAsDouble : Time.timeAsDouble;
            if (time < readyAt[id]) { stats.merged++; return; }

            int index = request.step;
            if (rule.mode == SfxMode.Variant && rule.clips.Length > 1)
            {
                int last = previous[id];
                index = random.Next(rule.clips.Length - (last < 0 ? 0 : 1));
                if (last >= 0 && index >= last) index++;
            }
            var clip = rule.clips[index];
            if (!clip || clip.loadState == AudioDataLoadState.Failed) { Missing(rule.id); return; }
            float pitch = rule.pitchMin == rule.pitchMax ? rule.pitchMin :
                Mathf.Lerp(rule.pitchMin, rule.pitchMax, (float)random.NextDouble());
            var pool = Pools[(int)rule.bus];
            if (!pool.Start(request, clip, pitch, listener ? listener.position : default, Stats))
            {
                stats.rejected++;
                return;
            }
            previous[id] = stats.lastIndex = index;
            readyAt[id] = time + rule.cooldownSec;
            stats.started++;
        }

        void LateUpdate()
        {
            if (Session == null || muted) return;
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.Audio);
#endif
            float dt = Time.unscaledDeltaTime;
            foreach (var pool in Pools) pool.Tick(dt);
            for (int i = 0; i < pending.Length; i++)
            {
                if (pending[i].rule == null) continue;
                Play(pending[i]);
                pending[i] = default;
            }
        }
    }
}
