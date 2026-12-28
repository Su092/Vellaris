using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace S
{
    // Applies saved preferences even when a scene is launched directly.
    internal sealed class SettingsRuntime : MonoBehaviour
    {
        float nextRefresh;
        int lastTextSize = 100;

        internal static void Startup()
        {
            var host = new GameObject("Player settings");
            DontDestroyOnLoad(host);
            host.AddComponent<SettingsRuntime>();
            host.AddComponent<SceneMusicPlayer>();
            host.AddComponent<SfxRuntime>();
        }

        void OnEnable()
        {
            SceneManager.sceneLoaded += SceneLoaded;
            GameSettings.Changed += Apply;
            Apply();
        }

        void OnDisable()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            GameSettings.Changed -= Apply;
            Shader.SetGlobalFloat("_GameFxFade", 0f);
        }

        void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            foreach (var source in FindObjectsByType<AudioSource>(FindObjectsInactive.Include))
                if (!source.TryGetComponent<SettingsAudioChannel>(out _))
                    source.gameObject.AddComponent<SettingsAudioChannel>();
            Apply();
        }

        void Apply()
        {
            var settings = GameSettings.Current;
            Shader.SetGlobalFloat("_GameFxFade", 1f - settings.effects * .01f);
            OnApplicationFocus(Application.isFocused);
            var camera = Camera.main;
            if (camera)
            {
                bool grading = settings.gamma != 0 || settings.eyeCare;
                if (!camera.TryGetComponent<SettingsColorGrade>(out var grade) && grading)
                    grade = camera.gameObject.AddComponent<SettingsColorGrade>();
                if (grade) grade.enabled = grading;
                if (!camera.GetComponent<AudioListener>() && !FindAnyObjectByType<AudioListener>())
                    camera.gameObject.AddComponent<AudioListener>();
            }
            if (lastTextSize != 100 || settings.textSize != 100) RefreshText();
            lastTextSize = settings.textSize;
        }

        void OnApplicationFocus(bool focused)
        {
            var s = GameSettings.Current;
            AudioListener.volume = !focused && s.muteInBackground ? 0f : s.master * .01f;
        }

        void LateUpdate()
        {
            // Menus and HUD labels are also created lazily after scene load.
            if (lastTextSize == 100 || Time.unscaledTime < nextRefresh) return;
            RefreshText();
        }

        void RefreshText()
        {
            nextRefresh = Time.unscaledTime + .35f;
            int scale = GameSettings.Current.textSize;
            foreach (var label in FindObjectsByType<Text>(FindObjectsInactive.Include))
            {
                if (!label.TryGetComponent<SettingsTextSize>(out var sizing))
                {
                    if (scale == 100) continue;
                    sizing = label.gameObject.AddComponent<SettingsTextSize>();
                }
                sizing.Apply(label, scale);
            }
        }
    }
}
