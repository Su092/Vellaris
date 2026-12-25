using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace S.UI
{
    public sealed class MenuSettingsPanel : MonoBehaviour
    {
        static readonly Color Ivory = new Color32(255, 247, 216, 255);
        static readonly Color Plum = new Color32(161, 71, 94, 255);
        static readonly Color Mint = new Color32(165, 234, 208, 255);
        static readonly Color Rose = new Color32(118, 61, 89, 255);
        static readonly Color Well = new Color32(128, 56, 78, 232);
        const float VisibleResolutionRows = 3.25f;
        static readonly string[] Titles = { "settings.graphics", "settings.audio", "settings.controls", "settings.gameplay", "settings.bindings" };
        static readonly string[] Actions = Array.ConvertAll((GameAction[])Enum.GetValues(typeof(GameAction)),
            action => "action." + action);
        static readonly GameLanguage[] Languages = { GameLanguage.System, GameLanguage.Simplified,
            GameLanguage.Traditional, GameLanguage.English };
        GameLanguage preview;
        SettingsValueSlide languageValue;

        string T(string id) => Loc.T(id, preview);
        const int Row = 84, ViewHeight = Row * 3, PageY = 28;
        const int FieldX = 175, FieldWidth = 288, FieldHeight = 52, ArrowX = 117;
        [SerializeField] WaveButton[] tabs;
        readonly ScrollRect[] pages = new ScrollRect[Titles.Length];
        [SerializeField] Button[] footer;
        readonly Button[] bindings = new Button[Actions.Length];
        readonly Text[] keyNames = new Text[Actions.Length];
        readonly System.Collections.Generic.List<Action> refresh = new();
        static readonly KeyCode[] Keys = (KeyCode[])Enum.GetValues(typeof(KeyCode));
        int listening = -1, listenFrame;
        internal bool Listening => listening >= 0;
        GameObject previousFocus;
        KeyCode capturedKey;
        GameSettings settings;
        Text hint, backTitle;
        Button keyPage;
        [SerializeField] Button closeButton;
        Action refreshVsync;
        [SerializeField] Font font;
        [SerializeField] Sprite rounded;
        [SerializeField] Sprite fieldArt, arrowArt;
        [SerializeField] RectTransform layout, sheet;
        float entrance = 1, pageBlend = 1;
        CanvasGroup controls;
        MenuDisplaySettings draft;
        Text sectionTitle, resolutionValue;
        SettingsValueSlide frameValue, modeValue;
        Button resolutionButton;
        int page;
        bool displayEdited;
        Action close;

        RectTransform popup, listBox, listContent;
        CanvasGroup listGroup;
        ScrollRect scroll;
        Button[] options;
        GameObject lastFocused;
        float reveal;
        bool opening;

        public void Build(Action onClose)
        {
            close = onClose;
            controls = layout.GetComponent<CanvasGroup>();
            closeButton.onClick.AddListener(CloseTopPage);
            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                tabs[i].onClick.AddListener(() => ShowPage(index));
            }

            sectionTitle = Label(sheet, "", -139, 216, 306, 80, 60, TextAnchor.MiddleLeft);
            sectionTitle.color = Color.white;
            hint = Label(sheet, "", 153, 210, 318, 64, 20, TextAnchor.MiddleRight);

            var display = Page(0, 8);
            frameValue = Stepper(display, "settings.frameCap", Y(0), delta => {
                displayEdited = true;
                draft.VSync = false;
                refreshVsync();
                draft.FrameIndex = Cycle(draft.FrameIndex, delta, MenuDisplaySettings.FrameRates.Length);
                frameValue.Show(FrameName(), delta);
                Hint();
            });
            RowLabel(display, "settings.resolution", Y(1));
            resolutionButton = MakeButton(display, "分辨率列表", FieldX, Y(1), FieldWidth, FieldHeight, Color.white, ToggleList, fieldArt);
            resolutionValue = Label(resolutionButton.transform, "", -9, 0, 196, 54, 32, TextAnchor.MiddleCenter);
            Arrow(resolutionButton.transform, 0);
            modeValue = Stepper(display, "settings.window", Y(2), delta => {
                displayEdited = true;
                draft.ChangeMode(delta);
                modeValue.Show(ModeName(), delta);
                resolutionValue.text = SizeName(draft.SizeIndex);
            });
            refreshVsync = CheckBox(display, "settings.vsync", 3, () => draft.VSync, v => {
                draft.VSync = v;
                frameValue.Show(FrameName());
                displayEdited = true;
                Hint();
            });
            Range(display, "settings.gamma", 4, -100, 100, () => settings.gamma, v => settings.gamma = v);
            Range(display, "settings.textSize", 5, 50, 200, () => settings.textSize, v => settings.textSize = v);
            CheckBox(display, "settings.eyeCare", 6, () => settings.eyeCare, v => settings.eyeCare = v);

            var reset = MakeButton(display, "恢复默认", 0, Y(7), FieldWidth, FieldHeight, Color.white, () => {
                LoadDraft(true);
                hint.text = T("settings.resetHint");
            }, fieldArt);
            Label(reset.transform, "settings.reset", 0, 0, 265, 54, 28, TextAnchor.MiddleCenter);

            var audio = Page(1, 4);
            Range(audio, "settings.master", 0, 0, 100, () => settings.master, v => settings.master = v);
            Range(audio, "settings.sound", 1, 0, 100, () => settings.sound, v => settings.sound = v);
            Range(audio, "settings.music", 2, 0, 100, () => settings.music, v => settings.music = v);
            CheckBox(audio, "settings.mute", 3, () => settings.muteInBackground, v => settings.muteInBackground = v);

            var input = Page(2, 7);
            Range(input, "settings.sensitivity", 0, 1, 200, () => settings.sensitivity, v => settings.sensitivity = v);
            Range(input, "settings.horizontal", 1, 1, 200, () => settings.horizontal, v => settings.horizontal = v, true);
            Range(input, "settings.vertical", 2, 1, 200, () => settings.vertical, v => settings.vertical = v, true);
            CheckBox(input, "settings.invertX", 3, () => settings.invertX, v => settings.invertX = v);
            CheckBox(input, "settings.invertY", 4, () => settings.invertY, v => settings.invertY = v);
            Choice(input, "settings.assist", 5, () => settings.assist, v => settings.assist = v, "settings.off", "settings.low", "settings.medium", "settings.high");
            RowLabel(input, "settings.bindings", Y(6));
            keyPage = MakeButton(input, Loc.Source("settings.rebind"), FieldX, Y(6), FieldWidth, FieldHeight, Color.white, () => {
                ShowPage(4);
                MenuNavigation.Open(bindings[0]);
            }, fieldArt);
            Label(keyPage.transform, "settings.rebind", 0, 0, 218, 60, 27, TextAnchor.MiddleCenter);
            Arrow(keyPage.transform, 90);

            var play = Page(3, 5);
            languageValue = Stepper(play, "settings.language", Y(0), delta => {
                int index = Array.IndexOf(Languages, settings.language);
                settings.language = Languages[Cycle(index, delta, Languages.Length)];
                RefreshLanguage();
            });
            CheckBox(play, "settings.immersive", 1, () => settings.immersive, v => settings.immersive = v);
            Choice(play, "settings.damage", 2, () => settings.damageSize, v => settings.damageSize = v, "settings.off", "settings.small", "settings.large");
            Range(play, "settings.effects", 3, 0, 100, () => settings.effects, v => settings.effects = v);
            Choice(play, "settings.map", 4, () => settings.followPlayer ? 1 : 0,
                v => settings.followPlayer = v == 1, "settings.forward", "settings.follow");

            var keys = Page(4, Actions.Length);
            for (int i = 0; i < Actions.Length; i++)
            {
                int index = i;
                RowLabel(keys, Actions[i], Y(i));
                bindings[i] = MakeButton(keys, Loc.Source(Actions[i]), FieldX, Y(i), FieldWidth, FieldHeight, Color.white, () => Listen(index), fieldArt);
                keyNames[i] = Label(bindings[i].transform, "", 0, 0, 262, 54, 26, TextAnchor.MiddleCenter);
            }
            foreach (var list in pages)
                foreach (RectTransform child in list.content)
                    child.anchorMin = child.anchorMax = new Vector2(.5f, 1);

            backTitle = Label(footer[0].transform, "", 0, -2, 170, 58, 38, TextAnchor.MiddleCenter);
            backTitle.color = new Color32(207, 110, 125, 255);
            Label(footer[1].transform, "common.save", 0, -2, 170, 58, 38, TextAnchor.MiddleCenter).color = Color.white;
            footer[0].onClick.AddListener(Back);
            footer[1].onClick.AddListener(() => {
                if (displayEdited) draft.Apply(true);
                settings.Save();
                close();
            });

            if (GetComponentInParent<BattleLiquidPreview>() is { } preview)
            {
                preview.RegisterFill(layout.Find("Panel fill").GetComponent<Image>());
                foreach (var image in sheet.GetComponentsInChildren<Image>(true))
                    if (image.sprite == fieldArt) preview.RegisterFill(image);
            }
        }

        public void Open()
        {
            BattleLiquidPreview.BeforeOpen(this);
            gameObject.SetActive(true);
            listening = -1;
            capturedKey = KeyCode.None;
            controls.interactable = true;
            LoadDraft(false);
            foreach (var list in pages)
            {
                list.StopMovement();
                list.content.anchoredPosition = Vector2.zero;
            }
            entrance = 0;
            layout.localScale = Vector3.one * 0.96f;
            controls.alpha = 0;
            ShowPage(0);
            MenuNavigation.Open(tabs[0]);
        }

        void LoadDraft(bool defaults)
        {
            settings = defaults ? new GameSettings() : GameSettings.Load();
            draft = new MenuDisplaySettings(defaults);
            displayEdited = defaults;
            RefreshLanguage();
        }

        void RefreshLanguage()
        {
            // Preview only in this panel. Back / Esc can discard the entire draft without
            // changing the world, pausing animations, or overwriting unsaved controls.
            preview = Loc.Resolve(settings.language);
            foreach (var label in GetComponentsInChildren<Text>(true))
                label.font = preview == GameLanguage.Simplified ? font : LanguageFonts.For(preview);
            languageValue.Show(settings.language switch
            {
                GameLanguage.Simplified => "简体中文",
                GameLanguage.Traditional => "繁體中文",
                GameLanguage.English => "English",
                _ => T("settings.system")
            });
            RefreshHeadings();
            frameValue.Show(FrameName());
            modeValue.Show(ModeName());
            resolutionValue.text = SizeName(draft.SizeIndex);
            foreach (var draw in refresh) draw();
            RefreshKeys();
        }

        void ShowPage(int index)
        {
            page = index;
            pageBlend = 0;
            previousFocus = null;
            pages[page].GetComponent<CanvasGroup>().alpha = 0;
            RefreshHeadings();
            for (int i = 0; i < pages.Length; i++)
                pages[i].gameObject.SetActive(i == page);
            LinkRows(page == 4 ? 2 : page);
            for (int i = 0; i < tabs.Length; i++)
                tabs[i].transform.Find("Glyph").GetComponent<Image>().color =
                    i == (page == 4 ? 2 : page) ? Color.white : new Color(1, 1, 1, .82f);
        }

        // Automatic navigation can jump directly to the fixed footer across clipped rows.
        void LinkRows(int activeTab)
        {
            var fields = pages[page].content.GetComponentsInChildren<Selectable>(true);
            static void Link(Selectable[] row, Selectable up, Selectable down)
            {
                for (int i = 0; i < row.Length; i++)
                    row[i].navigation = new Navigation {
                        mode = Navigation.Mode.Explicit, selectOnUp = up, selectOnDown = down,
                        selectOnLeft = i > 0 ? row[i - 1] : null,
                        selectOnRight = i + 1 < row.Length ? row[i + 1] : null
                    };
            }
            Link(tabs, null, fields[0]);
            Link(footer, fields[fields.Length - 1], null);
            for (int i = 0; i < fields.Length; i++)
            {
                bool stepper = fields[i].transform.parent != pages[page].content && fields[i] is Button;
                int end = stepper ? i + 1 : i;
                Link(stepper ? new[] { fields[i], fields[end] } : new[] { fields[i] },
                    i == 0 ? tabs[activeTab] : fields[i - 1],
                    end + 1 == fields.Length ? footer[1] : fields[end + 1]);
                i = end;
            }
        }

        void CloseTopPage()
        {
            if (popup) opening = false;
            else if (listening >= 0) CaptureKey(KeyCode.Escape);
            else Back();
        }

        void Back()
        {
            if (page != 4) { close(); return; }
            ShowPage(2);
            MenuNavigation.Open(keyPage);
        }

        void RefreshHeadings()
        {
            sectionTitle.text = T(Titles[page]);
            backTitle.text = T(page == 4 ? "settings.up" : "common.back");
            Hint();
        }

        void Hint()
        {
            hint.text = page switch {
                2 => T("settings.controlsHint"),
                3 => T("settings.playHint"),
                4 => T("settings.keysHint"),
                _ => ""
            };
        }

        static int Y(int row) => -Row / 2 - row * Row;

        RectTransform Page(int index, int rows)
        {
            var root = Place(sheet, Loc.Source(Titles[index]) + "选项", 0, PageY, 700, ViewHeight);
            root.gameObject.AddComponent<CanvasGroup>();
            var viewport = Place(root, "Viewport", 0, 0, 696, ViewHeight);
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = Place(viewport, "Rows", 0, 0, 696, Row * rows);
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, 1);
            var list = pages[index] = root.gameObject.AddComponent<ScrollRect>();
            list.viewport = viewport;
            list.content = content;
            list.horizontal = false;
            list.vertical = rows * Row > ViewHeight;
            list.scrollSensitivity = Row;
            list.movementType = ScrollRect.MovementType.Clamped;
            if (list.vertical)
            {
                var rail = Picture(root, "滚动条", 338, 0, 16, ViewHeight, rounded, Color.clear);
                rail.type = Image.Type.Sliced;
                rail.raycastTarget = true;
                var thumb = Picture(rail.transform, "滑块", 0, 0, 4, 1, rounded, new Color(1, 1, 1, .20f));
                thumb.type = Image.Type.Sliced;
                Fill(thumb.rectTransform);
                thumb.rectTransform.sizeDelta = new Vector2(-12, 0);
                var bar = rail.gameObject.AddComponent<Scrollbar>();
                bar.handleRect = thumb.rectTransform;
                bar.targetGraphic = thumb;
                bar.direction = Scrollbar.Direction.BottomToTop;
                bar.navigation = new Navigation { mode = Navigation.Mode.None };
                list.verticalScrollbar = bar;
            }
            return content;
        }

        void Choice(Transform parent, string caption, int row, Func<int> get, Action<int> set, params string[] values)
        {
            SettingsValueSlide field = null;
            field = Stepper(parent, caption, Y(row), delta => {
                set(Cycle(get(), delta, values.Length));
                field.Show(T(values[get()]), delta);
            });
            refresh.Add(() => field.Show(T(values[get()])));
        }

        Action CheckBox(Transform parent, string caption, int row, Func<bool> get, Action<bool> set)
        {
            RowLabel(parent, caption, Y(row));
            var button = MakeButton(parent, Loc.Source(caption), FieldX, Y(row), FieldWidth, FieldHeight, Color.white, null, fieldArt);
            var box = Picture(button.transform, "Box", -52, 0, 32, 32, rounded, Ivory);
            box.type = Image.Type.Sliced;
            var inner = Picture(box.transform, "Inset", 0, 0, 26, 26, rounded, Plum);
            inner.type = Image.Type.Sliced;
            var check = Place(inner.transform, "Check", 0, 0, 28, 28);
            Picture(check, "Short", -6, -3, 5, 13, null, Mint).rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            Picture(check, "Long", 3, 1, 5, 22, null, Mint).rectTransform.localRotation = Quaternion.Euler(0, 0, -40);
            var value = Label(button.transform, "", 25, 0, 126, 58, 27, TextAnchor.MiddleCenter);
            void Draw()
            {
                check.gameObject.SetActive(get());
                value.text = T(get() ? "settings.enabled" : "settings.disabled");
                value.color = get() ? Mint : Ivory;
            }
            button.onClick.AddListener(() => { set(!get()); Draw(); });
            refresh.Add(Draw);
            return Draw;
        }

        void Range(Transform parent, string caption, int row, int min, int max, Func<int> get, Action<int> set, bool sub = false)
        {
            int y = Y(row);
            if (sub) Label(parent, caption, -136, y, 257, 58, 32, TextAnchor.MiddleLeft).color = Mint;
            else RowLabel(parent, caption, y);
            var field = Picture(parent, Loc.Source(caption), FieldX, y, FieldWidth, FieldHeight, fieldArt, Color.white);
            var value = Label(field.transform, "", 92, 0, 94, 52, 23, TextAnchor.MiddleCenter);
            var hit = Picture(field.transform, "Slider", -47, 0, 184, 52, null, Color.clear);
            hit.raycastTarget = true;
            var rail = Picture(hit.transform, "Track", 0, 0, 156, 10, rounded, Rose);
            rail.type = Image.Type.Sliced;
            var fill = Picture(rail.transform, "Fill", 0, 0, 0, 0, rounded, Mint);
            fill.type = Image.Type.Sliced;
            var handleArea = Place(hit.transform, "Handle area", 0, 0, 156, 32);
            var handle = Picture(handleArea, "Handle", 0, 0, 25, 0, rounded, Color.white);
            handle.type = Image.Type.Sliced;
            var slider = hit.gameObject.AddComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = true;
            slider.targetGraphic = handle;
            var colors = slider.colors;
            colors.normalColor = Ivory;
            colors.highlightedColor = colors.selectedColor = Mint;
            slider.colors = colors;
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            void Draw()
            {
                slider.SetValueWithoutNotify(get());
                value.text = (min < 0 && get() > 0 ? "+" : "") + get() + "%";
            }
            slider.onValueChanged.AddListener(v => { set((int)v); Draw(); });
            refresh.Add(Draw);
        }

        void RefreshKeys()
        {
            for (int i = 0; i < bindings.Length; i++)
            {
                keyNames[i].text = GameSettings.Caption(settings.keys[i], preview);
                keyNames[i].color = Ivory;
            }
        }

        void Listen(int index)
        {
            listening = index;
            listenFrame = Time.frameCount;
            controls.interactable = false;
            MenuNavigation.Open();
            keyNames[index].color = Mint;
            keyNames[index].text = T("settings.press");
            hint.text = T("settings.listen");
        }

        void ReadBinding()
        {
            // The click used for binding must not also activate the control underneath it.
            if (capturedKey != KeyCode.None)
            {
                if (Input.GetKey(capturedKey) || Input.GetKeyUp(capturedKey)) return;
                controls.interactable = true;
                MenuNavigation.Open(bindings[listening]);
                capturedKey = KeyCode.None;
                listening = -1;
                return;
            }
            if (Time.frameCount == listenFrame || !Input.anyKeyDown) return;
            // Clicking the backdrop cancels listening instead of binding Mouse0.
            if (Input.GetMouseButtonDown(0))
            {
                var canvas = closeButton.image.canvas;
                var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                if (!RectTransformUtility.RectangleContainsScreenPoint(sheet, Input.mousePosition, camera)) return;
            }
            CaptureKey(Input.GetKeyDown(KeyCode.Escape) ? KeyCode.Escape :
                Array.Find(Keys, key => key != KeyCode.None && Input.GetKeyDown(key)));
        }

        internal void CaptureKey(KeyCode key)
        {
            if (listening < 0) return;
            Hint();
            if (key != KeyCode.Escape)
            {
                if (!GameSettings.Allowed(key)) { hint.text = T("settings.invalid"); return; }
                int index = Array.IndexOf(settings.keys, key);
                if (index >= 0 && index != listening) hint.text = Loc.FormatFor(preview, "settings.swapped", T(Actions[index]));
                settings.Bind(listening, key);
            }
            RefreshKeys();
            capturedKey = key;
        }

        void KeepVisible()
        {
            var focus = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            if (focus == previousFocus) return;
            previousFocus = focus;
            var list = pages[page];
            if (!focus || !list.vertical || !focus.transform.IsChildOf(list.content)) return;
            float center = -list.content.InverseTransformPoint(focus.transform.position).y;
            float offset = list.content.anchoredPosition.y;
            float target = Mathf.Clamp(offset, center + Row / 2 - ViewHeight, center - Row / 2);
            if (Mathf.Approximately(offset, target)) return;
            list.StopMovement();
            list.content.anchoredPosition = Vector2.up * target;
        }

        static int Cycle(int current, int delta, int count) => (current + delta + count) % count;

        string FrameName()
        {
            int fps = MenuDisplaySettings.FrameRates[draft.FrameIndex];
            if (draft.VSync) return T("settings.vsync");
            return fps < 0 ? T("settings.unlimited") : fps + " FPS";
        }

        string ModeName()
        {
            var mode = draft.Modes[draft.ModeIndex];
            return mode == FullScreenMode.Windowed ? T("settings.windowed") :
                mode == FullScreenMode.ExclusiveFullScreen ? T("settings.fullscreen") : T("settings.borderless");
        }

        string SizeName(int index)
        {
            var size = draft.Sizes[index];
            return $"{size.x}×{size.y}";
        }

        void RowLabel(Transform parent, string name, int y)
        {
            Label(parent, name, -140, y, 304, 68, Loc.Source(name).Length > 5 ? 39 : 49, TextAnchor.MiddleLeft);
        }

        SettingsValueSlide Stepper(Transform parent, string name, int y, Action<int> change)
        {
            RowLabel(parent, name, y);
            var field = Picture(parent, Loc.Source(name), FieldX, y, FieldWidth, FieldHeight, fieldArt, Color.white);
            var clip = Place(field.transform, "Value viewport", 0, 0, 192, 54);
            clip.gameObject.AddComponent<RectMask2D>();
            var back = Label(clip, "", 0, 0, 180, 54, 39, TextAnchor.MiddleCenter);
            var front = Label(clip, "", 0, 0, 180, 54, 39, TextAnchor.MiddleCenter);
            front.name = "当前值";
            var slide = clip.gameObject.AddComponent<SettingsValueSlide>();
            slide.Bind(front, back);
            foreach (int direction in new[] { -1, 1 })
            {
                var button = MakeButton(field.transform, direction < 0 ? "上一项" : "下一项",
                    direction * ArrowX, 0, 36, 40, Color.white, () => change(direction), arrowArt);
                button.transform.localRotation = Quaternion.Euler(0, 0, direction * 90);
                button.image.raycastPadding = new Vector4(-10, -8, -10, -8);
            }
            return slide;
        }

        void Arrow(Transform parent, int angle)
        {
            var image = Picture(parent, "Arrow", ArrowX, 0, 40, 36, arrowArt, Color.white);
            image.rectTransform.localRotation = Quaternion.Euler(0, 0, angle);
        }

        void ToggleList()
        {
            if (popup) { opening = false; return; }
            BattleLiquidPreview.BeforeOpen(this);
            pages[0].StopMovement();
            controls.interactable = false;
            popup = Place(transform, "Resolution popup", 0, 0, 0, 0);
            Fill(popup);
            var outside = popup.gameObject.AddComponent<Image>();
            outside.color = Color.clear;
            var dismiss = popup.gameObject.AddComponent<Button>();
            dismiss.transition = Selectable.Transition.None;
            dismiss.navigation = new Navigation { mode = Navigation.Mode.None };
            dismiss.onClick.AddListener(() => opening = false);

            int count = draft.Sizes.Count;
            float height = Mathf.Min(count, VisibleResolutionRows) * 44 + 12;
            int y = Mathf.RoundToInt(transform.InverseTransformPoint(resolutionButton.transform.position).y);
            var box = Picture(popup, "Resolution options", FieldX, y - 29, FieldWidth, height, rounded, Well);
            box.type = Image.Type.Sliced;
            box.raycastTarget = true;
            listBox = box.rectTransform;
            listBox.pivot = new Vector2(0.5f, 1f);
            listGroup = box.gameObject.AddComponent<CanvasGroup>();
            var view = Place(listBox, "Viewport", 0, 0, 0, 0);
            Fill(view);
            view.offsetMin = new Vector2(7, 6);
            view.offsetMax = new Vector2(-7, -6);
            view.gameObject.AddComponent<RectMask2D>();
            listContent = Place(view, "Sizes", 0, 0, FieldWidth - 14, count * 44);
            listContent.anchorMin = listContent.anchorMax = listContent.pivot = new Vector2(0.5f, 1);
            options = new Button[count];
            for (int i = 0; i < count; i++)
            {
                int index = i;
                var option = MakeButton(listContent, SizeName(i), 0, -22 - 44 * i, FieldWidth - 20, 42,
                    Plum, () => {
                        if (!opening) return;
                        displayEdited |= draft.SizeIndex != index;
                        draft.SizeIndex = index;
                        resolutionValue.text = SizeName(index);
                        opening = false;
                    });
                var rt = (RectTransform)option.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1);
                Label(rt, "", 0, 0, FieldWidth - 26, 42, 24, TextAnchor.MiddleCenter).text = SizeName(i);
                options[i] = option;
            }
            scroll = box.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = view;
            scroll.content = listContent;
            scroll.horizontal = false;
            scroll.scrollSensitivity = 32;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            // Keep the viewport at its full layout size while its parent unfolds.
            for (int i = 0; i < count; i++)
                options[i].navigation = new Navigation { mode = Navigation.Mode.Explicit,
                    selectOnUp = options[Mathf.Max(0, i - 1)], selectOnDown = options[Mathf.Min(count - 1, i + 1)] };
            opening = true;
            reveal = 0;
            DrawList();
            // Keep the saved resolution in view without focusing a row.
            listContent.anchoredPosition = Vector2.up * Mathf.Max(0, draft.SizeIndex + 1 - VisibleResolutionRows) * 44;
            MenuNavigation.Open(options[draft.SizeIndex]);
            lastFocused = null;
        }

        void Update()
        {
            if (listening >= 0) { ReadBinding(); return; }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (popup) opening = false;
                else { Back(); return; }
            }
            float dt = Time.unscaledDeltaTime;
            if (entrance < 1f)
            {
                entrance = Mathf.Min(1f, entrance + dt / .20f);
                float eased = 1f - Mathf.Pow(1f - entrance, 3);
                layout.localScale = Vector3.one * Mathf.Lerp(.96f, 1, eased);
                controls.alpha = eased;
            }
            if (pageBlend < 1f)
            {
                pageBlend = Mathf.Min(1f, pageBlend + dt / .18f);
                float eased = Mathf.SmoothStep(0f, 1f, pageBlend);
                pages[page].GetComponent<CanvasGroup>().alpha = eased;
                ((RectTransform)pages[page].transform).anchoredPosition = Vector2.up * (PageY - (1 - eased) * 9);
            }
            if (!popup) { KeepVisible(); return; }
            reveal = Mathf.MoveTowards(reveal, opening ? 1f : 0f, Time.unscaledDeltaTime / 0.19f);
            DrawList();
            var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            if (selected && selected != lastFocused && selected.transform.parent == listContent)
            {
                lastFocused = selected;
                int index = selected.transform.GetSiblingIndex();
                float offset = listContent.anchoredPosition.y;
                float visible = Mathf.Min(VisibleResolutionRows, options.Length) * 44;
                listContent.anchoredPosition = new Vector2(0, Mathf.Clamp(offset, (index + 1) * 44 - visible, index * 44));
                scroll.StopMovement();
            }
            if (!opening && reveal == 0f)
            {
                popup.gameObject.SetActive(false);
                Destroy(popup.gameObject);
                popup = null;
                controls.interactable = true;
                MenuNavigation.Open(resolutionButton);
            }
        }

        void DrawList()
        {
            float eased = 1f - Mathf.Pow(1f - reveal, 3);
            listBox.localScale = new Vector3(1, Mathf.Lerp(0.70f, 1, eased), 1);
            listGroup.alpha = eased;
        }


        internal static void Fill(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        internal static RectTransform Place(Transform parent, string name, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(w, h);
            rect.anchoredPosition = new Vector2(x, y);
            return rect;
        }

        static Image Picture(Transform parent, string name, int x, int y, int w, float h, Sprite sprite, Color tint)
        {
            var image = Place(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = tint;
            image.raycastTarget = false;
            return image;
        }

        Text Label(Transform parent, string caption, int x, int y, int w, int h, int size, TextAnchor align)
        {
            var label = Place(parent, "Label", x, y, w, h).gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 16;
            label.resizeTextMaxSize = size;
            label.alignment = align;
            if (caption.Length > 0) refresh.Add(() => label.text = T(caption));
            label.color = Ivory;
            label.raycastTarget = false;
            return label;
        }

        WaveButton MakeButton(Transform parent, string name, float x, int y, int w, int h, Color tint,
            UnityAction action, Sprite art = null)
        {
            var rect = Place(parent, name, x, y, w, h);
            var image = rect.gameObject.AddComponent<StartMenuButtonSurface>();
            image.sprite = art ? art : rounded;
            image.type = art ? Image.Type.Simple : Image.Type.Sliced;
            var button = rect.gameObject.AddComponent<WaveButton>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = tint;
            colors.highlightedColor = colors.selectedColor = art ? new Color(1, .83f, .84f) : Color.Lerp(tint, Rose, 0.5f) * 1.20f;
            colors.pressedColor = Color.Lerp(tint, Plum, .25f);
            colors.disabledColor = tint;
            button.colors = colors;
            if (action != null) button.onClick.AddListener(action);
            return button;
        }
    }
}
