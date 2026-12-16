using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace S.UI
{
    public sealed class MenuSettingsPanel : MonoBehaviour
    {
        static readonly Color Ivory = new Color32(255, 244, 219, 255);
        static readonly Color Plum = new Color32(81, 35, 62, 255);
        static readonly Color Mint = new Color32(165, 234, 208, 255);
        static readonly Color Rose = new Color32(118, 61, 89, 255);
        static readonly Color Well = new Color32(58, 26, 48, 255);
        const float VisibleResolutionRows = 3.25f;
        static readonly string[] Titles = { "画面", "音效", "操控及按键", "游戏性", "按键绑定" };
        static readonly string[] Actions = {
            "主要攻击模式", "攻击模式切换", "向前移动", "向后移动", "向左移动", "向右移动",
            "跳跃", "交互", "翻滚", "切换武器", "快捷切换 1", "快捷切换 2", "快捷切换 3",
            "使用道具", "切换道具", "装填", "切换视角", "背包", "显示鼠标", "靶场清零"
        };
        const int Row = 80, ViewHeight = 320;
        readonly WaveButton[] tabs = new WaveButton[4];
        readonly ScrollRect[] pages = new ScrollRect[Titles.Length];
        readonly Button[] footer = new Button[3];
        readonly Button[] bindings = new Button[Actions.Length];
        readonly Text[] keyNames = new Text[Actions.Length];
        readonly System.Collections.Generic.List<Action> refresh = new();
        static readonly KeyCode[] Keys = (KeyCode[])Enum.GetValues(typeof(KeyCode));
        int listening = -1, listenFrame;
        GameObject previousFocus;
        KeyCode capturedKey;
        GameSettings settings;
        Text hint, backTitle;
        Button keyPage, closeButton;
        Action refreshVsync;
        Font font;
        Sprite rounded, slicedTrack;
        Material arrowMaterial;
        RectTransform layout, sheet;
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

        public void Build(Button source, Sprite track, Sprite[] icons, Material arrow, Action onClose)
        {
            close = onClose;
            rounded = source.GetComponent<Image>().sprite;
            arrowMaterial = arrow;
            font = source.GetComponentInChildren<Text>().font;
            var overlay = (RectTransform)transform;
            Fill(overlay);
            gameObject.AddComponent<Image>().color = new Color32(28, 14, 28, 178);
            layout = Place(overlay, "Settings layout", 0, 0, 820, 580);
            controls = layout.gameObject.AddComponent<CanvasGroup>();
            closeButton = ProgressionPanel.CloseButton(overlay, CloseTopPage);

            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                var tab = MakeButton(layout, Titles[i], (i - 1.5f) * 202, 302, 196, 88,
                    Plum, () => ShowPage(index));
                tabs[i] = tab;
                Picture(tab.transform, "Icon", 0, 16, 46, 42, icons[i], Ivory).preserveAspect = true;
            }

            var rect = track.rect;
            var cap = Mathf.Floor(rect.height * 0.48f);
            slicedTrack = Sprite.Create(track.texture, rect, Vector2.one * 0.5f, track.pixelsPerUnit,
                0, SpriteMeshType.FullRect, new Vector4(cap + 4, cap, cap + 4, cap));
            var backing = Picture(layout, "Sheet backing", 0, 0, 816, 576, rounded, Plum);
            backing.type = Image.Type.Sliced;
            var panel = Picture(layout, "Settings sheet", 0, 0, 820, 580, slicedTrack, Color.white);
            panel.type = Image.Type.Sliced;
            sheet = panel.rectTransform;
            sectionTitle = Label(sheet, "", -199, 211, 270, 58, 42, TextAnchor.MiddleLeft);
            hint = Label(sheet, "", 140, 211, 390, 46, 21, TextAnchor.MiddleRight);
            hint.color = Mint;

            var display = Page(0, 7);
            frameValue = Stepper(display, "帧率上限", Y(0), delta => {
                displayEdited = true;
                draft.VSync = false;
                refreshVsync();
                draft.FrameIndex = Cycle(draft.FrameIndex, delta, MenuDisplaySettings.FrameRates.Length);
                frameValue.Show(FrameName(), delta);
                Hint();
            });
            RowLabel(display, "分辨率", Y(1));
            resolutionButton = MakeButton(display, "分辨率列表", 146, Y(1), 342, 62, Well, ToggleList);
            resolutionValue = Label(resolutionButton.transform, "", -16, 0, 270, 58, 29, TextAnchor.MiddleCenter);
            Arrow(resolutionButton.transform, 133, -90);
            modeValue = Stepper(display, "窗口模式", Y(2), delta => {
                displayEdited = true;
                draft.ChangeMode(delta);
                modeValue.Show(ModeName(), delta);
                resolutionValue.text = SizeName(draft.SizeIndex);
            });
            refreshVsync = CheckBox(display, "垂直同步", 3, () => draft.VSync, v => {
                draft.VSync = v;
                frameValue.Show(FrameName());
                displayEdited = true;
                Hint();
            });
            Range(display, "伽马矫正", 4, -100, 100, () => settings.gamma, v => settings.gamma = v);
            Range(display, "文本字体大小", 5, 50, 200, () => settings.textSize, v => settings.textSize = v);
            CheckBox(display, "护眼模式", 6, () => settings.eyeCare, v => settings.eyeCare = v);

            var audio = Page(1, 4);
            Range(audio, "主音量", 0, 0, 100, () => settings.master, v => settings.master = v);
            Range(audio, "音效音量", 1, 0, 100, () => settings.sound, v => settings.sound = v);
            Range(audio, "音乐音量", 2, 0, 100, () => settings.music, v => settings.music = v);
            CheckBox(audio, "后台静音", 3, () => settings.muteInBackground, v => settings.muteInBackground = v);

            var input = Page(2, 7);
            Range(input, "鼠标灵敏度", 0, 1, 200, () => settings.sensitivity, v => settings.sensitivity = v);
            Range(input, "水平灵敏度", 1, 1, 200, () => settings.horizontal, v => settings.horizontal = v, true);
            Range(input, "垂直灵敏度", 2, 1, 200, () => settings.vertical, v => settings.vertical = v, true);
            CheckBox(input, "水平反转", 3, () => settings.invertX, v => settings.invertX = v);
            CheckBox(input, "垂直反转", 4, () => settings.invertY, v => settings.invertY = v);
            Choice(input, "辅助瞄准强度", 5, () => settings.assist, v => settings.assist = v, "关", "低", "中", "高");
            RowLabel(input, "按键绑定", Y(6));
            keyPage = MakeButton(input, "修改按键", 146, Y(6), 342, 62, Well, () => {
                ShowPage(4);
                MenuNavigation.Open(bindings[0]);
            });
            Label(keyPage.transform, "修改按键", 0, 0, 218, 60, 27, TextAnchor.MiddleCenter);
            Arrow(keyPage.transform, 132, 0);

            var play = Page(3, 4);
            CheckBox(play, "沉浸模式", 0, () => settings.immersive, v => settings.immersive = v);
            Choice(play, "伤害数字", 1, () => settings.damageSize, v => settings.damageSize = v, "关", "小", "大");
            Range(play, "特效透明度", 2, 0, 100, () => settings.effects, v => settings.effects = v);
            Choice(play, "小地图指向", 3, () => settings.followPlayer ? 1 : 0,
                v => settings.followPlayer = v == 1, "指向前方", "跟随玩家");

            var keys = Page(4, Actions.Length);
            for (int i = 0; i < Actions.Length; i++)
            {
                int index = i;
                RowLabel(keys, Actions[i], Y(i));
                bindings[i] = MakeButton(keys, Actions[i], 146, Y(i), 342, 62, Well, () => Listen(index));
                keyNames[i] = Label(bindings[i].transform, "", 0, 0, 322, 58, 26, TextAnchor.MiddleCenter);
            }
            foreach (var list in pages)
                foreach (RectTransform child in list.content)
                    child.anchorMin = child.anchorMax = new Vector2(.5f, 1);

            Footer("恢复默认", -224, Rose, () => {
                LoadDraft(true);
                hint.text = "已恢复默认，保存后生效";
            });
            backTitle = Footer("返回", 0, Rose, Back);
            Footer("保存", 224, Mint, () => {
                if (displayEdited) draft.Apply(true);
                settings.Save();
                close();
            });
        }

        public void Open()
        {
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
            sectionTitle.text = Titles[page];
            backTitle.text = page == 4 ? "上一级" : "返回";
            Hint();
            for (int i = 0; i < pages.Length; i++)
                pages[i].gameObject.SetActive(i == page);
            LinkRows(page == 4 ? 2 : page);
            for (int i = 0; i < tabs.Length; i++)
                tabs[i].transform.Find("Icon").GetComponent<Image>().color = i == (page == 4 ? 2 : page) ? Mint : Ivory;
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
                    end + 1 == fields.Length ? footer[2] : fields[end + 1]);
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

        void Hint()
        {
            hint.text = page switch {
                0 => draft.VSync ? "垂直同步中，帧率跟随显示器" : "滚动查看更多",
                2 => "滚动查看更多及按键绑定",
                3 => "沉浸模式会隐藏游戏界面",
                4 => "点击按键修改，重复按键将互换",
                _ => ""
            };
        }

        static int Y(int row) => -Row / 2 - row * Row;

        RectTransform Page(int index, int rows)
        {
            var root = Place(sheet, Titles[index] + "选项", 0, 0, 720, ViewHeight);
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
            list.scrollSensitivity = 44;
            list.movementType = ScrollRect.MovementType.Clamped;
            if (list.vertical)
            {
                var rail = Picture(root, "滚动条", 350, 0, 8, ViewHeight, rounded, Well);
                rail.type = Image.Type.Sliced;
                rail.raycastTarget = true;
                var thumb = Picture(rail.transform, "滑块", 0, 0, 8, 1, rounded, Mint);
                thumb.type = Image.Type.Sliced;
                Fill(thumb.rectTransform);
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
                field.Show(values[get()], delta);
            });
            refresh.Add(() => field.Show(values[get()]));
        }

        Action CheckBox(Transform parent, string caption, int row, Func<bool> get, Action<bool> set)
        {
            RowLabel(parent, caption, Y(row));
            var button = MakeButton(parent, caption, 146, Y(row), 342, 62, Well, null);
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
                value.text = get() ? "开启" : "关闭";
                value.color = get() ? Mint : Ivory;
            }
            button.onClick.AddListener(() => { set(!get()); Draw(); });
            refresh.Add(Draw);
            return Draw;
        }

        void Range(Transform parent, string caption, int row, int min, int max, Func<int> get, Action<int> set, bool sub = false)
        {
            int y = Y(row);
            if (sub) Label(parent, caption, -170, y, 257, 58, 26, TextAnchor.MiddleLeft).color = Mint;
            else RowLabel(parent, caption, y);
            var field = Picture(parent, caption, 146, y, 342, 62, rounded, Well);
            field.type = Image.Type.Sliced;
            var value = Label(field.transform, "", 110, 0, 106, 58, 25, TextAnchor.MiddleCenter);
            var hit = Picture(field.transform, "Slider", -53, 0, 230, 60, null, Color.clear);
            hit.raycastTarget = true;
            var rail = Picture(hit.transform, "Track", 0, 0, 192, 10, rounded, Rose);
            rail.type = Image.Type.Sliced;
            var fill = Picture(rail.transform, "Fill", 0, 0, 0, 0, rounded, Mint);
            fill.type = Image.Type.Sliced;
            var handleArea = Place(hit.transform, "Handle area", 0, 0, 192, 32);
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
                keyNames[i].text = GameSettings.Caption(settings.keys[i]);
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
            keyNames[index].text = "请按下新按键";
            hint.text = "支持键盘或鼠标，Esc 取消";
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
            // A click on the close control cancels listening instead of binding Mouse0.
            if (Input.GetMouseButtonDown(0) && RectTransformUtility.RectangleContainsScreenPoint(
                (RectTransform)closeButton.transform, Input.mousePosition)) return;
            CaptureKey(Input.GetKeyDown(KeyCode.Escape) ? KeyCode.Escape :
                Array.Find(Keys, key => key != KeyCode.None && Input.GetKeyDown(key)));
        }

        internal void CaptureKey(KeyCode key)
        {
            if (listening < 0) return;
            Hint();
            if (key != KeyCode.Escape)
            {
                if (!GameSettings.Allowed(key)) { hint.text = "请使用键盘或鼠标，Esc 取消"; return; }
                int index = Array.IndexOf(settings.keys, key);
                if (index >= 0 && index != listening) hint.text = "已与「" + Actions[index] + "」互换";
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
            if (draft.VSync) return "跟随刷新率";
            return fps < 0 ? "无限制" : fps + " FPS";
        }

        string ModeName()
        {
            var mode = draft.Modes[draft.ModeIndex];
            return mode == FullScreenMode.Windowed ? "窗口化" :
                mode == FullScreenMode.ExclusiveFullScreen ? "独占全屏" : "全屏无边框";
        }

        string SizeName(int index)
        {
            var size = draft.Sizes[index];
            return $"{size.x} × {size.y}";
        }

        Text Footer(string name, int x, Color color, UnityAction action)
        {
            var button = MakeButton(sheet, name, x, -212, 184, 62, color, action);
            footer[1 + Math.Sign(x)] = button;
            var label = Label(button.transform, name, 0, 0, 164, 60, 30, TextAnchor.MiddleCenter);
            if (color == Mint) label.color = Plum;
            return label;
        }

        void RowLabel(Transform parent, string name, int y) =>
            Label(parent, name, -197, y, 270, 62, 31, TextAnchor.MiddleLeft);

        SettingsValueSlide Stepper(Transform parent, string name, int y, Action<int> change)
        {
            RowLabel(parent, name, y);
            var field = Picture(parent, name, 146, y, 342, 62, rounded, Well);
            field.type = Image.Type.Sliced;
            var clip = Place(field.transform, "Value viewport", 0, 0, 219, 58);
            clip.gameObject.AddComponent<RectMask2D>();
            var back = Label(clip, "", 0, 0, 219, 58, 29, TextAnchor.MiddleCenter);
            var front = Label(clip, "", 0, 0, 219, 58, 29, TextAnchor.MiddleCenter);
            front.name = "当前值";
            var slide = clip.gameObject.AddComponent<SettingsValueSlide>();
            slide.Bind(front, back);
            foreach (int direction in new[] { -1, 1 })
            {
                var button = MakeButton(field.transform, direction < 0 ? "上一项" : "下一项",
                    direction * 138, 0, 49, 49, Plum, () => change(direction));
                Arrow(button.transform, 0, direction < 0 ? 180 : 0);
            }
            return slide;
        }

        void Arrow(Transform parent, int x, int angle)
        {
            var image = Picture(parent, "Arrow", x, 0, 36, 36, null, Color.white);
            image.material = arrowMaterial;
            image.rectTransform.localRotation = Quaternion.Euler(0, 0, angle);
        }

        void ToggleList()
        {
            if (popup) { opening = false; return; }
            pages[0].StopMovement();
            controls.interactable = false;
            popup = Place(transform, "Resolution popup", 0, 0, 0, 0);
            Fill(popup);
            closeButton.transform.SetAsLastSibling();
            var outside = popup.gameObject.AddComponent<Image>();
            outside.color = Color.clear;
            var dismiss = popup.gameObject.AddComponent<Button>();
            dismiss.transition = Selectable.Transition.None;
            dismiss.navigation = new Navigation { mode = Navigation.Mode.None };
            dismiss.onClick.AddListener(() => opening = false);

            int count = draft.Sizes.Count;
            float height = Mathf.Min(count, VisibleResolutionRows) * 44 + 12;
            int y = Mathf.RoundToInt(transform.InverseTransformPoint(resolutionButton.transform.position).y);
            var box = Picture(popup, "Resolution options", 146, y - 35, 342, height, rounded, Well);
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
            listContent = Place(view, "Sizes", 0, 0, 328, count * 44);
            listContent.anchorMin = listContent.anchorMax = listContent.pivot = new Vector2(0.5f, 1);
            options = new Button[count];
            for (int i = 0; i < count; i++)
            {
                int index = i;
                var option = MakeButton(listContent, SizeName(i), 0, -22 - 44 * i, 322, 42,
                    Plum, () => {
                        if (!opening) return;
                        displayEdited |= draft.SizeIndex != index;
                        draft.SizeIndex = index;
                        resolutionValue.text = SizeName(index);
                        opening = false;
                    });
                var rt = (RectTransform)option.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1);
                Label(rt, SizeName(i), 0, 0, 310, 42, 24, TextAnchor.MiddleCenter);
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
                ((RectTransform)pages[page].transform).anchoredPosition = Vector2.down * (1 - eased) * 9;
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

        void OnDestroy() { if (slicedTrack) Destroy(slicedTrack); }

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
            label.alignment = align;
            label.text = caption;
            label.color = Ivory;
            label.raycastTarget = false;
            return label;
        }

        WaveButton MakeButton(Transform parent, string name, float x, int y, int w, int h, Color tint,
            UnityAction action)
        {
            var rect = Place(parent, name, x, y, w, h);
            var image = rect.gameObject.AddComponent<StartMenuButtonSurface>();
            image.sprite = rounded;
            image.type = Image.Type.Sliced;
            var button = rect.gameObject.AddComponent<WaveButton>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = tint;
            colors.highlightedColor = colors.selectedColor = tint == Mint ? Ivory : Color.Lerp(tint, Rose, 0.5f) * 1.20f;
            colors.pressedColor = Color.Lerp(tint, Plum, .25f);
            colors.disabledColor = tint;
            button.colors = colors;
            if (action != null) button.onClick.AddListener(action);
            return button;
        }
    }
}
