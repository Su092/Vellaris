using System;
using UnityEngine;

namespace S
{
    // Stable indices in the generated catalog. Append new ids, then rebuild the catalog.
    internal enum SfxId
    {
        GrassLoop, Flute1P, Flute3P, RollStart, RollUnfold, GrassStep,
        BomberBlast, BomberWarn, InkSplash, Melee, Ranged, DewXp,
        LevelUp, CardFly, CardExit, CardReveal, CardSelect
    }

    internal enum SfxBus { Player, World, Danger, UI, Ambience }
    internal enum SfxMode { Single, Variant, Sequence, Loop }

    [Serializable]
    internal sealed class SfxGroup
    {
        public SfxBus id;
        public int capacity;
        public float playGain, overlayGain, resultGain, fadeSec;
    }

    [Serializable]
    internal sealed class SfxRule
    {
        public SfxId id;
        public string eventId, selector;
        public SfxMode mode;
        public SfxBus bus;
        public int priority, maxVoices;
        public float gain, pitchMin, pitchMax, minDistance, maxDistance, cooldownSec;
        public float[] markers;
        public AudioClip[] clips;
    }

    // Direct references keep the original WAVs in Res/Audio and include them in the player.
    internal sealed class SfxCatalog : ScriptableObject
    {
        internal const int Version = 1;
        public int version;
        public string fingerprint;
        public SfxGroup[] groups;
        public SfxRule[] rules;
    }
}
