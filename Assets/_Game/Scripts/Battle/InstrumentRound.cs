using UnityEngine;

namespace S.Battle
{
    public enum InstrumentPattern { Grenade, Focus, Horn, Seed, Bell, WaterDrop }

    [CreateAssetMenu(menuName = "S/Battle/Instrument round")]
    public class InstrumentRound : ScriptableObject
    {
        public InstrumentPattern pattern;
        internal S.Core.Part CorePart => pattern switch
        {
            InstrumentPattern.WaterDrop => S.Core.Part.DewCore,
            InstrumentPattern.Grenade => S.Core.Part.GrenadeCore,
            InstrumentPattern.Focus => S.Core.Part.FocusCore,
            InstrumentPattern.Seed => S.Core.Part.SeedCore,
            InstrumentPattern.Horn => S.Core.Part.HornCore,
            _ => throw new System.ArgumentOutOfRangeException(nameof(pattern))
        };
        public S.Core.AmmoTags Tags => pattern switch
        {
            InstrumentPattern.WaterDrop or InstrumentPattern.Seed => S.Core.AmmoTags.Body,
            InstrumentPattern.Grenade => S.Core.AmmoTags.Projectile,
            InstrumentPattern.Focus => S.Core.AmmoTags.Laser,
            InstrumentPattern.Bell or InstrumentPattern.Horn => S.Core.AmmoTags.Sound,
            _ => S.Core.AmmoTags.None
        };
        public Mesh flight, impact;
        public WaterDropRound sharedWaterImpact;

        internal void ImpactAt(BattleSession owner, S.Core.Shot shot, RaycastHit hit, Vector3 incoming)
        {
            if (pattern == InstrumentPattern.Horn)
            {
                // Cover between the player and muzzle: no wave was launched.
                owner.InstrumentImpacts.Get().PlayHornBreak(owner, this, hit.point, hit.normal, .16f);
                return;
            }
            if (sharedWaterImpact)
                sharedWaterImpact.Splash(owner, hit, incoming, shot.Radius, owner.white, impactSize);
            else
                InstrumentProjectile.Burst(owner, this, shot, hit.point, hit.normal);
        }
        [Min(.01f)] public float cadence = 1f, speed = 1f, damage = 1f, range = 1f;
        [Min(.001f)] public float size = .1f, impactSize = .4f;
    }
}
