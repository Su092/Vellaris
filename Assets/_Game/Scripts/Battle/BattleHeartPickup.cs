using S.Core;
using UnityEngine;

namespace S.Battle
{
    public sealed class BattleHeartPickup : FloatingBattlePickup
    {
        protected override bool CanCollect => Session.CanHeal && Session.Hp < PlayerDef.MaxHp;

        internal static void Drop(BattleSession owner, Vector3 position)
        {
            var heart = owner.Hearts.Get();
            heart.Place(owner, position);
            var facing = owner.transform.position - position;
            facing.y = 0f;
            heart.transform.rotation = facing.sqrMagnitude > .0001f ? Quaternion.LookRotation(facing) : Quaternion.identity;
        }

        protected override void CollectAndRelease()
        {
            Session.CollectHeart();
            Session.Hearts.Release(this);
        }
    }
}
