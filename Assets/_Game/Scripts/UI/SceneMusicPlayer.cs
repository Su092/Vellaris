using S.Battle;
using S.Core.Balance;
using S.Infrastructure.Flow;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace S
{
    // Lives on the persistent player settings object. Only the active scene chooses music.
    internal sealed class SceneMusicPlayer : MonoBehaviour
    {
        const float CrossfadeSeconds = 1.35f;
        internal const string BossCue = "Boss";

        sealed class Voice
        {
            public readonly AudioSource Source;
            readonly SettingsAudioChannel channel;
            float phase;

            public Voice(Transform parent, string name)
            {
                var child = new GameObject(name);
                child.transform.SetParent(parent, false);
                Source = child.AddComponent<AudioSource>();
                Source.playOnAwake = false;
                Source.loop = true;
                Source.spatialBlend = 0f;
                Source.priority = 32;
                channel = child.AddComponent<SettingsAudioChannel>();
                channel.SetMusic(true);
                channel.SetFade(0f);
            }

            public void Fade(bool selected, float step)
            {
                if (!Source.clip) return;
                float next = Mathf.MoveTowards(phase, selected ? 1f : 0f, step);
                if (phase != next)
                {
                    phase = next;
                    channel.SetFade(Mathf.Sin(phase * Mathf.PI * .5f));
                }
                if (!selected && phase == 0f) Clear();
            }

            public void Clear()
            {
                Source.Stop();
                Source.clip = null;
                phase = 0f;
                channel.SetFade(0f);
            }
        }

        Voice a, b, target;
        ResourceRequest pending;
        string sceneCue, requested;
        BattleSession battle;

        internal static string CueFor(string sceneName)
        {
            switch (sceneName)
            {
                case SceneFlowService.StartMenuName: return "Menu";
                case SceneFlowService.StartRoomName: return "Lobby";
                case SceneFlowService.PracticeRangeName: return "Practice";
                default:
                    foreach (var id in GameDataCatalog.Current.MapPool)
                        if (sceneName == SceneFlowService.ArenaName(id)) return id;
                    return null;
            }
        }

        void Awake()
        {
            a = new Voice(transform, "Music A");
            b = new Voice(transform, "Music B");
        }

        void OnEnable()
        {
            SceneManager.activeSceneChanged += SceneChanged;
            SceneChanged(default, SceneManager.GetActiveScene());
        }

        void OnDisable()
        {
            SceneManager.activeSceneChanged -= SceneChanged;
            pending = null;
            target = null;
            requested = null;
            a.Clear();
            b.Clear();
        }

        void SceneChanged(Scene previous, Scene scene)
        {
            sceneCue = scene.IsValid() ? CueFor(scene.name) : null;
            battle = sceneCue != null && sceneCue.StartsWith("Map", System.StringComparison.Ordinal)
                ? FindAnyObjectByType<BattleSession>() : null;
            Request(sceneCue);
        }

        void Request(string cue)
        {
            if (cue == requested) return;
            requested = cue;
            pending = null;
            if (cue == null) target = null;
            else if (a.Source.clip && a.Source.clip.name == cue) target = a;
            else if (b.Source.clip && b.Source.clip.name == cue) target = b;
            else pending = Resources.LoadAsync<AudioClip>("Music/" + cue);
        }

        void Update()
        {
            var boss = battle ? battle.Boss : null;
            Request(boss && !boss.IsDead ? BossCue : sceneCue);

            // Keep the current loop playing while loading. A newer request supersedes the old one.
            if (pending != null && pending.isDone && (!a.Source.clip || !b.Source.clip))
            {
                var clip = pending.asset as AudioClip;
                pending = null;
                if (clip && clip.loadState != AudioDataLoadState.Failed)
                {
                    target = a.Source.clip ? b : a;
                    target.Source.clip = clip;
                    target.Source.Play();
                }
                else
                {
                    Debug.LogWarning("无法播放场景音乐 Music/" + requested);
                    target = null;
                }
            }

            // Finish a previous transition quickly if a third scene is already waiting.
            float seconds = pending != null && pending.isDone ? .2f : CrossfadeSeconds;
            float step = Mathf.Min(Time.unscaledDeltaTime, .1f) / seconds;
            a.Fade(target == a, step);
            b.Fade(target == b, step);
        }
    }
}
