using UnityEngine;

namespace S.Battle.UI
{
    // Unity remaps these serialized references to the matching children when cloning a card.
    public sealed class ChoiceCardUnit : MonoBehaviour
    {
        public BattleItemChoiceView.CardSlot slot;
    }
}
