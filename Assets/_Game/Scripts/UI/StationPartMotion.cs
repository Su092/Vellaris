using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    // Draws below the detail popup. All positions and radii use the station layout's local units.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class StationPartMotion : MaskableGraphic
    {
        RectTransform incoming, resident;
        CanvasGroup incomingInk;
        BattlePauseView.Slot target;
        Vector2 start, end, approach;
        float elapsed, duration, radius, washAlpha;

        internal int Destination { get; private set; }

        internal static StationPartMotion Begin(RectTransform layout, int layer, BattlePauseView.Slot source,
            BattlePauseView.Slot target, int index, bool merge, Vector2 releasePoint, Color tint)
        {
            var obj = new GameObject(merge ? "Part fusion" : "Part flight", typeof(RectTransform));
            var motion = obj.AddComponent<StationPartMotion>();
            var rect = motion.rectTransform;
            rect.SetParent(layout, false);
            rect.SetSiblingIndex(layer);
            rect.sizeDelta = layout.rect.size;
            rect.anchoredPosition = Vector2.zero;
            motion.raycastTarget = false;
            motion.color = Color.Lerp(tint, Color.white, .42f);
            motion.target = target;
            motion.Destination = index;
            motion.start = rect.InverseTransformPoint(source.root.TransformPoint(source.root.rect.center));
            motion.end = rect.InverseTransformPoint(target.root.TransformPoint(target.root.rect.center));
            motion.incoming = CopyPart(rect, source);
            if (merge)
            {
                motion.resident = CopyPart(rect, target);
                motion.radius = motion.resident.rect.width * motion.resident.localScale.x * .46f;
                var direction = releasePoint - motion.end;
                if (direction.sqrMagnitude < 36f) direction = motion.start - motion.end;
                motion.approach = direction.normalized;
                motion.incomingInk = motion.incoming.gameObject.AddComponent<CanvasGroup>();
                motion.duration = .42f;
            }
            else
            {
                motion.duration = Mathf.Clamp(Vector2.Distance(motion.start, motion.end) / 1800f, .25f, .45f);
            }
            motion.SetTargetAlpha(0);
            motion.Advance(0);
            return motion;
        }

        static RectTransform CopyPart(RectTransform parent, BattlePauseView.Slot slot)
        {
            var copy = new GameObject("Part", typeof(RectTransform)).GetComponent<RectTransform>();
            copy.SetParent(parent, false);
            copy.sizeDelta = slot.root.rect.size;
            // The rack and the bag can have different scales relative to the motion layer.
            copy.localScale = Vector3.one * parent.InverseTransformVector(slot.root.TransformVector(Vector3.right)).magnitude;
            Instantiate(slot.frame, copy, false).raycastTarget = false;
            Instantiate(slot.icon, copy, false).raycastTarget = false;
            Instantiate(slot.levelText, copy, false).raycastTarget = false;
            return copy;
        }

        internal bool Advance(float delta)
        {
            elapsed += delta;
            float t = Mathf.Clamp01(elapsed / duration);
            float travel = Mathf.SmoothStep(0, 1, t);
            if (resident)
            {
                // The receiving drop leans into contact. Both silhouettes retain their original radius.
                float reach = Mathf.Sin(t * Mathf.PI) * .34f * radius;
                resident.anchoredPosition = end + approach * reach;
                incoming.anchoredPosition = end + approach * (2.4f * radius * (1 - travel));
                incomingInk.alpha = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.46f, .92f, t));
                washAlpha = .72f * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.68f, 1, t)));
                SetVerticesDirty();
            }
            else
            {
                var path = end - start;
                var normal = new Vector2(-path.y, path.x).normalized;
                float arc = Mathf.Min(72, path.magnitude * .14f) * Mathf.Sin(Mathf.PI * travel);
                incoming.anchoredPosition = Vector2.Lerp(start, end, travel) + normal * arc;
            }
            return t >= 1;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!resident || washAlpha <= 0) return;
            var first = resident.anchoredPosition;
            var axis = incoming.anchoredPosition - first;
            float distance = axis.magnitude;
            var along = distance > .001f ? axis / distance : approach;
            var across = new Vector2(-along.y, along.x);
            Color ink = color;
            ink.a *= washAlpha;

            // Sample the union of two circles and their curved neck as one translucent surface.
            const int segments = 80;
            float join = radius * .72f;
            float halfNeck = distance * .5f - join;
            float contact = Mathf.InverseLerp(2.4f * radius, 1.46f * radius, distance);
            for (int i = 0; i <= segments; i++)
            {
                float x = Mathf.Lerp(-radius, distance + radius, (float)i / segments);
                float nearest = Mathf.Min(Mathf.Abs(x), Mathf.Abs(x - distance));
                float height = Mathf.Sqrt(Mathf.Max(0, radius * radius - nearest * nearest));
                float mid = Mathf.Abs(x - distance * .5f);
                if (contact > 0 && mid < halfNeck)
                {
                    float u = mid / halfNeck;
                    float waist = radius * .65f * Mathf.Sqrt(contact);
                    float neck = Mathf.Lerp(waist, Mathf.Sqrt(radius * radius - join * join), u * u);
                    height = Mathf.Max(height, neck * Mathf.SmoothStep(0, 1, Mathf.Min(1, contact * 8)));
                }
                Vector2 center = first + along * x;
                mesh.AddVert(center - across * height, ink, Vector2.zero);
                mesh.AddVert(center + across * height, ink, Vector2.zero);
                if (i == 0) continue;
                int a = (i - 1) * 2;
                mesh.AddTriangle(a, a + 1, a + 2);
                mesh.AddTriangle(a + 2, a + 1, a + 3);
            }
        }

        void SetTargetAlpha(float alpha)
        {
            target.frame.canvasRenderer.SetAlpha(alpha);
            target.icon.canvasRenderer.SetAlpha(alpha);
            target.levelText.canvasRenderer.SetAlpha(alpha);
        }

        internal void Finish()
        {
            SetTargetAlpha(1);
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
