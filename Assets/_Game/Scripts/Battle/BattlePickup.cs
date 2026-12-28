using UnityEngine;

namespace S.Battle
{
    public sealed class BattlePickup : FloatingBattlePickup
    {
        int xp;
        internal int Amount => xp;

        public static void Drop(BattleSession owner, Vector3 position, int amount)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.Drop);
#endif
            var pickup = owner.Crystals.Get();
            pickup.xp = amount;
            pickup.Place(owner, position);
        }

        protected override void CollectAndRelease()
        {
            Session.Collect(xp);
            if (Session.Playing) Session.Sounds.Play(SfxId.DewXp);
            Session.Crystals.Release(this);
        }
    }
}
