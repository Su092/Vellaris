using UnityEngine;

namespace S
{
    [RequireComponent(typeof(Camera))]
    internal sealed class SettingsColorGrade : MonoBehaviour
    {
        Material grade;

        void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (!grade)
            {
                var shader = Resources.Load<Shader>("SettingsColorGrade");
                if (!shader || !shader.isSupported) { Graphics.Blit(source, destination); return; }
                grade = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            var settings = GameSettings.Current;
            grade.SetFloat("_Exponent", Mathf.Pow(2f, -settings.gamma * .01f));
            grade.SetFloat("_Saturation", settings.eyeCare ? .6f : 1f);
            Graphics.Blit(source, destination, grade);
        }

        void OnDisable()
        {
            if (grade) Destroy(grade);
        }
    }
}
