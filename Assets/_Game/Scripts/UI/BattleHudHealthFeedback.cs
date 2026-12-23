using UnityEngine;

namespace S.Battle.UI
{
    // The label and the solid damage fill show actual HP; only the lost segment lingers.
    internal sealed class BattleHudHealthFeedback
    {
        const float DamageHold = .10f, DamageDrain = .42f;
        const float HealFill = .17f, HealGlow = .32f;
        static readonly Color DamageFlash = new Color32(255, 233, 212, 255);
        static readonly Color DamageTint = new Color32(255, 116, 136, 255);
        static readonly Color HealTint = new Color32(120, 231, 204, 255);

        readonly BattleHudBar bar;
        readonly BattleDamageVignette edge;
        readonly Color idleColor;
        float target, from, trail, edgePeak, edgeFrom;
        double barStarted, edgeStarted;
        bool animating, damaged;

        internal BattleHudHealthFeedback(BattleHudBar bar, BattleDamageVignette edge = null)
        {
            this.bar = bar;
            this.edge = edge;
            idleColor = bar.FillColor;
            target = bar.Value;
        }

        internal void Snap(float normalized)
        {
            target = normalized;
            Clear();
        }

        internal void Clear()
        {
            animating = false;
            SetTrail(0, Color.clear);
            bar.SetValue(target);
            bar.Stir(0f);
            bar.FillColor = idleColor;
            if (edge) edge.SetOpacity(0f);
        }

        internal void Change(float normalized, double now)
        {
            if (normalized == target) return;
            float delta = normalized - target;
            damaged = delta < 0f;
            from = damaged ? Mathf.Max(target, trail) : bar.Value;
            if (damaged && edge)
            {
                edgeStarted = now;
                edgePeak = Mathf.Lerp(.72f, 1f, Mathf.InverseLerp(0f, .32f, target - normalized));
                edgeFrom = Mathf.Max(edge.Opacity, edgePeak * .65f);
                edgePeak = Mathf.Max(edgePeak, edgeFrom);
                edge.SetOpacity(edgeFrom);
            }
            target = normalized;
            barStarted = now;
            animating = true;
            DrawBar(0f);
            bar.Stir(delta);
        }

        internal void Tick(double now)
        {
            if (animating) DrawBar((float)(now - barStarted));
            if (!edge || edge.Opacity <= 0f) return;
            float age = (float)(now - edgeStarted);
            const float attack = .045f, duration = .39f;
            edge.SetOpacity(age < attack
                ? Mathf.SmoothStep(edgeFrom, edgePeak, age / attack)
                : edgePeak * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(attack, duration, age))));
        }

        void DrawBar(float age)
        {
            if (damaged)
            {
                bar.SetValue(target);
                float drain = Mathf.InverseLerp(DamageHold, DamageHold + DamageDrain, age);
                float tint = Mathf.InverseLerp(.035f, .23f, age);
                SetTrail(drain < 1f ? Mathf.SmoothStep(from, target, drain) : 0f,
                    Color.Lerp(DamageFlash, DamageTint, tint));
                bar.FillColor = Color.Lerp(DamageTint, idleColor, Mathf.Clamp01(age / .16f));
                animating = drain < 1f;
            }
            else
            {
                if (trail > 0f) SetTrail(0f, Color.clear);
                float rise = 1f - Mathf.Pow(1f - Mathf.Clamp01(age / HealFill), 3f);
                bar.SetValue(Mathf.Lerp(from, target, rise));
                bar.FillColor = Color.Lerp(HealTint, idleColor, Mathf.SmoothStep(0f, 1f, age / HealGlow));
                animating = age < HealGlow;
            }
        }

        void SetTrail(float value, Color tint)
        {
            trail = value;
            bar.SetDamageTrail(value, tint);
        }
    }
}
