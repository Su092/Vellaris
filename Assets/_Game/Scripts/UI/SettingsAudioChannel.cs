using UnityEngine;

namespace S
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class SettingsAudioChannel : MonoBehaviour
    {
        [SerializeField] bool music;
        AudioSource source;
        float baseVolume;
        float fade = 1f;

        void Awake()
        {
            source = GetComponent<AudioSource>();
            baseVolume = source.volume;
        }

        void OnEnable()
        {
            GameSettings.Changed += Apply;
            Apply();
        }

        void OnDisable()
        {
            GameSettings.Changed -= Apply;
            source.volume = baseVolume;
        }

        public void SetMusic(bool value)
        {
            music = value;
            if (isActiveAndEnabled) Apply();
        }

        internal void SetFade(float value)
        {
            fade = Mathf.Clamp01(value);
            if (isActiveAndEnabled) Apply();
        }

        void Apply()
        {
            var s = GameSettings.Current;
            source.volume = baseVolume * fade * (music ? s.music : s.sound) * .01f;
        }
    }
}
