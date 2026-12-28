using System;
using UnityEngine;

namespace S
{
    internal struct SfxStats
    {
        public int requests, started, merged, distant, muted, missing, rejected, stolen, peak, lastIndex;
    }

    internal readonly struct SfxOwner
    {
        readonly object actor;
        readonly int spawn, attack;

        internal SfxOwner(object actor, int spawn, int attack)
        {
            this.actor = actor;
            this.spawn = spawn;
            this.attack = attack;
        }

        internal bool Valid => actor != null;
        internal bool Same(in SfxOwner other) =>
            ReferenceEquals(actor, other.actor) && spawn == other.spawn && attack == other.attack;
    }

    internal struct SfxRequest
    {
        internal SfxRule rule;
        internal Vector3 position;
        internal float distanceSq, releaseTime;
        internal SfxOwner owner;
        internal int step;
    }

    // Each bus owns a fixed number of independent sources. No PlayOneShot stacking.
    internal sealed class SfxVoicePool
    {
        internal sealed class Voice
        {
            internal readonly AudioSource source;
            readonly SettingsAudioChannel channel;
            internal SfxRequest current;
            internal long order;
            float gain, from, target, progress, trim;
            internal int Frame { get; private set; }
            bool retiring;
            internal bool Active => current.rule != null;

            internal Voice(Transform parent, string name)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.volume = 1f;
                source.dopplerLevel = 0f;
                source.rolloffMode = AudioRolloffMode.Linear;
                channel = go.AddComponent<SettingsAudioChannel>();
                channel.SetMusic(false);
            }

            internal void Start(in SfxRequest request, AudioClip clip, float pitch, float mix, long serial)
            {
                if (Active) Stop();
                current = request;
                order = serial;
                Frame = Time.frameCount;
                trim = 1f;
                var rule = request.rule;
                bool spatial = rule.maxDistance > 0;
                source.transform.position = request.position;
                source.spatialBlend = spatial ? 1f : 0f;
                source.maxDistance = spatial ? rule.maxDistance : 500f;
                source.minDistance = spatial ? rule.minDistance : 1f;
                source.loop = rule.mode == SfxMode.Loop;
                source.priority = rule.priority;
                source.pitch = pitch;
                source.clip = clip;
                retiring = false;
                gain = source.loop ? 0f : mix;
                channel.SetFade(rule.gain * gain);
                Fade(mix, false);
                source.Play();
            }

            internal void Trim(float scale)
            {
                trim = scale;
                channel.SetFade(gain * current.rule.gain * trim);
            }

            internal void Fade(float mix, bool stop)
            {
                if (!Active || retiring) return;
                retiring = stop;
                from = gain;
                target = stop ? 0f : mix;
                progress = target == from ? 1f : 0f;
            }

            internal void Tick(float advance)
            {
                if (!Active) return;
                if (!source.loop && !source.isPlaying) { Stop(); return; }
                if (progress < 1f)
                {
                    progress = Mathf.Min(1f, progress + advance);
                    gain = Mathf.Lerp(from, target, progress);
                    channel.SetFade(current.rule.gain * gain * trim);
                }
                if (retiring && progress >= 1f) Stop();
            }

            internal void Stop()
            {
                if (!Active) return;
                source.Stop();
                source.clip = null;
                source.loop = false;
                source.pitch = 1f;
                source.spatialBlend = 0f;
                source.priority = 128;
                source.minDistance = 1f;
                source.maxDistance = 500f;
                source.transform.localPosition = Vector3.zero;
                channel.SetFade(0f);
                current = default;
                order = 0;
                Frame = 0;
                trim = 1f;
                gain = from = target = progress = 0f;
                retiring = false;
            }

            internal bool CanReplace(in SfxRequest incoming, bool danger) =>
                retiring || Compare(incoming, current, danger) <= 0;

            internal bool WeakerThan(Voice other, bool danger)
            {
                if (other == null) return true;
                if (retiring != other.retiring) return retiring;
                int c = Compare(current, other.current, danger);
                return c > 0 || c == 0 && order < other.order;
            }

            // Negative means a should be heard first.
            static int Compare(in SfxRequest a, in SfxRequest b, bool danger)
            {
                int d = a.distanceSq.CompareTo(b.distanceSq);
                if (danger && d != 0) return d;
                int p = a.rule.priority.CompareTo(b.rule.priority);
                if (p != 0) return p;
                return danger ? a.releaseTime.CompareTo(b.releaseTime) : d;
            }
        }

        internal readonly SfxGroup group;
        internal readonly Voice[] voices;
        internal float Mix { get; private set; }
        internal int Peak { get; private set; }
        long serial;

        internal SfxVoicePool(Transform root, SfxGroup config)
        {
            group = config;
            Mix = group.playGain;
            voices = new Voice[group.capacity];
            for (int i = 0; i < voices.Length; i++)
                voices[i] = new Voice(root, $"SFX {group.id} {i + 1}");
        }

        internal void Transition(float mix, bool stop)
        {
            Mix = mix;
            foreach (var voice in voices) voice.Fade(mix, stop);
        }

        internal void StopAll()
        {
            foreach (var voice in voices) voice.Stop();
            Peak = 0;
        }

        internal void Cancel(SfxId id, in SfxOwner owner, bool fade)
        {
            foreach (var voice in voices)
            {
                if (!voice.Active || voice.current.rule.id != id || !voice.current.owner.Same(owner)) continue;
                if (fade) voice.Fade(0, true);
                else voice.Stop();
            }
        }

        internal void Tick(float dt)
        {
            float step = group.fadeSec <= 0 ? 1f : dt / group.fadeSec;
            foreach (var voice in voices) voice.Tick(step);
        }

        // Simultaneous, identical warning beats and blasts sum coherently. Preserve each
        // emitter's 3D position while limiting that transient to the level of a single clip.
        void SharePeak(Voice latest)
        {
            bool SameTransient(Voice v) => v.Active && v.Frame == latest.Frame &&
                v.current.rule == latest.current.rule && v.current.step == latest.current.step;
            int count = 0;
            foreach (var v in voices) if (SameTransient(v)) count++;
            if (count < 2) return;
            foreach (var v in voices) if (SameTransient(v)) v.Trim(1f / count);
        }

        internal bool Start(in SfxRequest request, AudioClip clip, float pitch, Vector3 listener, SfxStats[] stats)
        {
            var rule = request.rule;
            Voice free = null, weakest = null, same = null;
            bool danger = group.id == SfxBus.Danger;
            int total = 0, count = 0;
            foreach (var voice in voices)
            {
                if (!voice.Active) { free ??= voice; continue; }
                if (voice.current.rule.maxDistance > 0)
                    voice.current.distanceSq = (voice.current.position - listener).sqrMagnitude;
                total++;
                if (voice.WeakerThan(weakest, danger)) weakest = voice;
                // Both camera perspectives share a single firing budget.
                if (voice.current.rule.eventId != rule.eventId) continue;
                count++;
                if (voice.WeakerThan(same, danger)) same = voice;
            }

            var slot = count >= rule.maxVoices ? same : free ?? weakest;
            if (slot == null || slot.Active && !slot.CanReplace(request, danger)) return false;
            if (slot.Active)
            {
                stats[(int)slot.current.rule.id].stolen++;
                if (slot.current.rule.eventId == rule.eventId) count--;
            }
            else total++;
            slot.Start(request, clip, pitch, Mix, ++serial);
            if (danger) SharePeak(slot);
            Peak = Math.Max(Peak, total);
            ref var s = ref stats[(int)rule.id];
            s.peak = Math.Max(s.peak, count + 1);
            return true;
        }
    }
}
