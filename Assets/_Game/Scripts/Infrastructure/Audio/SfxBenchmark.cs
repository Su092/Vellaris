#if DEVELOPMENT_BUILD && BATTLE_FRAME_TRACE && !UNITY_EDITOR
using System;
using System.IO;
using S.Battle;
using UnityEngine;
using UnityEngine.Profiling;
using Unity.Profiling;

namespace S
{
    // Only the diagnostic player contains this opt-in deterministic sound workload.
    [DefaultExecutionOrder(-31000)]
    internal sealed class SfxBenchmark : MonoBehaviour
    {
        const int Rate = 60;
        const int Warmup = 10 * Rate;
        const int Samples = 60 * Rate;
        BattleSession game;
        SfxRuntime runtime;
        string directory;
        int tick;
        bool off;
        double start;
        long sampleBytes;
        float peak;
        int peakTick, over;
        long audioBytes, clipBytes, threadNs;
        int threadFrames;
        ProfilerRecorder audioMemory, clipMemory, audioThread;
        readonly float[] samples = new float[2048];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Launch()
        {
            string[] args = Environment.GetCommandLineArgs();
            int option = Array.IndexOf(args, "-sfxBenchmark");
            if (option < 0 || option + 1 == args.Length || Array.IndexOf(args, "-battleTrace") >= 0) return;
            var game = FindAnyObjectByType<BattleSession>();
            if (!game || !SfxRuntime.Instance || SfxRuntime.Instance.Session == null)
            {
                Debug.LogError("SFX benchmark requires Map01 and a valid catalog");
                Application.Quit(2);
                return;
            }
            var bench = game.gameObject.AddComponent<SfxBenchmark>();
            bench.game = game;
            bench.directory = Path.GetFullPath(args[option + 1]);
            bench.off = Array.IndexOf(args, "-sfxOff") >= 0;
        }

        void Start()
        {
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Rate;
            Time.captureDeltaTime = 1f / Rate;
            game.enabled = false;
            runtime = SfxRuntime.Instance;
            runtime.SetMuted(off);
            BattleFrameTrace.Start(off ? "sfx-off" : "sfx-on", directory);
            foreach (var rule in runtime.Catalog.rules)
                foreach (var clip in rule.clips) sampleBytes += Profiler.GetRuntimeMemorySizeLong(clip);
            audioMemory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Audio Used Memory");
            clipMemory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "AudioClip Memory");
            audioThread = ProfilerRecorder.StartNew(ProfilerCategory.Audio, "Audio.Thread");
            start = Time.realtimeSinceStartupAsDouble;
        }

        void Update()
        {
            if (!BattleFrameTrace.BeginFrame(tick < Warmup ? -1 : 0, game, 0, 0))
            {
                Application.Quit(3);
                return;
            }
            if (tick == Warmup + Samples)
            {
                Finish();
                return;
            }

            // Identical positions and counts with effects on or off. No dependence on game RNG.
            var s = game.Sounds;
            var ear = game.eyes.transform.position;
            if (tick % 8 == 0) s.Play(tick % 120 < 60 ? SfxId.Flute1P : SfxId.Flute3P);
            if (tick % 20 == 0) s.Play(SfxId.GrassStep);
            if (tick % 90 == 0) s.Play(SfxId.RollStart);
            if (tick % 90 == 33) s.Play(SfxId.RollUnfold);
            if (tick % 6 == 0)
            {
                for (int i = 0; i < 12; i++)
                {
                    var p = ear + new Vector3((i - 5) * .85f, 0, i + 1);
                    s.PlayAt(SfxId.Melee, p);
                    s.PlayAt(SfxId.Ranged, p);
                }
            }
            if (tick % 60 == 0)
            {
                for (int i = 0; i < 100; i++) s.Play(SfxId.DewXp);
                for (int i = 0; i < 50; i++) s.PlayAt(SfxId.InkSplash, ear + Vector3.right * (.2f * i + 2));
            }
            int t = tick % 120;
            int beat = t == 0 ? 0 : t == 18 ? 1 : t == 34 ? 2 : t == 47 ? 3 : -1;
            if (beat >= 0 || t == 58)
                for (int i = 5; i > 0; i--)
                {
                    var owner = new SfxOwner(this, i, tick / 120);
                    Vector3 p = ear + Vector3.forward * (3 * i);
                    if (beat >= 0) s.Warn(owner, beat, p, (58 - t) / (float)Rate);
                    else { s.StopWarning(owner); s.PlayAt(SfxId.BomberBlast, p); }
                }
            if (tick >= Warmup)
            {
                if (audioMemory.Valid) audioBytes = Math.Max(audioBytes, audioMemory.LastValue);
                if (clipMemory.Valid) clipBytes = Math.Max(clipBytes, clipMemory.LastValue);
                if (audioThread.Valid && audioThread.LastValue > 0)
                {
                    threadNs += audioThread.LastValue;
                    threadFrames++;
                }
                for (int c = 0; c < 2; c++)
                {
                    AudioListener.GetOutputData(samples, c);
                    for (int j = 0; j < samples.Length; j++)
                    {
                        float level = Mathf.Abs(samples[j]);
                        if (level >= 1f) over++;
                        if (level > peak) { peak = level; peakTick = tick; }
                    }
                }
            }
            tick++;
        }

        void Finish()
        {
            double elapsed = Time.realtimeSinceStartupAsDouble - start;
            BattleFrameTrace.Save("complete");
            using var writer = new StreamWriter(Path.Combine(directory, "sfx.txt"));
            writer.WriteLine($"off={off} elapsed={elapsed:F2} load_ms={runtime.LoadMilliseconds:F3} clip_bytes={sampleBytes} sampled_peak={peak:F5} peak_tick={peakTick} over={over}");
            writer.WriteLine($"audio_memory_peak_B={audioBytes} clip_memory_peak_B={clipBytes} audio_thread_frames={threadFrames} audio_thread_ns_sum={threadNs}");
            if (audioThread.Valid) audioThread.Dispose();
            if (clipMemory.Valid) clipMemory.Dispose();
            if (audioMemory.Valid) audioMemory.Dispose();
            foreach (var pool in runtime.Pools) writer.WriteLine($"{pool.group.id} peak={pool.Peak}/{pool.voices.Length}");
            int total = 0;
            foreach (var rule in runtime.Catalog.rules)
            {
                var counts = runtime.Stats[(int)rule.id];
                writer.WriteLine($"{rule.id} requests={counts.requests} starts={counts.started} missing={counts.missing}");
                if (rule.mode != SfxMode.Loop) total += counts.started;
            }
            Debug.Log($"SFX BENCHMARK complete off={off} starts={total} seconds={elapsed:F1} sampledPeak={peak:F4}");
            enabled = false;
            Application.Quit((total == 0) == off ? 0 : 1);
        }
    }
}
#endif
