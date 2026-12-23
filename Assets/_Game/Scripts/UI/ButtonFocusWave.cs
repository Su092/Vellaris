using UnityEngine;

namespace S.UI
{
    internal struct ButtonFocusWave
    {
        public bool IsVisible => weight > 0f;
        bool focused;
        float weight;
        float compression;
        float velocity;
        float wave;

        float rimPhase, liquidPhase;

        public void StartFlow(float phase)
        {
            rimPhase = phase;
            liquidPhase = 1.2f - phase;
        }

        public void AdvanceFlow()
        {
            float dt = Time.unscaledDeltaTime;
            rimPhase = Mathf.Repeat(rimPhase + dt * (1.65f + 0.9f * weight), 2f * Mathf.PI);
            liquidPhase = Mathf.Repeat(liquidPhase + dt * (2.85f + 1.75f * weight), 2f * Mathf.PI);
        }

        public Vector3 DeformFlow(Vector3 position, Rect rect, bool liquid)
        {
            float dx = position.x - rect.center.x, dy = position.y - rect.center.y;
            float side = 2f * dx / Mathf.Max(1f, rect.width);
            float height = dy / Mathf.Max(1f, rect.height) + 0.5f;
            float pulse = compression * Mathf.Min(1f, 3f * weight);
            float rim = Mathf.Sin(rimPhase - 2.7f * side);
            float bend = (0.012f + 0.024f * weight) * rim;

            // Let the meniscus travel against the rim. Keep the base and ends close
            // to the glass, and share the spring so the liquid stays inside on press.
            if (liquid)
            {
                float crest = Mathf.Sin(liquidPhase + 3.8f * side);
                float depth = Mathf.Lerp(0.18f, 1f, height) * (1f - 0.72f * side * side);
                bend += depth * ((0.026f + 0.025f * weight) * crest - 0.014f * weight);
            }

            position.x += dx * (0.025f * weight + 0.24f * pulse);
            position.y += dy * (0.012f * rim - 0.72f * pulse)
                + rect.height * (bend + 0.12f * pulse * side);
            return position;
        }

        // The notch in the painted surface sits about a quarter of the way across.
        // Shift that part of the wave while pinning the side seams and base.
        public Vector3 DeformCardLiquid(Vector3 position, Rect rect, Vector2 notchOffset)
        {
            float side = (position.x - rect.center.x) * 2f / Mathf.Max(1f, rect.width);
            float height = Mathf.InverseLerp(rect.yMin, rect.yMax, position.y);
            float strength = Mathf.Clamp01(1f - side * side) * height;
            float crest = .72f * Mathf.Sin(liquidPhase + 4.2f * side)
                        + .28f * Mathf.Sin(rimPhase - 6.1f * side);
            float slosh = (.015f + .011f * weight) * crest - .10f * compression;
            float distance = 2f * side + 1f;
            float notch = Mathf.Clamp01(1f - distance * distance);
            position += (Vector3)notchOffset * (height * notch * notch);
            position.y += rect.height * strength * (slosh - .005f);
            return position;
        }

        public void SetFocus(bool value)
        {
            if (focused == value) return;
            focused = value;
            if (value) velocity = 4.8f;
        }

        public bool Advance()
        {
            if (!Application.isPlaying || (!focused && weight == 0f)) return false;
            float dt = Time.unscaledDeltaTime;
            weight = Mathf.MoveTowards(weight, focused ? 1f : 0f, dt / 0.16f);
            // Analytic damped spring, so a long frame cannot destabilise the rebound.
            const float frequency = 19f, damping = 5.7f;
            float sine = Mathf.Sin(frequency * dt), cosine = Mathf.Cos(frequency * dt);
            float decay = Mathf.Exp(-damping * dt);
            float amplitude = (velocity + damping * compression) / frequency;
            float next = decay * (compression * cosine + amplitude * sine);
            velocity = decay * frequency * (amplitude * cosine - compression * sine) - damping * next;
            compression = next;
            wave = Mathf.Repeat(wave + dt * 3.6f, 2f * Mathf.PI);
            if (weight == 0f) compression = velocity = wave = 0f;
            return true;
        }

        public Vector3 Deform(Vector3 position, Rect rect)
        {
            float dx = position.x - rect.center.x, dy = position.y - rect.center.y;
            float side = dx / Mathf.Max(1f, rect.width * 0.5f);
            float ripple = Mathf.Sin(wave - 2.4f * side);
            float swell = 0.055f * side + 0.055f * ripple;
            float bend = 0.055f * Mathf.Sin(2.1f * side + 0.6f) + 0.038f * ripple;
            float pulse = compression * Mathf.Min(1f, 3f * weight);
            position.x = rect.center.x + dx * (1f + 0.028f * weight + 0.28f * pulse);
            position.y = rect.center.y + dy * (1f + weight * swell - pulse * (1f - 0.35f * side))
                + rect.height * (weight * bend + 0.24f * pulse * side);
            return position;
        }
    }
}
