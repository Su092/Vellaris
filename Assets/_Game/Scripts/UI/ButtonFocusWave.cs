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
