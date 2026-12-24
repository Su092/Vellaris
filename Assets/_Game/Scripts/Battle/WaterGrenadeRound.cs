using UnityEngine;

namespace S.Battle
{
    public sealed class WaterGrenadeRound : InstrumentRound
    {
        [System.Serializable]
        public struct LandingPattern
        {
            [Range(1, 48)] public int count;
            [Min(.01f)] public float reach, height, dropRadius, crownHeight;
            [Min(0)] public int lobes;
        }

        [SerializeField] LandingPattern[] landingPatterns;
        internal LandingPattern PickLandingPattern()
        {
            if (landingPatterns != null && landingPatterns.Length > 0)
                return landingPatterns[Random.Range(0, landingPatterns.Length)];
            return new LandingPattern { count = 33, reach = 1f, height = .32f, dropRadius = .023f, crownHeight = 1f };
        }

        public Mesh landingCrown;
        public Mesh wallSpray;
        public Material waterMarks, crownFilm;
        public PhysicsMaterial contactMaterial;
        [Range(0f, 1f)] public float hardSpeedRetention = .5f;
        [Range(0f, 1f)] public float softSpeedRetention = .2f;
        [Min(0f)] public float gravityMultiplier = 1.35f;
    }
}
