using UnityEngine;

namespace S.Battle
{
    public abstract class FloatingBattlePickup : MonoBehaviour
    {
        protected BattleSession Session { get; private set; }
        Vector3 hoverCentre;
        float phase;
        bool attracted;

        protected void Place(BattleSession owner, Vector3 position)
        {
            Session = owner;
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
            if (!attracted || !eligible)
            {
                transform.position = hoverCentre + Vector3.up * (.018f * Mathf.Sin(Time.time * Mathf.PI + phase));
                attracted = eligible && (target - hoverCentre).sqrMagnitude <= Session.pickupRadius * Session.pickupRadius;
                if (!attracted) return;
            }
            transform.position = Vector3.MoveTowards(transform.position, target, 12f * Time.deltaTime);
            if ((transform.position - target).sqrMagnitude <= .25f * .25f) CollectAndRelease();
        }
    }
}
