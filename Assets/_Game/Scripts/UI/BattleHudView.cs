using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using S.Core;

namespace S.Battle.UI
{
    public sealed class BattleHudView : MonoBehaviour
    {
        public enum Marker { Enemy, Chest, Upgrade, Shop }
        [SerializeField] BattleHudBar boss, health, experience;
        [SerializeField] Text timerText, healthText, levelText, ammoText;
        [SerializeField] Image reticle, playerArrow;
        [SerializeField] BattleHitMarker hitMarker;
        [SerializeField] RectTransform map;
        [SerializeField] Image[] markerTemplates, slotSelection, slotIcons;
        [SerializeField] Button pauseButton;
        [SerializeField, Min(1)] float mapRange = 32f;
        [SerializeField] Sprite shopMarker, waterIcon;
        internal Sprite WaterIcon => waterIcon;
        Text waterLabel;
        RectTransform waterIconRect;
        int shownWater = -1;

        void CreateWaterCounter()
        {
            var group = (RectTransform)new GameObject("Water points", typeof(RectTransform), typeof(Canvas)).transform;
            group.SetParent(timerText.transform.parent, false);
            group.anchorMin = group.anchorMax = Vector2.one;
            group.pivot = new Vector2(1, .5f);
            group.sizeDelta = new Vector2(215, 76);
            group.anchoredPosition = new Vector2(timerText.rectTransform.anchoredPosition.x + timerText.rectTransform.rect.xMax, -123);
            var overlay = group.GetComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = 80;

            var image = new GameObject("Water icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(group, false);
            waterIconRect = image.rectTransform;
            waterIconRect.anchorMin = waterIconRect.anchorMax = new Vector2(1, .5f);
            waterIconRect.pivot = new Vector2(1, .5f);
            waterIconRect.sizeDelta = new Vector2(72, 72);
            image.sprite = waterIcon;
            image.raycastTarget = false;
            waterLabel = Instantiate(timerText, group, false);
            waterLabel.name = "Balance";
            var labelRect = waterLabel.rectTransform;
            labelRect.anchorMin = labelRect.anchorMax = new Vector2(1, .5f);
            labelRect.pivot = new Vector2(1, .5f);
            labelRect.sizeDelta = new Vector2(144, 72);
            labelRect.anchoredPosition = Vector2.zero;
            waterLabel.alignment = TextAnchor.MiddleRight;
            waterLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            waterLabel.verticalOverflow = VerticalWrapMode.Overflow;
        }

        public Button PauseButton => pauseButton;
        public BattleHudBar BossBar => boss;
        public event Action PauseRequested;
        readonly Dictionary<Transform, Image> markers = new Dictionary<Transform, Image>();
        readonly List<Transform> expired = new List<Transform>();
        [SerializeField] Sprite bulletIcon, modifierIcon;
        readonly Stack<Image> unusedEnemyMarkers = new Stack<Image>();
        readonly ChainItem[] shownItems = new ChainItem[3];
        BattleSession game;
        BattleHudHealthFeedback healthFeedback;
        int shownSeconds = -1, selectedSlot = -1;
        (int xp, int need, int level) shownExperience;
        (int ammo, int capacity, bool reloading) shownWeapon;
        float shownBossHp = -1f, shownBossMax = -1f;
        Transform player;
        Image reloadTrack, reloadFill;
        Color ammoInk;
        Vector3 ammoScale;
        float reloadFlashUntil;
        bool flashingAmmo;
        CanvasGroup bossAppearance;
        Vector2 bossHome;
        float bossEntrance;

        void OnEnable()
        {
            pauseButton.onClick.AddListener(RequestPause);
            hitMarker.enabled = reticle.enabled;
        }
        void OnDisable()
        {
            pauseButton.onClick.RemoveListener(RequestPause);
            hitMarker.enabled = false;
            healthFeedback?.Clear();
        }
        internal void Bind(BattleSession session)
        {
            game = session;
            if (!reloadTrack)
            {
                ammoInk = ammoText.color;
                ammoScale = ammoText.rectTransform.localScale;
                reloadTrack = MakeLine(ammoText.transform, "Reload track", new Color32(81, 35, 62, 150));
                var track = reloadTrack.rectTransform;
                track.anchorMin = new Vector2(.15f, 0);
                track.anchorMax = new Vector2(.85f, 0);
                track.sizeDelta = new Vector2(0, 3);
                track.anchoredPosition = Vector2.zero;
                reloadFill = MakeLine(track, "Reload progress", new Color32(150, 225, 201, 255));
                reloadFill.rectTransform.anchorMin = Vector2.zero;
                reloadFill.rectTransform.offsetMin = reloadFill.rectTransform.offsetMax = Vector2.zero;
                reloadTrack.gameObject.SetActive(false);
                if (!boss.TryGetComponent(out bossAppearance)) bossAppearance = boss.gameObject.AddComponent<CanvasGroup>();
                bossHome = ((RectTransform)boss.transform).anchoredPosition;
            }
            if (!waterLabel) CreateWaterCounter();
            SetMapPlayer(session.transform);
            healthFeedback ??= new BattleHudHealthFeedback(health, BattleDamageVignette.Create(transform));
            SetHealthLabel(session.Hp, PlayerDef.MaxHp);
            healthFeedback.Snap(Fraction(session.Hp, PlayerDef.MaxHp));
            SyncValues();
        }

        internal void SetPlaying(bool value, bool keepHealthFeedback)
        {
            pauseButton.interactable = value;
            reticle.enabled = value;
            hitMarker.enabled = value;
            if (!value && !keepHealthFeedback) healthFeedback?.Clear();
        }

        void SyncValues()
        {
            var run = game.Run;
            int visibleWater = Mathf.Min(run.WaterPoints, 9999);
            if (shownWater != visibleWater)
            {
                shownWater = visibleWater;
                waterLabel.text = shownWater.ToString();
                waterIconRect.anchoredPosition = new Vector2(-waterLabel.preferredWidth - 5f, 0);
            }
            var xp = (run.Xp, run.Need, run.Level);
            if (xp != shownExperience)
            {
                SetExperience(xp.Xp, xp.Need, xp.Level);
                shownExperience = xp;
            }
            int seconds = Mathf.Max(0, Mathf.CeilToInt(game.waves.bossAt - game.Director.Elapsed));
            if (seconds != shownSeconds)
            {
                SetTime(seconds);
                shownSeconds = seconds;
            }
            var gun = game.Gun;
            var weapon = (gun.Ammo, gun.Capacity, reloading: gun.ReloadLeft > 0f);
            if (weapon != shownWeapon)
            {
                if (weapon.reloading) SetText(ammoText, "装填中");
                else SetAmmo(weapon.Ammo, weapon.Capacity);
                if (shownWeapon.reloading && !weapon.reloading && gun.Ammo == gun.Capacity)
                {
                    reloadFlashUntil = Time.unscaledTime + .22f;
                    flashingAmmo = true;
                }
                shownWeapon = weapon;
            }
            if (reloadTrack.gameObject.activeSelf != weapon.reloading)
                reloadTrack.gameObject.SetActive(weapon.reloading);
            if (weapon.reloading)
                reloadFill.rectTransform.anchorMax = new Vector2(1f - Fraction(gun.ReloadLeft, gun.ReloadDuration), 1);
            if (flashingAmmo)
            {
                float flash = Mathf.Clamp01((reloadFlashUntil - Time.unscaledTime) / .22f);
                ammoText.color = Color.Lerp(ammoInk, new Color32(255, 225, 154, 255), flash);
                ammoText.rectTransform.localScale = ammoScale * (1f + .08f * flash);
                flashingAmmo = flash > 0;
            }
            var target = game.Boss;
            float hpNow = target ? target.Hp : 0f;
            float hpMax = target ? target.MaxHp : 0f;
            if (hpNow != shownBossHp || hpMax != shownBossMax)
            {
                SetBoss(hpNow, hpMax);
                shownBossHp = hpNow;
                shownBossMax = hpMax;
            }
            int firstSlot = gun.LastFiredSlot / shownItems.Length * shownItems.Length;
            for (int i = 0; i < shownItems.Length; i++)
            {
                int slot = firstSlot + i;
                var item = slot < run.ActiveSlots ? run.Equipment[slot] : null;
                bool bullet = gun.IsBulletSlot(slot);
                Sprite icon = item == null ? null : bullet ? bulletIcon : modifierIcon;
                if (item == shownItems[i] && selectedSlot == gun.LastFiredSlot && slotIcons[i].sprite == icon) continue;
                SetSlot(i, icon, bullet && slot == gun.LastFiredSlot);
                shownItems[i] = item;
            }
            selectedSlot = gun.LastFiredSlot;
        }

        static Image MakeLine(Transform parent, string name, Color tint)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = tint;
            image.raycastTarget = false;
            return image;
        }

        void RequestPause() => PauseRequested?.Invoke();
        static float Fraction(float current, float max) => max > 0 ? Mathf.Clamp01(current / max) : 0;
        static void SetText(Text label, string value) { if (label.text != value) label.text = value; }
        public void SetBoss(float current, float max)
        {
            boss.SetValue(Fraction(current, max));
            bool visible = current > 0 && max > 0;
            if (visible && !boss.gameObject.activeSelf && bossAppearance)
            {
                bossEntrance = 0;
                DrawBossEntrance();
            }
            boss.gameObject.SetActive(visible);
        }
        void DrawBossEntrance()
        {
            float t = Mathf.SmoothStep(0, 1, bossEntrance);
            bossAppearance.alpha = Mathf.Lerp(.15f, 1f, t);
            ((RectTransform)boss.transform).anchoredPosition = bossHome + Vector2.up * (8f * (1f - t));
        }

        public void SetHealth(int current, int max)
        {
            float normalized = Fraction(current, max);
            if (healthFeedback == null) health.SetValue(normalized);
            else healthFeedback.Snap(normalized);
            SetHealthLabel(current, max);
        }
        internal void AnimateHealth(float current, float max)
        {
            SetHealthLabel(current, max);
            float normalized = Fraction(current, max);
            if (isActiveAndEnabled) healthFeedback.Change(normalized, Time.unscaledTimeAsDouble);
            else healthFeedback.Snap(normalized);
        }
        void SetHealthLabel(float current, float max)
            => SetText(healthText, $"{Mathf.CeilToInt(current)} / {Mathf.CeilToInt(max)}");

        public void SetExperience(int current, int max, int level)
        {
            experience.SetValue(Fraction(current, max));
            SetText(levelText, $"Lv. {level}");
        }
        public void SetTime(int seconds) => SetText(timerText, $"{seconds/60:00}:{seconds%60:00}");
        public void SetAmmo(int current, int max) => SetText(ammoText, $"{current} / {max}");
        public void SetSlot(int index, Sprite icon, bool selected)
        {
            slotSelection[index].enabled = selected;
            slotIcons[index].sprite = icon;
            slotIcons[index].enabled = icon;
        }
        public void ConfirmHit(bool lethal = false) => hitMarker.Show(lethal);
        public void SetMapPlayer(Transform target) => player = target;
        public void AddMarker(Transform target, Marker kind)
        {
            if (!target) return;
            RemoveMarker(target);
            var icon = kind == Marker.Enemy && unusedEnemyMarkers.Count > 0
                ? unusedEnemyMarkers.Pop() : Instantiate(markerTemplates[(int)(kind == Marker.Shop ? Marker.Upgrade : kind)], map, false);
            if (kind == Marker.Shop) icon.sprite = shopMarker;
            icon.enabled = false;
            icon.transform.SetSiblingIndex(playerArrow.transform.GetSiblingIndex());
            markers.Add(target, icon);
            icon.gameObject.SetActive(true);
        }
        public void RemoveMarker(Transform target)
        {
            if (!markers.TryGetValue(target, out var icon)) return;
            markers.Remove(target);
            icon.gameObject.SetActive(false);
            if (icon.sprite == markerTemplates[(int)Marker.Enemy].sprite) unusedEnemyMarkers.Push(icon);
            else Destroy(icon.gameObject);
        }
        internal Vector2 MapOffset(Vector3 worldPosition)
        {
            Vector3 delta = worldPosition - player.position;
            return new Vector2(delta.x, delta.z) / mapRange;
        }

        void LateUpdate()
        {
            if (game) SyncValues();
            if (bossAppearance && boss.gameObject.activeSelf && bossEntrance < 1f)
            {
                bossEntrance = Mathf.MoveTowards(bossEntrance, 1, Time.unscaledDeltaTime / .2f);
                DrawBossEntrance();
            }
            healthFeedback?.Tick(Time.unscaledTimeAsDouble);
            if (player) playerArrow.rectTransform.localRotation = Quaternion.Euler(0, 0, -player.eulerAngles.y);
            foreach (var pair in markers)
            {
                if (!pair.Key) { expired.Add(pair.Key); continue; }
                bool visible = player && pair.Key.gameObject.activeInHierarchy;
                if (visible)
                {
                    var position = MapOffset(pair.Key.position);
                    visible = position.sqrMagnitude <= 1;
                    float limit = (Mathf.Min(map.rect.width,map.rect.height) - pair.Value.rectTransform.rect.width) * .5f;
                    if (visible) pair.Value.rectTransform.anchoredPosition = position * limit;
                }
                if (pair.Value.enabled != visible) pair.Value.enabled = visible;
            }
            foreach (var target in expired) RemoveMarker(target);
            expired.Clear();
        }
    }
}
