using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    public sealed class SettingsValueSlide : MonoBehaviour
    {
        Text current, previous;
        float progress = 1f;
        float travel, previousStart;

        public void Bind(Text front, Text back)
        {
            current = front;
            previous = back;
        }

        public void Show(string value, int direction = 0)
        {
            if (direction != 0 && value == current.text) return;
            previous.text = current.text;
            previousStart = current.rectTransform.anchoredPosition.x;
            current.text = value;
            travel = direction * ((RectTransform)transform).rect.width;
            progress = direction == 0 ? 1f : 0f;
            Draw();
        }

        void Update()
        {
            if (progress >= 1f) return;
            progress = Mathf.Min(1f, progress + Time.unscaledDeltaTime / 0.22f);
            Draw();
        }

        void Draw()
        {
            float eased = 1f - Mathf.Pow(1f - progress, 3f);
            current.rectTransform.anchoredPosition = Vector2.right * (travel * (1f - eased));
            previous.rectTransform.anchoredPosition = Vector2.right * Mathf.Lerp(previousStart, -travel, eased);
            previous.enabled = progress < 1f;
        }
    }
}
