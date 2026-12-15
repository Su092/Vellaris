using UnityEngine;

namespace S
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class SettingsAudioChannel : MonoBehaviour
    {
        [SerializeField] bool music;
        AudioSource source;
        float baseVolume;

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

        void Apply()
        {
            var s = GameSettings.Current;
            source.volume = baseVolume * (music ? s.music : s.sound) * .01f;
        }
    }
}
