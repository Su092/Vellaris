using S.Core;
using S.Core.Balance;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public sealed class PartDetailView : MonoBehaviour
    {

        public Text title, tier, tag, description;
        public Image[] marks;
        public Sprite star, crystal;
        Component owner;
        CanvasGroup ink;
        float revealAt;
        GunRuntime gun;
        BattlePauseView.Slot[] equipment;

        internal void BindEquipment(GunRuntime current, BattlePauseView.Slot[] slots)
        {
            gun = current;
            equipment = slots;
        }

        int HighlightTargets(int source)
        {
            int count = 0;
            if (equipment == null) return count;
            for (int i = 0; i < equipment.Length; i++)
            {
                bool affected = gun != null && (gun.CopySource(source) >= 0
                    ? gun.CopySource(source) == i : gun.AffectsSlot(source, i));
                equipment[i].target.SetAffected(affected);
                if (affected) count++;
            }
            return count;
        }

        string RangeCaption(Part kind, PartScope scope, bool equipped, int count, int sourceSlot)
        {
            if (kind == Part.Echo)
            {
                if (!equipped) return "装配后 · 复制左侧紧邻核心或插件";
                int source = gun?.CopySource(sourceSlot) ?? -1;
                return source < 0 ? "左侧相邻槽为空" : $"复制左侧第 {source + 1} 槽物品";
            }
            if (kind == Part.Promote) return !equipped ? "装配后 · 强化左侧紧邻核心或插件" :
                count == 0 ? "当前无生效目标" : "强化左侧相邻槽";
            if (kind == Part.Rest || kind == Part.Pull)
                return !equipped ? "装配后 · 右侧紧邻核心" : count == 0 ? "当前无生效目标" : "影响右侧紧邻核心";
            bool weaponStat = GameDataCatalog.Current.HasPart(kind)
                && GameDataCatalog.Current.GetPart(kind).LogicScope == PartLogicScope.WholeGunWeapon;
            if (!equipped)
            {
                string rule = scope switch
                {
                    PartScope.Self => "自身",
                    PartScope.RightOne => "右侧最近一枚弹芯",
                    PartScope.LeftOne => "左侧最近一个配件",
                    PartScope.RightTwo => "右侧最近两枚弹芯",
                    PartScope.BothSides => "左右各一枚弹芯",
                    _ => weaponStat ? "整把武器" : "全枪弹芯"
                };
                return $"装配后 · {rule}";
            }
            if (weaponStat) return "作用于整把武器";
            if (scope == PartScope.Self) return "作用于自身";
            return count == 0 ? "当前无生效目标" : $"影响 {count} 枚弹芯";
        }

        void Awake()
        {
            if (!TryGetComponent(out ink)) ink = gameObject.AddComponent<CanvasGroup>();
            ink.blocksRaycasts = false;
        }

        RectTransform Rect => (RectTransform)transform;

        internal void Show(PartSlotTarget slot, ChainItem item)
        {
            bool firstHover = !gameObject.activeSelf || (owner != slot && ink && ink.alpha == 0f);
            owner = slot;
            gameObject.SetActive(true);
            if (firstHover)
            {
                revealAt = Time.unscaledTime + .1f;
                ink.alpha = 0f;
            }
            SetItem(item, slot.Index);
            Place();
        }

        void SetItem(ChainItem item, int index)
        {
            var info = PartVisualLibrary.GetInfo(item.Kind, item.Level);
            title.text = Parts.Name(item.Kind);
            tier.text = PartVisualLibrary.TierLabel(item.Level);
            tag.text = info.Tag;
            int countAffected = HighlightTargets(index);
            bool equipped = equipment != null && index >= 0 && index < equipment.Length;
            description.resizeTextForBestFit = true;
            description.resizeTextMaxSize = description.fontSize;
            description.resizeTextMinSize = Mathf.RoundToInt(description.fontSize * .65f);
            description.verticalOverflow = VerticalWrapMode.Truncate;
            description.text = RangeCaption(item.Kind, info.Scope, equipped, countAffected, index)
                + "\n" + info.Description;
            bool ammo = info.Rarity == PartRarity.Ammo;
            int count = ammo ? 1 : (int)info.Rarity + 1;
            Color rarityColor = PartVisualLibrary.RarityColor(info.Rarity);
            for (int i = 0; i < marks.Length; i++)
            {
                var mark = marks[i];
                mark.enabled = i < count;
                mark.sprite = ammo ? crystal : star;
                mark.color = rarityColor;
                mark.rectTransform.sizeDelta = ammo ? new Vector2(35f, 25f) : new Vector2(22f, 22f);
                mark.rectTransform.anchoredPosition = new Vector2((i - (count - 1) * .5f) * 26f, 0f);
            }
        }

        internal static string GunDescription(Part frame)
        {
            var stats = GunStats.For(frame);
            return $"伤害 {stats.Damage}\n射速 {stats.Rate:0.#}\n配件槽 {stats.Slots}\n弹药量 {stats.Magazine}";
        }

        internal void ShowGun(Component anchor, BattleHeldWeapon weapon)
        {
            owner = anchor;
            gameObject.SetActive(true);
            revealAt = Time.unscaledTime;
            title.text = BattlePauseView.WeaponName(weapon.Frame);
            var frame = weapon.Frame;
            tier.text = "";
            tag.text = "武器";
            description.text = GunDescription(frame);
            foreach (var mark in marks) mark.enabled = false;
            HighlightTargets(-1);
            Place();
        }

        void LateUpdate()
        {
            if (!owner)
            {
                ink.alpha = Mathf.MoveTowards(ink.alpha, 0f, Time.unscaledDeltaTime / .08f);
                if (ink.alpha == 0f) gameObject.SetActive(false);
                return;
            }
            Place();
            if (Time.unscaledTime >= revealAt)
                ink.alpha = Mathf.MoveTowards(ink.alpha, 1f, Time.unscaledDeltaTime / .1f);
        }

        void OnDisable()
        {
            owner = null;
            HighlightTargets(-1);
            if (ink) ink.alpha = 0f;
        }

        void Place()
        {
            if (!owner) return;
            var anchor = (RectTransform)owner.transform;
            var parent = (RectTransform)transform.parent;
            Vector3 top = parent.InverseTransformPoint(anchor.TransformPoint(new Vector3(0f, anchor.rect.yMax)));
            Vector3 bottom = parent.InverseTransformPoint(anchor.TransformPoint(new Vector3(0f, anchor.rect.yMin)));
            var bounds = parent.rect;
            var half = Rect.rect.size * .5f;
            float y = bottom.y - 18f - half.y;
            if (y - half.y < bounds.yMin + 12f) y = top.y + 18f + half.y;
            Rect.anchoredPosition = new Vector2(Mathf.Clamp(top.x, bounds.xMin + half.x + 12f, bounds.xMax - half.x - 12f),
                Mathf.Clamp(y, bounds.yMin + half.y + 12f, bounds.yMax - half.y - 12f));
        }

        internal void Leave(Component slot)
        {
            if (owner != slot) return;
            owner = null;
            HighlightTargets(-1);
        }
    }
}
