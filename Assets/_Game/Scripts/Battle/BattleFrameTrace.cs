#if UNITY_EDITOR || BATTLE_FRAME_TRACE
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using Unity.Profiling;

namespace S.Battle
{
    internal enum FrameTask { Spawn, Shot, Hit, Death, Drop, OrbCreate, DeathPose, InkBuild, InkDeform, Retire, Collect, InkFootprints, InkMesh, InkSurface, EnemyAI, MoveEnemy, LivePose, ProjectileStep, GrassSubmit, HudGUI, Audio }

    // Main-thread intervals are inclusive; nested intervals must not be added together.
    internal static class BattleFrameTrace
    {
        internal static bool Active { get; private set; }
        internal static string Mode { get; private set; }
        const int Capacity = 65536;
        const int Tasks = (int)FrameTask.Audio + 1;
        struct Cell { public long ticks; public int calls; }
        static long[] audioBytes;
        static int[] audioAllocations;
        static ProfilerRecorder audioRecorder;
        static bool recordAudioAllocations;

        struct Frame
        {
            public int number, cycle, kills, alive, dying, collections;
            public long start, elapsed, allocated, systemClock;
            public float x, z;
            public FrameTiming engine;
        }

        static Frame[] frames;
        static Cell[,] cells;
        static readonly FrameTiming[] Timing = new FrameTiming[1];
        static int index, baseCollections;
        static long baseAllocated;
        static bool hasAllocationCounter;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [DllImport("kernel32.dll")]
        static extern bool QueryPerformanceCounter(out long value);
#endif
        static string directory, environment;
        static readonly CultureInfo CI = CultureInfo.InvariantCulture;

        internal readonly struct Span : IDisposable
        {
            readonly long start, allocationStart;
            readonly FrameTask task;
            internal Span(FrameTask task, bool measure = true)
            {
                this.task = task;
                if (measure && Active && index >= 0 && task == FrameTask.Audio && recordAudioAllocations)
                {
                    audioRecorder.Reset();
                    audioRecorder.Start();
                }
                start = measure && Active && index >= 0 ? Stopwatch.GetTimestamp() : 0;
                allocationStart = start != 0 && task == FrameTask.Audio && hasAllocationCounter
                    ? GC.GetAllocatedBytesForCurrentThread() : -1;
            }
            public void Dispose()
            {
                if (start == 0 || !Active) return;
                ref var cell = ref cells[index, (int)task];
                cell.ticks += Stopwatch.GetTimestamp() - start;
                cell.calls++;
                if (allocationStart >= 0)
                    audioBytes[index] += GC.GetAllocatedBytesForCurrentThread() - allocationStart;
                else if (task == FrameTask.Audio && recordAudioAllocations)
                {
                    audioRecorder.Stop();
                    // GC.Alloc is a marker. Its Value need not represent bytes.
                    audioAllocations[index] += audioRecorder.Count;
                }
            }
        }

        internal static void Start(string mode, string output)
        {
            Directory.CreateDirectory(output);
            frames = new Frame[Capacity];
            audioBytes = new long[Capacity];
            audioAllocations = new int[Capacity];
            cells = new Cell[Capacity, Tasks];
            Mode = mode;
            directory = output;
            index = -1;
            // Mono may expose a GC byte counter that always returns 0. Probe before trusting it.
            audioRecorder = new ProfilerRecorder(ProfilerCategory.Memory, "GC.Alloc", 256,
                ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
            if (audioRecorder.Valid) audioRecorder.Start();
            long before = GC.GetAllocatedBytesForCurrentThread();
            var probe = new byte[4096];
            hasAllocationCounter = GC.GetAllocatedBytesForCurrentThread() - before >= probe.Length;
            GC.KeepAlive(probe);
            if (audioRecorder.Valid) audioRecorder.Stop();
            recordAudioAllocations = !hasAllocationCounter && audioRecorder.Valid && audioRecorder.Count > 0;
            environment = $"mode={mode}\nunity={Application.unityVersion}\neditor={Application.isEditor}\n" +
                $"gpu={SystemInfo.graphicsDeviceName}\napi={SystemInfo.graphicsDeviceType}\ncpu={SystemInfo.processorType}\n" +
                $"resolution={Screen.width}x{Screen.height}\nquality={QualitySettings.names[QualitySettings.GetQualityLevel()]}\n" +
                $"vsync={QualitySettings.vSyncCount}\ntarget_fps={Application.targetFrameRate}\n" +
                $"allocation_counter={hasAllocationCounter}\nstopwatch_hz={Stopwatch.Frequency}\nengine_timing={FrameTimingManager.IsFeatureEnabled()}\nengine_cpu_timer_hz={FrameTimingManager.GetCpuTimerFrequency()}\n";
            environment += $"audio_alloc_recorder={recordAudioAllocations}\n";
            environment += "hud_hidden=" + (Array.IndexOf(Environment.GetCommandLineArgs(), "-traceHideHud") >= 0) + "\n";
            Active = true;
        }

        // The interval ending at this Update belongs to the events in the preceding row.
        internal static bool BeginFrame(int cycle, BattleSession session, int alive, int dying)
        {
            long now = Stopwatch.GetTimestamp();
            long allocated = hasAllocationCounter ? GC.GetAllocatedBytesForCurrentThread() : 0;
            int gc = GC.CollectionCount(0);
            if (index >= 0)
            {
                frames[index].elapsed = now - frames[index].start;
                frames[index].allocated = hasAllocationCounter ? allocated - baseAllocated : -1;
                frames[index].collections = gc - baseCollections;
                frames[index].kills = session.Kills;
            }
            if (index + 1 == Capacity) return false;
            index++;
            var pos = session.transform.position;
            frames[index] = new Frame { number = Time.frameCount, start = now, cycle = cycle,
                x = pos.x, z = pos.z, alive = alive, dying = dying };
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            QueryPerformanceCounter(out frames[index].systemClock);
#endif
            if (FrameTimingManager.GetLatestTimings(1, Timing) != 0) frames[index].engine = Timing[0];
            FrameTimingManager.CaptureFrameTimings();
            baseAllocated = allocated;
            baseCollections = gc;
            return true;
        }

        internal static void Save(string outcome)
        {
            Active = false;
            string[] names = Enum.GetNames(typeof(FrameTask));
            using (var csv = new StreamWriter(Path.Combine(directory,"frames.csv")))
            using (var gpu = new StreamWriter(Path.Combine(directory,"engine.csv")))
            {
                csv.Write("frame,cycle,update_start_ticks,windows_qpc,t_s,wall_ms,fps,kills,alive,dying,x,z,main_alloc_B,gc0");
                foreach (string name in names) csv.Write($",{name}_n,{name}_ms");
                csv.WriteLine(",Audio_alloc_B,Audio_gc_events");
                gpu.WriteLine("observed_at_frame,engine_start_timestamp,cpu_frame_ms,main_ms,present_wait_ms,render_thread_ms,gpu_ms");
                ulong previous = 0;
                for (int i = 0; i <= index; ++i)
                {
                    var r = frames[i];
                    if (r.elapsed <= 0) continue;
                    double ms = r.elapsed * 1000d / Stopwatch.Frequency;
                    csv.Write(string.Format(CI,"{0},{1},{2},{3},{4:F6},{5:F4},{6:F1},{7},{8},{9},{10:F3},{11:F3},{12},{13}",
                        r.number,r.cycle,r.start,r.systemClock,(r.start-frames[0].start)/(double)Stopwatch.Frequency,ms,1000/ms,
                        r.kills,r.alive,r.dying,r.x,r.z,r.allocated,r.collections));
                    for (int j = 0; j < Tasks; j++)
                        csv.Write(string.Format(CI,",{0},{1:F4}",cells[i,j].calls,cells[i,j].ticks*1000d/Stopwatch.Frequency));
                    int events = recordAudioAllocations ? audioAllocations[i] : -1;
                    long bytes = hasAllocationCounter ? audioBytes[i] : events == 0 ? 0 : -1;
                    csv.WriteLine($",{bytes},{events}");
                    var e = r.engine;
                    if (e.frameStartTimestamp == 0 || e.frameStartTimestamp == previous) continue;
                    previous = e.frameStartTimestamp;
                    gpu.WriteLine(string.Format(CI,"{0},{1},{2:F4},{3:F4},{4:F4},{5:F4},{6:F4}",
                        r.number,previous,e.cpuFrameTime,e.cpuMainThreadFrameTime,e.cpuMainThreadPresentWaitTime,
                        e.cpuRenderThreadFrameTime,e.gpuFrameTime));
                }
            }
            File.WriteAllText(Path.Combine(directory,"run.txt"),environment+"outcome="+outcome+"\n");
            frames = null;
            if (audioRecorder.Valid) audioRecorder.Dispose();
            audioBytes = null;
            audioAllocations = null;
            cells = null;
            Mode = null;
        }
    }
}
#endif
