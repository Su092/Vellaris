using System;
using System.Collections.Generic;
using S.Core;
using UnityEngine;

namespace S.Infrastructure.Scheduling
{
    internal sealed class BattleScheduler
    {
        public enum TaskKind : byte { RepeatVolley, RepeatLaserPulse, GravityRainStep }

        struct ScheduledTask
        {
            public TaskKind Kind;
            public Shot Shot;
            public Vector3 Origin, Direction;
            public float Interval, RemainingTime, Phase;
            public int RemainingCount, TotalCount, NextIndex;
            public bool Muzzle;
        }

        readonly List<ScheduledTask> tasks = new List<ScheduledTask>(16);
        readonly Action<Shot, Vector3, Vector3, bool> onRepeatVolley;
        readonly Action<Shot, Vector3, Vector3> onRepeatLaserPulse;
        readonly Action<Shot, Vector3, float, int, int> onGravityRainStep;

        public BattleScheduler(
            Action<Shot, Vector3, Vector3, bool> onRepeatVolley,
            Action<Shot, Vector3, Vector3> onRepeatLaserPulse,
            Action<Shot, Vector3, float, int, int> onGravityRainStep)
        {
            this.onRepeatVolley = onRepeatVolley;
            this.onRepeatLaserPulse = onRepeatLaserPulse;
            this.onGravityRainStep = onGravityRainStep;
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

        public void ScheduleLaserBurst(in Shot shot, Vector3 origin, Vector3 dir, float interval = .08f)
        {
            if (shot.Burst <= 1) return;
            tasks.Add(new ScheduledTask
            {
                Kind = TaskKind.RepeatLaserPulse, Shot = shot, Origin = origin, Direction = dir,
                Interval = interval, RemainingTime = interval, RemainingCount = shot.Burst - 1
            });
        }

        public void ScheduleGravityRain(Shot singleBurstShot, Vector3 center, float phase, int totalCount, float interval = .08f)
        {
            if (totalCount <= 0) return;
            onGravityRainStep(singleBurstShot, center, phase, 0, totalCount);
            if (totalCount <= 1) return;
            tasks.Add(new ScheduledTask
            {
                Kind = TaskKind.GravityRainStep, Shot = singleBurstShot, Origin = center, Phase = phase,
                Interval = interval, RemainingTime = interval, RemainingCount = totalCount - 1,
                TotalCount = totalCount, NextIndex = 1
            });
        }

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
                        case TaskKind.GravityRainStep:
                            onGravityRainStep(t.Shot, t.Origin, t.Phase, t.NextIndex++, t.TotalCount);
                            break;
                    }
                }
                if (t.RemainingCount <= 0) tasks.RemoveAt(i);
                else tasks[i] = t;
            }
        }
    }
}
