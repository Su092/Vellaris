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
        static readonly string[] Titles = { "画面", "音效", "操控及按键", "通用设置" };
        static readonly string[][] PreviewLabels = {
            new[] { "主音量", "音效音量" }, new[] { "鼠标灵敏度", "冲刺按键" }, new[] { "操作提示", "界面动效" }
        };
        static readonly string[] Volume = { "0%", "25%", "50%", "75%", "100%" };
        static readonly string[][] PreviewValues = {
            Volume, Volume, new[] { "低", "中", "高" }, new[] { "左 Shift", "左 Ctrl" },
            new[] { "关闭", "开启" }, new[] { "精简", "完整" }
        };
        readonly int[] preview = new int[6];
        readonly WaveButton[] tabs = new WaveButton[4];
        readonly GameObject[] pages = new GameObject[4];
        readonly SettingsValueSlide[] sampleValues = new SettingsValueSlide[6];
        Font font;
        Sprite rounded, slicedTrack;
        Material arrowMaterial;
        RectTransform layout, sheet;
        float entrance = 1, pageBlend = 1;
        CanvasGroup controls;
        MenuDisplaySettings draft;
        Text sectionTitle, previewNote, resolutionValue;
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
            previewNote = Label(sheet, "仅供预览", 235, 211, 180, 44, 22, TextAnchor.MiddleRight);
            previewNote.color = Mint;

            for (int i = 0; i < pages.Length; i++)
            {
                pages[i] = Place(sheet, Titles[i] + "选项", 0, 0, 820, 580).gameObject;
                pages[i].AddComponent<CanvasGroup>();
            }
            var display = pages[0].transform;
            frameValue = Stepper(display, "帧率上限", 112, delta => {
                displayEdited = true;
                draft.FrameIndex = Cycle(draft.FrameIndex, delta, MenuDisplaySettings.FrameRates.Length);
                frameValue.Show(FrameName(), delta);
            });
            RowLabel(display, "分辨率", 22);
            resolutionButton = MakeButton(display, "分辨率列表", 146, 22, 342, 62, Well, ToggleList);
            resolutionValue = Label(resolutionButton.transform, "", -16, 0, 270, 58, 29, TextAnchor.MiddleCenter);
            Arrow(resolutionButton.transform, 133, -90);
            modeValue = Stepper(display, "窗口模式", -68, delta => {
                displayEdited = true;
                draft.ChangeMode(delta);
                modeValue.Show(ModeName(), delta);
                resolutionValue.text = SizeName(draft.SizeIndex);
            });
            for (int i = 0; i < preview.Length; i++)
            {
                int index = i;
                int group = i / 2;
                sampleValues[i] = Stepper(pages[group + 1].transform, PreviewLabels[group][i % 2],
                    112 - (i % 2) * 90, delta => {
                        preview[index] = Cycle(preview[index], delta, PreviewValues[index].Length);
                        sampleValues[index].Show(PreviewValues[index][preview[index]], delta);
                    });
            }
            Footer("返回", -108, Rose, () => close());
            Footer("保存", 108, Mint, () => {
                if (displayEdited) draft.Apply(true);
                close();
            });
        }

        public void Open()
        {
            gameObject.SetActive(true);
            draft = new MenuDisplaySettings();
            displayEdited = false;
            frameValue.Show(FrameName());
            modeValue.Show(ModeName());
            resolutionValue.text = SizeName(draft.SizeIndex);
            int[] defaults = { 4, 3, 1, 0, 1, 1 };
            for (int i = 0; i < preview.Length; i++)
            {
                preview[i] = defaults[i];
                sampleValues[i].Show(PreviewValues[i][preview[i]]);
            }
            entrance = 0;
            layout.localScale = Vector3.one * 0.96f;
            controls.alpha = 0;
            ShowPage(0);
            MenuNavigation.Open(tabs[0]);
        }

        void ShowPage(int index)
        {
            page = index;
            pageBlend = 0;
            pages[page].GetComponent<CanvasGroup>().alpha = 0;
            sectionTitle.text = Titles[page];
            previewNote.enabled = page != 0;
            for (int i = 0; i < pages.Length; i++)
                pages[i].SetActive(i == page);
        }

        static int Cycle(int current, int delta, int count) => (current + delta + count) % count;

        string FrameName()
        {
            int fps = MenuDisplaySettings.FrameRates[draft.FrameIndex];
            return fps == 0 ? "跟随刷新率" : fps < 0 ? "不限" : fps + " FPS";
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

        void Footer(string name, int x, Color color, UnityAction action)
        {
            var button = MakeButton(sheet, name, x, -212, 184, 62, color, action);
            var label = Label(button.transform, name, 0, 0, 164, 60, 30, TextAnchor.MiddleCenter);
            if (color == Mint) label.color = Plum;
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
            var box = Picture(popup, "Resolution options", 146, -14, 342, height, rounded, Well);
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
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (popup) opening = false;
                else { close(); return; }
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
            if (!popup) return;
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
            button.onClick.AddListener(action);
            return button;
        }
    }
}
