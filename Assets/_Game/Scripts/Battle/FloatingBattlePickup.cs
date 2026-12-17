using UnityEngine;

namespace S.Battle
{
    public abstract class FloatingBattlePickup : MonoBehaviour
    {
        protected BattleSession Session { get; private set; }
        Vector3 hoverCentre;
        float phase;
        bool attracted;
        // A pulse affects exactly the items already on the ground, even across a level-up pause.
        int placedAtPulse;
        protected bool PulledByMagnet => placedAtPulse != Session.MagnetPulse;

        [System.Serializable]
        internal struct Snapshot
        {
            public Vector3 position;
            public int xp;
            public bool magnet, pulled;
        }

        internal Snapshot Capture() => new Snapshot
        {
            position = transform.position, xp = this is BattlePickup drop ? drop.Amount : 0,
            magnet = this is BattleMagnetPickup, pulled = PulledByMagnet
        };

        internal static void Restore(BattleSession owner, Snapshot state)
        {
            if (state.magnet) BattleMagnetPickup.Drop(owner, state.position);
            else if (state.xp > 0) BattlePickup.Drop(owner, state.position, state.xp);
            else BattleHeartPickup.Drop(owner, state.position);
        }

        protected void Place(BattleSession owner, Vector3 position)
        {
            Session = owner;
            placedAtPulse = owner.MagnetPulse;
            hoverCentre = position;
            phase = position.x * .83f + position.z * 1.37f;
            attracted = false;
            transform.position = position;
        }

        protected virtual bool CanCollect => true;
        protected abstract void CollectAndRelease();

        protected void Update()
        {
            if (!Session.Playing || Session.Clearing) return;
            Vector3 target = Session.transform.position + Vector3.up * .55f;
            bool eligible = CanCollect;
            bool pulled = PulledByMagnet;
            if (!pulled && (!attracted || !eligible))
            {
                transform.position = hoverCentre + Vector3.up * (.018f * Mathf.Sin(Time.time * Mathf.PI + phase));
                attracted = eligible && (target - hoverCentre).sqrMagnitude <= Session.pickupRadius * Session.pickupRadius;
                if (!attracted) return;
            }
            float speed = pulled ? Mathf.Max(32f, Vector3.Distance(transform.position, target) * 4f) : 12f;
            transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);
            if ((transform.position - target).sqrMagnitude > .25f * .25f) return;
            if (eligible) CollectAndRelease();
            else
            {
                // Keep unused healing at the landing spot when full or under a fasting contract.
                hoverCentre = Session.GroundBelow(target) + Vector3.up * .25f;
                placedAtPulse = Session.MagnetPulse;
                attracted = false;
            }
        }
    }
}
