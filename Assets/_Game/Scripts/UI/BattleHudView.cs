using System;
using System.Collections.Generic;
using S.Core;
using S.Core.Progression;
using S.World;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public sealed class BattleHudView : MonoBehaviour
    {
        public enum Marker { Enemy, Chest, Upgrade, Shop, Exit }
        [SerializeField] BattleHudBar boss, health, experience;
        [SerializeField] Text timerText, healthText, bossText, levelText, ammoText;
        [SerializeField] Image reticle, playerArrow;
        [SerializeField] BattleHitMarker hitMarker;
        [SerializeField] RectTransform map;
        [SerializeField] Image[] markerTemplates, slotSelection, slotIcons;
        [SerializeField] Button pauseButton;
        [SerializeField, Min(1)] float mapRange = 32f;
        [SerializeField] Sprite shopMarker, waterIcon;

        internal Sprite WaterIcon => waterIcon;
        public Button PauseButton => pauseButton;
        public BattleHudBar BossBar => boss;
        public event Action PauseRequested;

        [SerializeField] Text attackModeLabel;
        [SerializeField] CanvasGroup[] cornerGroups;
        (AttackMode mode, int count, KeyCode key) shownMode;
        float modeUntil;

        void SyncAttackMode(GunRuntime gun)
        {
            var key = GameSettings.Key(GameAction.AttackMode);
            attackModeLabel.enabled = game.Playing && Time.time < modeUntil &&
                !(game.AtWeaponRack && game.RoomRack.InspectedFrame.HasValue);
            if (shownMode == (gun.Mode, gun.ModeCount, key)) return;
            if (shownMode.count > 0) modeUntil = Time.time + 2.5f;
            shownMode = (gun.Mode, gun.ModeCount, key);
            string mode = Loc.T("mode." + gun.Mode);
            attackModeLabel.text = gun.ModeCount > 1 ? $"[{GameSettings.Caption(key)}]  {mode}" : mode;
        }

        [SerializeField] Text waterLabel;
        [SerializeField] RectTransform waterIconRect;
        int shownWater = -1;
        Text interactionPromptLabel;
        string shownPrompt;

        readonly Dictionary<Transform, Image> markers = new Dictionary<Transform, Image>();
        readonly List<Transform> expired = new List<Transform>();
        readonly Stack<Image> unusedEnemyMarkers = new Stack<Image>();
        readonly ChainItem[] shownItems = new ChainItem[3];
        BattleSession game;
        BattleHudHealthFeedback healthFeedback, bossFeedback;
        int shownSeconds = -1, selectedSlot = -1;
        (int xp, int need, int level) shownExperience;
        float experienceFrom, experienceTarget;
        double experienceStarted;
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

        [SerializeField] RectTransform practicePrefab;
        PracticeRangeHud rangeHud;
        CanvasGroup visibility;
        const float RangeFadeIn = .45f, RangeFadeOut = .35f;
        float rangeFade;
        float RangeAlpha => Mathf.SmoothStep(0f, 1f, rangeFade);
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

        internal void ShowDamage(BattleEnemy enemy, float amount, DamageKind kind)
        {
            var settings = GameSettings.Current;
            if (!game || settings.immersive || settings.damageSize == 0 || amount <= 0) return;
            damage ??= new DamageNumbers((RectTransform)transform, healthText);
            damage.Show(enemy, kind, amount, settings.damageSize);
        }

        internal void BindRange(PracticeRange range)
        {
            if (game.InRoomRange)
            {
                map.gameObject.SetActive(false);
                pauseButton.gameObject.SetActive(false);
            }
            timerText.gameObject.SetActive(false);
            waterLabel.transform.parent.gameObject.SetActive(false);
            rangeHud = new PracticeRangeHud((RectTransform)transform, game, range, practicePrefab);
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
            damage?.Clear();
            hitMarker.enabled = false;
            healthFeedback?.Clear();
            bossFeedback?.Clear();
        }

        internal void Bind(BattleSession session)
        {
            game = session;
            if (game.IsTestBattle)
            {
                tonePreview = game.eyes.GetComponent<LandscapeTonePreview>();
                // Keep the white counters readable against the pale test skies.
                OutlineCounter(timerText);
                OutlineCounter(waterLabel);
                OutlineCounter(ammoText);
            }
            if (!game.IsPractice)
                gameObject.AddComponent<S.UI.BattleLiquidPreview>().Bind(
                    game.ground.GetComponent<LandscapeDaylight>(), tonePreview);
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
            if (!interactionPromptLabel) CreateInteractionPrompt(session.Menus ? session.Menus.LocalizedFont : null);
            SetMapPlayer(session.transform);
            healthFeedback ??= new BattleHudHealthFeedback(health, BattleDamageVignette.Create(transform));
            bossFeedback ??= new BattleHudHealthFeedback(boss);
            PlayerHealthLabel(session.Hp, PlayerDef.MaxHp);
            healthFeedback.Snap(Fraction(session.Hp, PlayerDef.MaxHp));
            shownExperience = default;
            SyncValues();
        }

        static void OutlineCounter(Text counter)
        {
            if (!counter.TryGetComponent<Outline>(out var outline))
                outline = counter.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color32(66, 35, 60, 185);
            outline.effectDistance = new Vector2(1.65f, -1.65f);
        }

        internal void SetPlaying(bool value, bool keepHealthFeedback)
        {
            // Pause, shop and rewards share this canvas. Always restore it for menus.
            bool hidden = value && GameSettings.Current.immersive;
            if (visibility)
            {
                float alpha = value && game.InRoomRange ? RangeAlpha : 1f;
                visibility.alpha = hidden ? 0f : alpha;
                visibility.blocksRaycasts = !hidden;
                visibility.interactable = !hidden;
            }
            bool clearCorners = game.Screen == ScreenState.Pause ||
                game.IsTestBattle && (game.Screen == ScreenState.Victory || game.Screen == ScreenState.Defeat);
            foreach (var corner in cornerGroups)
                corner.alpha = clearCorners ? 0 : 1;
            if (!game.IsPractice)
            {
                var balance = waterIconRect.parent.GetComponent<Canvas>();
                balance.enabled = !hidden;
                balance.overrideSorting = game.Screen == ScreenState.Shop;
                if (balance.overrideSorting) balance.sortingOrder = 80;
                balance.gameObject.SetActive(!clearCorners);
            }
            // The loadout has its own resume button inside the safe area.
            pauseButton.gameObject.SetActive(!game.InRoomRange && game.Screen != ScreenState.Bag);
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
            if (!value && !keepHealthFeedback)
            {
                healthFeedback?.Clear();
                bossFeedback?.Clear();
            }
        }

        Text progressLabel;
        readonly List<(string key, MagicItem item, int water)> notices = new();
        float noticeUntil;
        int shownProgress = -1;

        internal void NotifyProgress(string key, MagicItem item = MagicItem.None, int water = 0)
        {
            if (Time.time >= noticeUntil) notices.Clear();
            notices.Add((key, item, water));
            noticeUntil = Time.time + 4f;
            shownProgress = -1;
        }

        string NoticeText() => string.Join("\n", notices.ConvertAll(n =>
            n.item != MagicItem.None ? Loc.Format(n.key, GameText.Magic(n.item)) :
            n.water != 0 ? Loc.Format(n.key, Loc.Format("contract.prize", n.water)) : Loc.T(n.key)));

        Text CreateHint(string labelName, int size, TextAnchor alignment)
        {
            var label = Instantiate(timerText, timerText.transform.parent, false);
            label.name = labelName;
            LanguageFonts.Apply(label);
            label.fontSize = label.resizeTextMaxSize = size;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 16;
            label.alignment = alignment;
            label.raycastTarget = false;
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.one;
            return label;
        }

        void SyncContract()
        {
            if (game.IsPractice) return;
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
                progressLabel = CreateHint("Contract progress", 25, TextAnchor.UpperRight);
                var rect = progressLabel.rectTransform;
                rect.pivot = Vector2.one;
                rect.anchoredPosition = new Vector2(-75, -260);
                rect.sizeDelta = new Vector2(670, 166);
            }
            progressLabel.enabled = true;
            int value = notify ? -2 : contract.Progress;
            if (value == shownProgress) return;
            shownProgress = value;
            progressLabel.text = notify ? NoticeText() :
                $"{GameText.ContractName(contract)}  ·  {GameText.Goal(contract)} {value}/{contract.Target}\n{GameText.Penalty(contract)}";
        }

        LandscapeTonePreview tonePreview;
        Text toneHint;
        int shownTone = -1;

        void SyncToneHint()
        {
            if (!game.Playing || game.Director.EliteKills > 0 || (game.Boss && game.Boss.Hp > 0))
            {
                if (toneHint) toneHint.enabled = false;
                return;
            }
            if (!toneHint)
            {
                toneHint = CreateHint("Test palette shortcuts", 27, TextAnchor.MiddleRight);
                var rect = toneHint.rectTransform;
                rect.pivot = new Vector2(1,.5f);
                rect.sizeDelta = new Vector2(540,54);
                var timer = timerText.rectTransform;
                rect.anchoredPosition = timer.anchoredPosition + Vector2.right * (timer.rect.xMin - 16f);
            }
            toneHint.enabled = true;
            int tone = (int)tonePreview.Selection;
            if (shownTone == tone) return;
            shownTone = tone;
            toneHint.text = Loc.Format("room.testKeys", Loc.T($"room.tone{tone}"));
        }

        GameLanguage shownLanguage;

        void SyncValues()
        {
            // Also applies to a paused or temporarily hidden HUD, without rebuilding the scene.
            if (shownLanguage != Loc.Current)
            {
                shownLanguage = Loc.Current;
                shownMode = default;
                shownTone = -1;
                shownWeapon = default;
                shownExitDistance = shownProgress = -1;
                if (attackModeLabel) LanguageFonts.Apply(attackModeLabel);
                if (interactionPromptLabel) LanguageFonts.Apply(interactionPromptLabel);
                if (toneHint) LanguageFonts.Apply(toneHint);
                if (progressLabel) LanguageFonts.Apply(progressLabel);
                if (exitLabel) LanguageFonts.Apply(exitLabel);
            }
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

            if (game.InRoomRange)
            {
                var cross = reticle.rectTransform;
                Vector2 area = ((RectTransform)cross.parent).rect.size;
                Vector2 point = new Vector2(.5f, .5f) + game.RackGaze;
                cross.anchorMin = cross.anchorMax = point;
                if (interactionPromptLabel && interactionPromptLabel.gameObject.activeSelf)
                {
                    var label = interactionPromptLabel.rectTransform;
                    float halfWidth = .5f * interactionPromptLabel.preferredWidth + 16f;
                    float margin = Mathf.Min(.5f, halfWidth / Mathf.Max(1f, area.x));
                    point.x = Mathf.Clamp(point.x, margin, 1f - margin);
                    label.anchorMin = label.anchorMax = point;
                    label.anchoredPosition = Vector2.up * (point.y * area.y < 132f ? 86f : -86f);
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
            if (xp != shownExperience) SetExperience(xp.Xp, xp.Need, xp.Level);
            if (experience.Value != experienceTarget)
            {
                float t = Mathf.Clamp01((float)(Time.unscaledTimeAsDouble - experienceStarted) / .18f);
                experience.SetValue(t >= 1f ? experienceTarget :
                    Mathf.Lerp(experienceFrom, experienceTarget, 1f - (1f - t) * (1f - t)));
            }
            if (tonePreview) SyncToneHint();
            SyncContract();
            int seconds = Mathf.CeilToInt(game.Director.BossRemaining);
            if (seconds != shownSeconds)
            {
                SetTime(seconds);
                shownSeconds = seconds;
            }
            var gun = game.Gun;
            if (gun == null) return; // The tavern preloads its HUD before selecting the first weapon.
            SyncAttackMode(gun);
            var weapon = (gun.Ammo, gun.Capacity, reloading: gun.ReloadLeft > 0f);
            if (weapon != shownWeapon)
            {
                if (weapon.reloading)
                {
                    LanguageFonts.Apply(ammoText);
                    SetText(ammoText, Loc.T("battle.reload"));
                }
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
                if (item == shownItems[i] && selectedSlot == gun.LastFiredSlot) continue;
                slotSelection[i].enabled = gun.IsBulletSlot(slot) && slot == gun.LastFiredSlot;
                PartVisualLibrary.BindIcon(slotIcons[i], game.Menus.PartVisuals, item?.Kind);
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
            bool visible = current > 0f && max > 0f;
            bool entering = visible && !boss.gameObject.activeSelf;
            float normalized = Fraction(current, max);
            if (bossFeedback == null) boss.SetValue(normalized);
            else if (entering || !visible || !isActiveAndEnabled) bossFeedback.Snap(normalized);
            else bossFeedback.Change(normalized, Time.unscaledTimeAsDouble);
            if (visible) SetHealthLabel(bossText, current, max);
            if (entering && bossAppearance)
            {
                bossEntrance = 0f;
                DrawBossEntrance();
            }
            boss.gameObject.SetActive(visible);
        }

        void DrawBossEntrance()
        {
            float t = Mathf.SmoothStep(0f, 1f, bossEntrance);
            bossAppearance.alpha = game && game.Screen == ScreenState.Pause ? 0f : Mathf.Lerp(.15f, 1f, t);
            ((RectTransform)boss.transform).anchoredPosition = bossHome + Vector2.up * (8f * (1f - t));
        }

        public void SetHealth(int current, int max)
        {
            float normalized = Fraction(current, max);
            if (healthFeedback == null) health.SetValue(normalized);
            else healthFeedback.Snap(normalized);
            PlayerHealthLabel(current, max);
        }

        internal void AnimateHealth(float current, float max)
        {
            PlayerHealthLabel(current, max);
            float normalized = Fraction(current, max);
            if (isActiveAndEnabled) healthFeedback.Change(normalized, Time.unscaledTimeAsDouble);
            else healthFeedback.Snap(normalized);
        }

        internal void RefreshShield() => PlayerHealthLabel(game.Hp, PlayerDef.MaxHp);

        void PlayerHealthLabel(float current, float max)
        {
            if (!game || game.Shield <= 0f) { SetHealthLabel(healthText, current, max); return; }
            SetText(healthText, $"{Mathf.CeilToInt(current)} / {Mathf.CeilToInt(max)}  +{game.Shield:0.##}");
        }

        static void SetHealthLabel(Text label, float current, float max)
            => SetText(label, $"{Mathf.CeilToInt(current)} / {Mathf.CeilToInt(max)}");

        public void SetExperience(int current, int max, int level)
        {
            experienceTarget = Fraction(current, max);
            // On level-up the new gauge grows from empty, never draining the previous level.
            if (game && shownExperience.need > 0 && level >= shownExperience.level)
            {
                experienceFrom = level > shownExperience.level ? 0f : experience.Value;
                experienceStarted = Time.unscaledTimeAsDouble;
                experience.SetValue(experienceFrom);
                experience.Stir(experienceTarget - experienceFrom);
            }
            else
            {
                experience.SetValue(experienceTarget);
                experience.Stir(0f);
            }
            shownExperience = (current, max, level);
            SetText(levelText, $"Lv.{level}");
        }

        public void SetTime(int seconds) => SetText(timerText, $"{seconds / 60:00}:{seconds % 60:00}");
        public void SetAmmo(int current, int max)
        {
            ammoText.font = timerText.font;
            SetText(ammoText, $"{current}/{max}");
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
                exitLabel.text = Loc.Format("battle.distance", metres);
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

        Text iconStyleHint;
        float iconStyleUntil;

        void PreviewIconStyle()
        {
            game.Menus.ToggleIconStyle();
            if (!game.Playing) return;
            if (!iconStyleHint)
            {
                iconStyleHint = Instantiate(interactionPromptLabel, transform, false);
                iconStyleHint.name = "Icon style";
                iconStyleHint.rectTransform.anchoredPosition = Vector2.up * 160f;
                iconStyleHint.fontSize = 30;
            }
            LanguageFonts.Apply(iconStyleHint);
            iconStyleHint.text = Loc.T(PartVisualLibrary.IconStyleKey);
            iconStyleHint.gameObject.SetActive(true);
            iconStyleUntil = Time.unscaledTime + 1.5f;
        }

        // The session stops at the threshold. Keep the last HUD frame during the fade,
        // and reverse from the current opacity if the player immediately steps back in.
        void UpdateRangeFade()
        {
            bool inside = game.enabled;
            if (!inside) visibility.blocksRaycasts = visibility.interactable = false;
            float dt = Time.timeScale == 0f && !inside ? Time.unscaledDeltaTime : Time.deltaTime;
            float duration = inside ? RangeFadeIn : RangeFadeOut;
            rangeFade = Mathf.MoveTowards(rangeFade, inside ? 1f : 0f, Mathf.Min(dt, .05f) / duration);
            visibility.alpha = GameSettings.Current.immersive ? 0f : RangeAlpha;
            if (!inside && rangeFade == 0f) gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (game)
            {
                if (game.InRoomRange && game.Playing)
                {
                    UpdateRangeFade();
                    if (!game.enabled) return;
                }
                // BattleMenus is disabled during live combat, while the HUD stays active.
                if (PartVisualLibrary.IconShortcutPressed && game.Screen != ScreenState.Loading &&
                    !GetComponentInChildren<S.UI.MenuSettingsPanel>())
                    PreviewIconStyle();
                if (iconStyleHint && iconStyleHint.gameObject.activeSelf && (!game.Playing || Time.unscaledTime >= iconStyleUntil))
                    iconStyleHint.gameObject.SetActive(false);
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
            bossFeedback?.Tick(Time.unscaledTimeAsDouble);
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
                    float limit = (Mathf.Min(map.rect.width, map.rect.height) * .74f - pair.Value.rectTransform.rect.width) * .5f;
                    if (visible) pair.Value.rectTransform.anchoredPosition = position * limit;
                }
                if (pair.Value.enabled != visible) pair.Value.enabled = visible;
            }
            for (int i = 0; i < expired.Count; i++) RemoveMarker(expired[i]);
            expired.Clear();
        }
    }
}
