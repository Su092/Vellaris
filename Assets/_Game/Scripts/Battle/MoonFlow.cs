using System;
using UnityEngine;

namespace S.Battle
{
    // Two phase-shifted shapes form each travelling wave. Time stays
    // continuous through stops, attacks and hit reactions.
    internal sealed class MoonFlow
    {
        internal static readonly string[] Channels =
        {
            "MistRoll", "MistRollQuarter", "MistRipple", "MistRippleQuarter",
            "GhostTail", "GhostTailQuarter", "GhostTrail", "MistClearance"
        };

        readonly SkinnedMeshRenderer skin;
        readonly int[] shapes = new int[Channels.Length];
        float roll, ripple, tail, trail, gain;

        internal MoonFlow(SkinnedMeshRenderer skin)
        {
            this.skin = skin;
            for (int k = 0; k < shapes.Length; k++)
            {
                shapes[k] = skin.sharedMesh.GetBlendShapeIndex(Channels[k]);
                if (shapes[k] < 0)
                    throw new InvalidOperationException("Reimport TwinMoon, missing " + Channels[k]);
            }
        }

        internal void Reset(float phase)
        {
            roll = phase;
            ripple = Mathf.Repeat(.38f - phase, 1f);
            tail = Mathf.Repeat(.17f + phase, 1f);
            trail = 0f;
            gain = .30f;
            Apply(0f);
        }

        internal void Advance(float dt, float run, float strike, float flinch)
        {
            roll = Mathf.Repeat(roll + dt * (.56f + .24f * run + .42f * strike), 1f);
            ripple = Mathf.Repeat(ripple + dt * (.93f + .31f * run + .52f * flinch), 1f);
            tail = Mathf.Repeat(tail + dt * (.74f + .26f * run + .33f * strike), 1f);
            trail = Mathf.Lerp(trail, .08f + .25f * run + .12f * strike, 1f - Mathf.Exp(-6f * dt));
            gain = Mathf.Lerp(gain, .30f + .04f * run + .04f * strike + .03f * flinch, 1f - Mathf.Exp(-10f * dt));
            Apply(1f);
        }

        internal void Apply(float fade, float elapsed = 0f)
        {
            void Wave(int start, float phase, float amplitude)
            {
                float angle = 2f * Mathf.PI * phase;
                skin.SetBlendShapeWeight(shapes[start], Mathf.Cos(angle) * amplitude * fade * 100f);
                skin.SetBlendShapeWeight(shapes[start + 1], Mathf.Sin(angle) * amplitude * fade * 100f);
            }
            Wave(0, roll + .56f * elapsed, gain);
            Wave(2, ripple + .93f * elapsed, gain);
            Wave(4, tail + .74f * elapsed, .48f - .08f * trail);
            skin.SetBlendShapeWeight(shapes[7], 55f * fade);
            skin.SetBlendShapeWeight(shapes[6], 100f * trail * fade);
        }
    }
}
