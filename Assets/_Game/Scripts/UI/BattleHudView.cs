using System;
using System.Collections.Generic;
using S.Core;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public sealed class BattleHudView : MonoBehaviour
    {
        public enum Marker { Enemy, Chest, Upgrade, Shop, Exit }
        [SerializeField] BattleHudBar boss, health, experience;
        [SerializeField] Text timerText, healthText, levelText, ammoText;
        [SerializeField] Image reticle, playerArrow;
        [SerializeField] BattleHitMarker hitMarker;
        [SerializeField] RectTransform map;
        [SerializeField] Image[] markerTemplates, slotSelection, slotIcons;
        [SerializeField] Button pauseButton;
        [SerializeField, Min(1)] float mapRange = 32f;
        [SerializeField] Sprite shopMarker, waterIcon;
        [SerializeField] Sprite bulletIcon, modifierIcon;

        internal Sprite WaterIcon => waterIcon;
        public Button PauseButton => pauseButton;
        public BattleHudBar BossBar => boss;
        public event Action PauseRequested;

        Text attackModeLabel;
        (AttackMode mode, int count, KeyCode key) shownMode;

        void SyncAttackMode(GunRuntime gun)
        {
            var key = GameSettings.Key(GameAction.AttackMode);
            if (attackModeLabel && shownMode == (gun.Mode, gun.ModeCount, key)) return;
            if (!attackModeLabel)
            {
                var rect = S.UI.MenuSettingsPanel.Place(ammoText.transform.parent, "攻击模式", -42, 232, 338, 42);
                rect.anchorMin = rect.anchorMax = new Vector2(1, 0);
                rect.pivot = new Vector2(1, .5f);
                attackModeLabel = rect.gameObject.AddComponent<Text>();
                attackModeLabel.font = game.Menus.LocalizedFont;
                attackModeLabel.fontSize = 25;
                attackModeLabel.resizeTextForBestFit = true;
                attackModeLabel.resizeTextMinSize = 16;
                attackModeLabel.resizeTextMaxSize = 25;
                attackModeLabel.raycastTarget = false;
                attackModeLabel.alignment = TextAnchor.MiddleRight;
                attackModeLabel.color = PartVisualLibrary.IvoryInk;
                var shadow = rect.gameObject.AddComponent<Shadow>();
                shadow.effectDistance = Vector2.down * 2f;
                shadow.effectColor = new Color32(50, 23, 49, 200);
            }
            shownMode = (gun.Mode, gun.ModeCount, key);
            string mode = gun.Mode switch {
                AttackMode.Single => "单发", AttackMode.Burst3 => "三连发",
                AttackMode.SemiAuto => "半自动", AttackMode.FullAuto => "全自动",
                AttackMode.Charge => "蓄力", _ => ""
            };
            attackModeLabel.text = gun.ModeCount > 1 ? $"[{GameSettings.Caption(key)}]  {mode}" : mode;
        }

        Text waterLabel;
        RectTransform waterIconRect;
        int shownWater = -1;
        Text interactionPromptLabel;
        string shownPrompt;

        readonly Dictionary<Transform, Image> markers = new Dictionary<Transform, Image>();
        readonly List<Transform> expired = new List<Transform>();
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

        PracticeRangeHud rangeHud;
        CanvasGroup visibility;
        DamageNumbers damage;

        const float EnemyHealthDuration = .8f;
        readonly Dictionary<BattleEnemy, (int spawn, float until)> recentHits = new();
        readonly List<BattleEnemy> expiredHits = new();
        readonly List<(RectTransform track, RectTransform fill)> enemyBars = new();
        int visibleBars;

        internal void ShowEnemyHealth(BattleEnemy enemy)
        {
            if (!GameSettings.Current.immersive)
                recentHits[enemy] = (enemy.SpawnVersion, Time.time + EnemyHealthDuration);
        }

        void CreateEnemyBar()
        {
            var track = MakeLine(transform, "Enemy health", new Color32(55, 23, 48, 230)).rectTransform;
            track.SetSiblingIndex(1);
            track.sizeDelta = new Vector2(76f, 10f);
            var fill = MakeLine(track, "Fill", new Color32(255, 102, 94, 255)).rectTransform;
            fill.anchorMin = fill.anchorMax = fill.pivot = new Vector2(0f, .5f);
            fill.anchoredPosition = new Vector2(2f, 0f);
            fill.sizeDelta = track.sizeDelta - Vector2.one * 4f;
            enemyBars.Add((track, fill));
        }

        void UpdateEnemyBars()
        {
            int count = 0;
            foreach (var pair in recentHits)
            {
                var enemy = pair.Key;
                if (!enemy || !enemy.isActiveAndEnabled || enemy.IsDead ||
                    enemy.SpawnVersion != pair.Value.spawn || Time.time >= pair.Value.until)
                {
                    expiredHits.Add(enemy);
                    continue;
                }

                var view = game.eyes.WorldToViewportPoint(enemy.HeadPosition);
                if (view.z <= 0f || view.x < 0f || view.x > 1f || view.y < 0f || view.y > 1f) continue;
                if (count == enemyBars.Count) CreateEnemyBar();
                var (track, fill) = enemyBars[count++];
                track.anchorMin = track.anchorMax = (Vector2)view;
                track.anchoredPosition = Vector2.up * 14f;
                fill.localScale = new Vector3(Fraction(enemy.Hp, enemy.MaxHp), 1f, 1f);
                if (!track.gameObject.activeSelf) track.gameObject.SetActive(true);
            }
            foreach (var enemy in expiredHits) recentHits.Remove(enemy);
            expiredHits.Clear();
            HideUnusedBars(count);
        }

        void HideUnusedBars(int count)
        {
            for (int i = count; i < visibleBars; i++) enemyBars[i].track.gameObject.SetActive(false);
            visibleBars = count;
        }

        internal void ShowDamage(Vector3 point, float amount)
        {
            var settings = GameSettings.Current;
            if (!game || settings.immersive || settings.damageSize == 0 || amount <= 0) return;
            damage ??= new DamageNumbers((RectTransform)transform, timerText.font);
            damage.Show(point, amount, settings.damageSize);
        }

        internal void BindRange(PracticeRange range)
        {
            timerText.gameObject.SetActive(false);
            waterLabel.transform.parent.gameObject.SetActive(false);
            rangeHud = new PracticeRangeHud((RectTransform)transform, game, range);
        }

        void CreateWaterCounter()
        {
            var group = (RectTransform)new GameObject("Water points", typeof(RectTransform), typeof(Canvas)).transform;
            group.SetParent(timerText.transform.parent, false);
            group.anchorMin = group.anchorMax = Vector2.one;
            group.pivot = new Vector2(1f, .5f);
            group.sizeDelta = new Vector2(215f, 76f);
            group.anchoredPosition = new Vector2(timerText.rectTransform.anchoredPosition.x + timerText.rectTransform.rect.xMax, -123f);
            var overlay = group.GetComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = 80;

            var image = new GameObject("Water icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(group, false);
            waterIconRect = image.rectTransform;
            waterIconRect.anchorMin = waterIconRect.anchorMax = new Vector2(1f, .5f);
            waterIconRect.pivot = new Vector2(1f, .5f);
            waterIconRect.sizeDelta = new Vector2(72f, 72f);
            image.sprite = waterIcon;
            image.raycastTarget = false;
            waterLabel = Instantiate(timerText, group, false);
            waterLabel.name = "Balance";
            var labelRect = waterLabel.rectTransform;
            labelRect.anchorMin = labelRect.anchorMax = new Vector2(1f, .5f);
            labelRect.pivot = new Vector2(1f, .5f);
            labelRect.sizeDelta = new Vector2(144f, 72f);
            labelRect.anchoredPosition = Vector2.zero;
            waterLabel.alignment = TextAnchor.MiddleRight;
            waterLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            waterLabel.verticalOverflow = VerticalWrapMode.Overflow;
        }

        void CreateInteractionPrompt(Font promptFont)
        {
            var go = new GameObject("Interaction prompt", typeof(RectTransform), typeof(Text), typeof(Shadow));
            var rect = (RectTransform)go.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(0f, -140f);
            rect.sizeDelta = new Vector2(840f, 84f);

            interactionPromptLabel = go.GetComponent<Text>();
            interactionPromptLabel.font = promptFont ? promptFont : timerText.font;
            interactionPromptLabel.fontSize = 42;
            interactionPromptLabel.alignment = TextAnchor.MiddleCenter;
            interactionPromptLabel.color = PartVisualLibrary.IvoryInk;
            interactionPromptLabel.raycastTarget = false;
            interactionPromptLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            interactionPromptLabel.verticalOverflow = VerticalWrapMode.Overflow;

            var shadow = go.GetComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, .65f);
            shadow.effectDistance = new Vector2(0f, -2f);
            go.SetActive(false);
        }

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
            if (!TryGetComponent(out visibility)) visibility = gameObject.AddComponent<CanvasGroup>();
            if (!reloadTrack)
            {
                ammoInk = ammoText.color;
                ammoScale = ammoText.rectTransform.localScale;
                reloadTrack = MakeLine(ammoText.transform, "Reload track", new Color32(81, 35, 62, 150));
                var track = reloadTrack.rectTransform;
                track.anchorMin = new Vector2(.15f, 0f);
                track.anchorMax = new Vector2(.85f, 0f);
                track.sizeDelta = new Vector2(0f, 3f);
                track.anchoredPosition = Vector2.zero;
                reloadFill = MakeLine(track, "Reload progress", new Color32(150, 225, 201, 255));
                reloadFill.rectTransform.anchorMin = Vector2.zero;
                reloadFill.rectTransform.offsetMin = reloadFill.rectTransform.offsetMax = Vector2.zero;
                reloadTrack.gameObject.SetActive(false);
                if (!boss.TryGetComponent(out bossAppearance)) bossAppearance = boss.gameObject.AddComponent<CanvasGroup>();
                bossHome = ((RectTransform)boss.transform).anchoredPosition;
            }
            if (!waterLabel) CreateWaterCounter();
            if (!interactionPromptLabel) CreateInteractionPrompt(session.Menus ? session.Menus.LocalizedFont : null);
            SetMapPlayer(session.transform);
            healthFeedback ??= new BattleHudHealthFeedback(health, BattleDamageVignette.Create(transform));
            SetHealthLabel(session.Hp, PlayerDef.MaxHp);
            healthFeedback.Snap(Fraction(session.Hp, PlayerDef.MaxHp));
            SyncValues();
        }

        internal void SetPlaying(bool value, bool keepHealthFeedback)
        {
            // Pause, shop and rewards share this canvas. Always restore it for menus.
            bool hidden = value && GameSettings.Current.immersive;
            if (visibility)
            {
                visibility.alpha = hidden ? 0f : 1f;
                visibility.blocksRaycasts = !hidden;
                visibility.interactable = !hidden;
            }
            if (waterIconRect) waterIconRect.parent.GetComponent<Canvas>().enabled = !hidden;
            if (!value)
            {
                damage?.Clear();
                recentHits.Clear();
                HideUnusedBars(0);
            }
            rangeHud?.SetVisible(value);
            pauseButton.interactable = value;
            reticle.enabled = value;
            hitMarker.enabled = value;
            if (!value && interactionPromptLabel && interactionPromptLabel.gameObject.activeSelf)
            {
                shownPrompt = null;
                interactionPromptLabel.gameObject.SetActive(false);
            }
            if (!value && !keepHealthFeedback) healthFeedback?.Clear();
        }

        Text stageLabel, progressLabel;
        string notice;
        float noticeUntil;
        int shownProgress = -1;

        internal void NotifyProgress(string message)
        {
            notice = Time.time < noticeUntil ? notice + "\n" + message : message;
            noticeUntil = Time.time + 4f;
            shownProgress = -1;
        }

        void SyncContract()
        {
            if (!stageLabel) return;
            var contract = game.Contract;
            bool notify = Time.time < noticeUntil;
            bool active = contract != null && !contract.Completed;
            if (!game.Playing || (!notify && !active))
            {
                if (progressLabel) progressLabel.enabled = false;
                return;
            }
            if (!progressLabel)
            {
                progressLabel = Instantiate(stageLabel, stageLabel.transform.parent, false);
                progressLabel.name = "Contract progress";
                var rect = progressLabel.rectTransform;
                rect.pivot = Vector2.one;
                rect.anchoredPosition = new Vector2(-36, -220);
                rect.sizeDelta = new Vector2(670, 166);
                progressLabel.alignment = TextAnchor.UpperRight;
                progressLabel.fontSize = 25;
            }
            progressLabel.enabled = true;
            int value = notify ? -2 : contract.Progress;
            if (value == shownProgress) return;
            shownProgress = value;
            progressLabel.text = notify ? notice :
                $"{contract.Name}  ·  {contract.Goal} {value}/{contract.Target}\n{contract.Restriction}";
        }

        (int stage, int kills, int round, bool safe, bool active, bool exit) shownStage;

        void SyncStage()
        {
            if (game.IsPractice) return;
            var value = (game.Stage, game.Director.EliteKills, game.Round, game.Safe, game.Boss && game.Boss.Hp > 0, game.CanExit);
            if (stageLabel && shownStage == value) return;
            shownStage = value;
            if (!stageLabel)
            {
                stageLabel = Instantiate(timerText, timerText.transform.parent, false);
                stageLabel.name = "Map progress";
                stageLabel.font = game.Menus.LocalizedFont;
                stageLabel.fontSize = 27;
                stageLabel.resizeTextForBestFit = false;
                stageLabel.alignment = TextAnchor.MiddleRight;
                var rect = stageLabel.rectTransform;
                rect.anchorMin = rect.anchorMax = Vector2.one;
                rect.pivot = new Vector2(1,.5f);
                rect.sizeDelta = new Vector2(540,54);
                rect.anchoredPosition = new Vector2(-36,-191);
                stageLabel.raycastTarget = false;
            }
            string stage = game.FinalStage ? "最终关  4/4" : $"第 {game.Stage}/4 关";
            string goal = game.Safe ? shownStage.exit ? "前往传送门" : "首领已击败" :
                shownStage.active ? "首领战" : game.Round > 0 ? "下一轮首领" :
                game.waves.EliteTarget > 0 ? $"或击败精英 {shownStage.kills}/{game.waves.EliteTarget}" : "首领倒计时";
            stageLabel.text = stage + "    " + goal;
        }

        void SyncValues()
        {
            if (interactionPromptLabel)
            {
                string prompt = game.Playing ? game.InteractionPrompt : null;
                if (prompt != shownPrompt)
                {
                    shownPrompt = prompt;
                    bool showPrompt = !string.IsNullOrEmpty(prompt);
                    if (interactionPromptLabel.gameObject.activeSelf != showPrompt)
                        interactionPromptLabel.gameObject.SetActive(showPrompt);
                    if (showPrompt) interactionPromptLabel.text = prompt;
                }
            }

            var run = game.Run;
            int visibleWater = Mathf.Min(run.WaterPoints, 9999);
            if (shownWater != visibleWater)
            {
                shownWater = visibleWater;
                waterLabel.text = shownWater.ToString();
                waterIconRect.anchoredPosition = new Vector2(-waterLabel.preferredWidth - 5f, 0f);
            }
            var xp = (run.Xp, run.Need, run.Level);
            if (xp != shownExperience)
            {
                SetExperience(xp.Xp, xp.Need, xp.Level);
                shownExperience = xp;
            }
            SyncStage();
            SyncContract();
            int seconds = Mathf.CeilToInt(game.Director.BossRemaining);
            if (seconds != shownSeconds)
            {
                SetTime(seconds);
                shownSeconds = seconds;
            }
            var gun = game.Gun;
            SyncAttackMode(gun);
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
                reloadFill.rectTransform.anchorMax = new Vector2(1f - Fraction(gun.ReloadLeft, gun.ReloadDuration), 1f);
            if (flashingAmmo)
            {
                float flash = Mathf.Clamp01((reloadFlashUntil - Time.unscaledTime) / .22f);
                ammoText.color = Color.Lerp(ammoInk, new Color32(255, 225, 154, 255), flash);
                ammoText.rectTransform.localScale = ammoScale * (1f + .08f * flash);
                flashingAmmo = flash > 0f;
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
        static float Fraction(float current, float max) => max > 0f ? Mathf.Clamp01(current / max) : 0f;
        static void SetText(Text label, string value) { if (label.text != value) label.text = value; }

        public void SetBoss(float current, float max)
        {
            boss.SetValue(Fraction(current, max));
            bool visible = current > 0f && max > 0f;
            if (visible && !boss.gameObject.activeSelf && bossAppearance)
            {
                bossEntrance = 0f;
                DrawBossEntrance();
            }
            boss.gameObject.SetActive(visible);
        }

        void DrawBossEntrance()
        {
            float t = Mathf.SmoothStep(0f, 1f, bossEntrance);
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

        public void SetTime(int seconds) => SetText(timerText, $"{seconds / 60:00}:{seconds % 60:00}");
        public void SetAmmo(int current, int max) => SetText(ammoText, $"{current} / {max}");

        public void SetSlot(int index, Sprite icon, bool selected)
        {
            slotSelection[index].enabled = selected;
            slotIcons[index].sprite = icon;
            slotIcons[index].enabled = icon;
        }

        public void ConfirmHit(bool lethal = false) => hitMarker.Show(lethal);
        public void SetMapPlayer(Transform target) => player = target;

        Text exitLabel;
        RectTransform exitPointer;
        int shownExitDistance = -1;
        static readonly Color32 ExitColor = new Color32(96, 255, 207, 255);

        void CreateExitLabel()
        {
            var plate = MakeLine(transform, "Exit direction", new Color32(15, 40, 53, 222)).rectTransform;
            plate.sizeDelta = new Vector2(186f, 46f);
            exitLabel = new GameObject("Distance", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            var rect = exitLabel.rectTransform;
            rect.SetParent(plate, false);
            rect.sizeDelta = plate.sizeDelta;
            exitLabel.font = interactionPromptLabel.font;
            exitLabel.fontSize = 24;
            exitLabel.alignment = TextAnchor.MiddleCenter;
            exitLabel.color = ExitColor;
            exitLabel.raycastTarget = false;

            exitPointer = new GameObject("Pointer", typeof(RectTransform)).GetComponent<RectTransform>();
            exitPointer.SetParent(plate, false);
            for (int side = -1; side <= 1; side += 2)
            {
                var wing = MakeLine(exitPointer, "Chevron", ExitColor).rectTransform;
                wing.sizeDelta = new Vector2(18, 6);
                wing.anchoredPosition = new Vector2(side * 6, 0);
                wing.localRotation = Quaternion.Euler(0, 0, side * 38);
                var shadow = wing.gameObject.AddComponent<Shadow>();
                shadow.effectDistance = Vector2.down * 2;
            }
        }

        void UpdateExitLabel()
        {
            var portal = game.ExitPortal;
            float distance = portal ? Vector3.Distance(portal.position, player.position) : 0f;
            bool visible = game.Playing && distance > 3f;
            if (!visible && !exitLabel) return;
            if (!exitLabel) CreateExitLabel();
            var plate = (RectTransform)exitLabel.transform.parent;
            if (plate.gameObject.activeSelf != visible) plate.gameObject.SetActive(visible);
            if (!visible) return;

            int metres = Mathf.RoundToInt(distance);
            if (metres != shownExitDistance)
            {
                exitLabel.text = $"传送门  {metres} m";
                shownExitDistance = metres;
            }
            var view = game.eyes.WorldToViewportPoint(portal.position + Vector3.up * 3.35f);
            Vector2 size = ((RectTransform)transform).rect.size;
            var offset = new Vector2((view.x - .5f) * size.x, (view.y - .5f) * size.y);
            if (view.z > 0f) offset.y += 78f;
            else
            {
                // Behind the camera the projection is mirrored. Point back towards the nearest turn.
                var local = game.eyes.transform.InverseTransformPoint(portal.position);
                offset = new Vector2(local.x, -Mathf.Max(1f, -local.z)).normalized * size.magnitude;
            }
            var limit = Vector2.Max(Vector2.one, size * .5f - new Vector2(150f, 115f));
            float scale = Mathf.Max(Mathf.Abs(offset.x) / limit.x, Mathf.Abs(offset.y) / limit.y);
            var direction = scale > 1f ? offset.normalized : Vector2.down;
            plate.anchoredPosition = offset / Mathf.Max(1f, scale);
            exitPointer.anchoredPosition = direction * (1f / Mathf.Max(Mathf.Abs(direction.x) / 108f, Mathf.Abs(direction.y) / 37f));
            exitPointer.localRotation = Quaternion.Euler(0, 0, Vector2.SignedAngle(Vector2.down, direction));
        }

        public void AddMarker(Transform target, Marker kind)
        {
            if (!target) return;
            RemoveMarker(target);
            var icon = kind == Marker.Enemy && unusedEnemyMarkers.Count > 0
                ? unusedEnemyMarkers.Pop()
                : Instantiate(markerTemplates[(int)(kind == Marker.Shop || kind == Marker.Exit ? Marker.Upgrade : kind)], map, false);
            if (kind == Marker.Shop) icon.sprite = shopMarker;
            if (kind == Marker.Exit)
            {
                icon.color = ExitColor;
                icon.rectTransform.sizeDelta *= 1.4f;
            }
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
            if (GameSettings.Current.followPlayer)
                delta = Quaternion.Inverse(Quaternion.Euler(0, player.eulerAngles.y, 0)) * delta;
            return new Vector2(delta.x, delta.z) / mapRange;
        }

        void LateUpdate()
        {
            if (game)
            {
                SyncValues();
                UpdateExitLabel();
            }
            rangeHud?.Refresh();
            if (game && game.Playing)
            {
                damage?.Tick(game.eyes);
                if (recentHits.Count > 0) UpdateEnemyBars();
            }
            if (bossAppearance && boss.gameObject.activeSelf && bossEntrance < 1f)
            {
                bossEntrance = Mathf.MoveTowards(bossEntrance, 1f, Time.unscaledDeltaTime / .2f);
                DrawBossEntrance();
            }
            healthFeedback?.Tick(Time.unscaledTimeAsDouble);
            if (player) playerArrow.rectTransform.localRotation = GameSettings.Current.followPlayer ? Quaternion.identity : Quaternion.Euler(0f, 0f, -player.eulerAngles.y);
            var exit = game ? game.ExitPortal : null;
            foreach (var pair in markers)
            {
                if (!pair.Key) { expired.Add(pair.Key); continue; }
                bool visible = player && pair.Key.gameObject.activeInHierarchy;
                if (visible)
                {
                    var position = MapOffset(pair.Key.position);
                    if (pair.Key == exit) position = Vector2.ClampMagnitude(position, 1f);
                    else visible = position.sqrMagnitude <= 1f;
                    float limit = (Mathf.Min(map.rect.width, map.rect.height) - pair.Value.rectTransform.rect.width) * .5f;
                    if (visible) pair.Value.rectTransform.anchoredPosition = position * limit;
                }
                if (pair.Value.enabled != visible) pair.Value.enabled = visible;
            }
            for (int i = 0; i < expired.Count; i++) RemoveMarker(expired[i]);
            expired.Clear();
        }
    }
}
