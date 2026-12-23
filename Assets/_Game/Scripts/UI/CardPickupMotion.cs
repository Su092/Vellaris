using UnityEngine;
using S.UI;

namespace S.Battle.UI
{
    // Keep the original graphics in their prefab hierarchy, including when a
    // choice is interrupted by hiding the view or by the next queued reward.
    internal sealed class CardPickupMotion
    {
        readonly BattleItemChoiceView.CardSlot slot;
        readonly RectTransform card, view;
        readonly StartMenuButtonSurface surface;
        readonly Vector3 launch;
        readonly Element icon, frame, droplet;

        readonly struct Element
        {
            readonly RectTransform rect;
            readonly Vector3 scale;
            public readonly Vector3 Position;

            public Element(RectTransform rect)
            {
                this.rect = rect;
                Position = rect.localPosition;
                scale = rect.localScale;
            }

            public void Place(Vector3 center, float size)
            {
                rect.localPosition = center;
                rect.localScale = scale * size;
            }
        }

        public CardPickupMotion(BattleItemChoiceView.CardSlot slot)
        {
            this.slot = slot;
            card = (RectTransform)slot.root.transform;
            view = (RectTransform)card.parent;
            surface = slot.cardBase as StartMenuButtonSurface;
            icon = new Element(slot.iconImage.rectTransform);
            frame = new Element(slot.iconFrame.rectTransform);
            if (slot.droplet) droplet = new Element(slot.droplet);
            launch = view.InverseTransformPoint(slot.iconImage.transform.position);
        }

        public void Draw(float suction, float flight)
        {
            // The little drop goes first. Clear the lettering before the
            // narrowing liquid exposes the transparent sides of the glass.
            if (surface) surface.SetCardSuction(suction, card.TransformPoint(icon.Position));
            float sip = Mathf.SmoothStep(0f, 1f, suction * 3.5f);
            if (slot.droplet) droplet.Place(Vector3.Lerp(droplet.Position, icon.Position, sip), 1f - sip);
            SetDetailsAlpha(1f - Mathf.SmoothStep(0f, 1f, suction * 3f));

            // Only the badge swells. Follow a view-space arc independently of
            // the falling glass, ending by the HUD's bottom-right item slots.
            float swell = .14f * suction + .045f * Mathf.Sin(suction * Mathf.PI * 4f);
            float size = Mathf.Lerp(1f + swell, .27f, Mathf.SmoothStep(0f, 1f, flight));
            Vector3 center = icon.Position;
            if (flight > 0f)
            {
                var bounds = view.rect;
                var end = new Vector3(bounds.xMax - 71f, bounds.yMin + 106f, launch.z);
                float t = Mathf.SmoothStep(0f, 1f, flight);
                var point = Vector3.Lerp(launch, end, t);
                point.y += (launch.y - end.y) * 1.25f * t * (1f - t);
                center = card.InverseTransformPoint(view.TransformPoint(point));
            }
            icon.Place(center, size);
            frame.Place(center + (frame.Position - icon.Position) * size, size);
        }

        void SetDetailsAlpha(float alpha)
        {
            slot.nameText.canvasRenderer.SetAlpha(alpha);
            slot.tagText.canvasRenderer.SetAlpha(alpha);
            slot.descText.canvasRenderer.SetAlpha(alpha);
            foreach (var dot in slot.scopeDots) dot.canvasRenderer.SetAlpha(alpha);
            foreach (var mark in slot.rarityMarks) mark.canvasRenderer.SetAlpha(alpha);
        }

        public void Restore()
        {
            if (card) Draw(0f, 0f);
        }
    }
}
