using S.Battle;
using S.Infrastructure.Flow;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace S
{
    // One handle per battle. A late callback from a previous map cannot affect the new one.
    internal sealed class Sfx
    {
        SfxRuntime runtime;
        object lastOffers;
        internal bool Meadow { get; private set; }
        bool Active => runtime && runtime.Session == this;

        internal void Prepare()
        {
            runtime = SfxRuntime.Instance;
            if (runtime) runtime.Prepare();
        }

        internal void Begin(Scene scene, bool practice, ScreenState screen)
        {
            Meadow = !practice && scene.name == SceneFlowService.ArenaMap01Name;
            if (runtime) runtime.Begin(this, scene, Meadow, screen);
        }

        internal void End()
        {
            if (runtime) runtime.End(this);
            runtime = null;
            lastOffers = null;
        }

        internal void Transition(ScreenState screen)
        {
            if (Active) runtime.Transition(screen);
        }

        internal void Fire(string weaponKey, bool thirdPerson)
        {
            if (!Active || string.IsNullOrEmpty(weaponKey)) return;
            var id = thirdPerson ? SfxId.Flute3P : SfxId.Flute1P;
            var selector = runtime.Catalog.rules[(int)id]?.selector;
            if (selector != null && selector.Length == weaponKey.Length + 3 &&
                selector.StartsWith(weaponKey, System.StringComparison.Ordinal))
                runtime.Request(id);
        }

        internal void Play(SfxId id, int step = 0)
        {
            if (Active) runtime.Request(id, step: step);
        }

        internal void PlayAt(SfxId id, Vector3 position)
        {
            if (Active) runtime.Request(id, position);
        }

        internal bool MarkOffers(object offers)
        {
            if (ReferenceEquals(lastOffers, offers)) return false;
            lastOffers = offers;
            return true;
        }

        internal void EndReveal()
        {
            if (Active) runtime.Cancel(SfxId.CardReveal, default, true);
        }

        internal void StopWarning(in SfxOwner owner)
        {
            if (owner.Valid && Active) runtime.Cancel(SfxId.BomberWarn, owner);
        }

        internal float[] WarningTimes => runtime && runtime.Catalog ?
            runtime.Catalog.rules[(int)SfxId.BomberWarn]?.markers : null;

        internal void Warn(in SfxOwner owner, int step, Vector3 position, float remaining)
        {
            if (!Active) return;
            StopWarning(owner);
            runtime.Request(SfxId.BomberWarn, position, step, owner, Time.time + remaining);
        }
    }

    // Driven by the same attack clock as Impact. Hit recovery and freeze don't advance it.
    internal struct BomberWarning
    {
        int sequence, next;
        SfxOwner owner;
        float[] times;

        internal void Begin(Sfx sounds, BattleEnemy actor, float release, float restoredAge = -1f)
        {
            Cancel(sounds);
            times = sounds.WarningTimes;
            if (times == null || release <= 0f) return;
            owner = new SfxOwner(actor, actor.SpawnVersion, ++sequence);
            next = 0;
            if (restoredAge >= 0f) Advance(restoredAge, release);
            else Tick(sounds, actor, 0f, release);
        }

        int Advance(float age, float release)
        {
            int start = next;
            while (next < times.Length && age >= times[next] * release) next++;
            return next > start ? next - 1 : -1;
        }

        internal void Tick(Sfx sounds, BattleEnemy actor, float age, float release)
        {
            if (times == null || age >= release) return;
            int step = Advance(age, release);
            if (step >= 0) sounds.Warn(owner, step, actor.Aim, release - age);
        }

        internal void Cancel(Sfx sounds)
        {
            if (times == null) return;
            sounds.StopWarning(owner);
            times = null;
            owner = default;
        }
    }
}
