using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace S.Battle.UI
{
    internal sealed class WeaponHoverTarget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        PartDetailView detail;
        BattleHeldWeapon weapon;

        internal static void Bind(Text label, PartDetailView detail, BattleHeldWeapon weapon)
        {
            label.raycastTarget = weapon != null;
            if (!label.TryGetComponent<WeaponHoverTarget>(out var target))
                target = label.gameObject.AddComponent<WeaponHoverTarget>();
            target.detail = detail;
            target.weapon = weapon;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (detail && weapon) detail.ShowGun(this, weapon);
        }

        public void OnPointerExit(PointerEventData eventData) => Hide();
        void OnDisable() => Hide();

        void Hide()
        {
            if (detail) detail.Leave(this);
        }
    }
}
