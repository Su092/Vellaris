using System;
using System.Collections.Generic;
using S.Core;
using UnityEngine;

namespace S.Infrastructure.Scheduling
{
    internal sealed class BattleScheduler
    {
        public enum TaskKind : byte { RepeatVolley, RepeatLaserPulse }

        struct ScheduledTask
        {
            public TaskKind Kind;
            public Shot Shot;
            public Vector3 Origin, Direction;
            public float Interval, RemainingTime;
            public int RemainingCount;
            public bool Muzzle;
        }

        readonly List<ScheduledTask> tasks = new List<ScheduledTask>(16);
        readonly Action<Shot, Vector3, Vector3, bool> onRepeatVolley;
        readonly Action<Shot, Vector3, Vector3> onRepeatLaserPulse;

        public BattleScheduler(
            Action<Shot, Vector3, Vector3, bool> onRepeatVolley,
            Action<Shot, Vector3, Vector3> onRepeatLaserPulse)
        {
            this.onRepeatVolley = onRepeatVolley;
            this.onRepeatLaserPulse = onRepeatLaserPulse;
        }

        public void ScheduleReplay(in Shot shot, Vector3 origin, Vector3 dir)
        {
            tasks.Add(new ScheduledTask
            {
                Kind = TaskKind.RepeatVolley, Shot = shot, Origin = origin, Direction = dir,
                Muzzle = true, RemainingTime = shot.ReplayDelay, RemainingCount = 1
            });
        }

        public void ScheduleVolleyBurst(in Shot shot, Vector3 origin, Vector3 dir, bool muzzle, float interval = .08f)
        {
            if (shot.Burst <= 1) return;
            tasks.Add(new ScheduledTask
            {
                Kind = TaskKind.RepeatVolley, Shot = shot, Origin = origin, Direction = dir,
                Muzzle = muzzle, Interval = interval, RemainingTime = interval, RemainingCount = shot.Burst - 1
            });
        }

        public void ScheduleLaserBurst(in Shot shot, Vector3 origin, Vector3 dir, float interval = .08f, bool muzzle = false)
        {
            if (shot.Burst <= 1) return;
            tasks.Add(new ScheduledTask
            {
                Kind = TaskKind.RepeatLaserPulse, Muzzle = muzzle, Shot = shot, Origin = origin, Direction = dir,
                Interval = interval, RemainingTime = interval, RemainingCount = shot.Burst - 1
            });
        }

        public void CancelMuzzleBursts() => tasks.RemoveAll(t => t.Muzzle);

        public void Clear() => tasks.Clear();

        public void Tick(float dt, bool playing, bool finished)
        {
            if (finished) { tasks.Clear(); return; }
            if (!playing || dt <= 0f || tasks.Count == 0) return;

            for (int i = tasks.Count - 1; i >= 0; i--)
            {
                var t = tasks[i];
                t.RemainingTime -= dt;
                while (t.RemainingCount > 0 && t.RemainingTime <= 0f)
                {
                    t.RemainingCount--;
                    t.RemainingTime += t.Interval;
                    switch (t.Kind)
                    {
                        case TaskKind.RepeatVolley:
                            onRepeatVolley(t.Shot, t.Origin, t.Direction, t.Muzzle);
                            break;
                        case TaskKind.RepeatLaserPulse:
                            onRepeatLaserPulse(t.Shot, t.Origin, t.Direction);
                            break;
                    }
                }
                if (t.RemainingCount <= 0) tasks.RemoveAt(i);
                else tasks[i] = t;
            }
        }
    }
}
