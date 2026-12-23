using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    // Bounded ring so rapid and area hits can't grow the canvas indefinitely.
    internal sealed class DamageNumbers
    {
        struct Entry
        {
            public Text label;
            public BattleEnemy enemy;
            public int spawn, slot;
            public DamageKind kind;
            public double total;
            public bool dirty;
            public Vector3 point;
            public float start, bounceStart, sizeScale;
        }

        // Fixed from the first hit so a continuous beam still produces readable batches.
        const float MergeWindow = .35f;
        const float Life = .72f;
        const float BounceDuration = .24f;
        readonly Entry[] entries = new Entry[48];
        readonly RectTransform parent;
        readonly Font font;
        readonly int baseSize;
        int next;

        internal DamageNumbers(RectTransform parent, Text healthText)
        {
            this.parent = parent;
            font = healthText.font;
            // Use the original HP size so the global text scale is applied only once.
            baseSize = SettingsTextSize.BaseSize(healthText);
        }

        internal void Show(BattleEnemy enemy, DamageKind kind, float amount, int size)
        {
            float now = Time.time;
            ulong occupied = 0;
            for (int i = 0; i < entries.Length; i++)
            {
                ref var active = ref entries[i];
                if (!ReferenceEquals(active.enemy, enemy) || active.spawn != enemy.SpawnVersion) continue;
                float age = now - active.start;
                if (active.kind == kind && age < MergeWindow)
                {
                    active.total += amount;
                    active.dirty = true;
                    // Let the current bounce finish even during rapid critical hits.
                    if (kind == DamageKind.Critical && now - active.bounceStart >= BounceDuration)
                        active.bounceStart = now;
                    return;
                }
                if (age < Life) occupied |= 1UL << active.slot;
            }

            ref var item = ref entries[next];
            next = (next + 1) % entries.Length;
            if (!item.label)
            {
                var rect = S.UI.MenuSettingsPanel.Place(parent, "伤害数字", 0, 0, 200, 80);
                var label = item.label = rect.gameObject.AddComponent<Text>();
                label.font = font;
                label.fontSize = baseSize;
                label.alignment = TextAnchor.MiddleCenter;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                label.raycastTarget = false;
            }
            item.enemy = enemy;
            item.spawn = enemy.SpawnVersion;
            item.kind = kind;
            item.total = amount;
            item.dirty = true;
            item.start = item.bounceStart = now;
            item.sizeScale = size == 2 ? 1.25f : 1f;
            item.label.rectTransform.localScale = Vector3.one * item.sizeScale;
            // Snapshot before death or pooling. Start above the health bar on regular enemies.
            item.point = enemy.PracticeTarget || enemy.IsBoss ? enemy.Aim : enemy.HeadPosition;
            item.slot = 0;
            while ((occupied & (1UL << item.slot)) != 0) item.slot++;
            item.label.color = Ink(kind);
            if (GameSettings.Current.textSize != 100)
            {
                if (!item.label.TryGetComponent<SettingsTextSize>(out var sizing))
                    sizing = item.label.gameObject.AddComponent<SettingsTextSize>();
                sizing.Apply(item.label, GameSettings.Current.textSize);
            }
            item.label.enabled = true;
        }

        static Color32 Ink(DamageKind kind) => kind switch
        {
            DamageKind.Critical => new Color32(255, 203, 65, 255),
            DamageKind.Blast => new Color32(255, 163, 111, 255),
            DamageKind.Lightning => new Color32(199, 180, 255, 255),
            DamageKind.Burn => new Color32(255, 112, 86, 255),
            DamageKind.Plague => new Color32(169, 236, 117, 255),
            DamageKind.Freeze => new Color32(128, 224, 255, 255),
            DamageKind.Collision => new Color32(255, 190, 200, 255),
            DamageKind.Trail => new Color32(142, 245, 206, 255),
            DamageKind.Gravity => new Color32(226, 151, 255, 255),
            DamageKind.Magnet => new Color32(255, 136, 184, 255),
            _ => new Color32(255, 245, 207, 255)
        };

        internal void Tick(Camera camera)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                ref var item = ref entries[i];
                if (item.enemy is null) continue;
                float t = (Time.time - item.start) / Life;
                Vector3 view = camera.WorldToViewportPoint(item.point);
                if (t >= 1 || view.z <= 0f)
                {
                    item.label.enabled = false;
                    item.enemy = null;
                    continue;
                }
                // Format once per frame, even if a volley has many pellets.
                if (item.dirty)
                {
                    // Round only the merged total. A positive hit should never read as zero.
                    double displayed = Math.Max(1d, Math.Round(item.total, MidpointRounding.AwayFromZero));
                    item.label.text = displayed.ToString("0", CultureInfo.InvariantCulture);
                    item.dirty = false;
                }
                var rect = item.label.rectTransform;
                rect.anchorMin = rect.anchorMax = (Vector2)view;
                int column = item.slot % 3;
                float spacing = item.label.fontSize * item.sizeScale;
                float x = column == 0 ? 0 : (column == 1 ? -1 : 1) * spacing * 2.2f;
                float y = 30 + spacing * (.5f + (item.slot / 3) * 1.25f) + 95 * t;
                if (item.kind == DamageKind.Critical)
                {
                    float phase = Mathf.Clamp01((Time.time - item.bounceStart) / BounceDuration);
                    float scale = 1.25f + .65f * Mathf.Sin(2f * Mathf.PI * phase) * (1f - phase);
                    rect.localScale = Vector3.one * (item.sizeScale * scale);
                    y += spacing * (.55f + 3f * phase * (1f - phase));
                }
                rect.anchoredPosition = new Vector2(x, y);
                item.label.canvasRenderer.SetAlpha(Mathf.Clamp01((1 - t) * 3));
            }
        }

        internal void Clear()
        {
            for (int i = 0; i < entries.Length; i++)
            {
                ref var item = ref entries[i];
                item.enemy = null;
                if (item.label) item.label.enabled = false;
            }
        }
    }
}
