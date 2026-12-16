using System;
using S.Battle.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace S.UI
{
    public sealed class SceneLoadingView : MonoBehaviour
    {
        const int AtlasColumns = 4, AtlasRows = 4;
        const float StrideSeconds = .75f;
        static readonly Color32 Coral = new Color32(246, 83, 85, 255);
        static SceneLoadingView current;
        public static bool IsLoading => current;

        AsyncOperation operation;
        RectTransform chase;
        RawImage ivory, coral;
        float elapsed, fill;
        S.AppServices.RunContext rejected;

        public static AsyncOperation Load(string sceneName) =>
            Begin(() => SceneManager.LoadSceneAsync(sceneName));

        public static AsyncOperation Reload(Scene scene)
        {
#if UNITY_EDITOR
            if (scene.buildIndex < 0)
                return Begin(() => UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                    scene.path, new LoadSceneParameters(LoadSceneMode.Single)));
#endif
            return Begin(() => SceneManager.LoadSceneAsync(scene.buildIndex));
        }

        static AsyncOperation Begin(Func<AsyncOperation> start)
        {
            if (current) return current.operation;

            var root = new GameObject("Scene loading", typeof(RectTransform), typeof(Canvas),
                typeof(GraphicRaycaster), typeof(Image));
            DontDestroyOnLoad(root);
            current = root.AddComponent<SceneLoadingView>();
            try
            {
                current.Build();
                current.operation = start() ?? throw new InvalidOperationException("Scene load did not start.");
                current.operation.allowSceneActivation = false;
                current.operation.completed += current.Finish;
                return current.operation;
            }
            catch
            {
                current = null;
                Destroy(root);
                throw;
            }
        }

        void Build()
        {
            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            GetComponent<Image>().color = Color.black;

            var atlas = Resources.Load<Texture2D>("com_atlas_LoadingChase");
            if (!atlas) throw new InvalidOperationException("Missing com_atlas_LoadingChase animation.");
            chase = new GameObject("Chase", typeof(RectTransform)).GetComponent<RectTransform>();
            chase.SetParent(transform, false);
            chase.anchorMin = chase.anchorMax = chase.pivot = new Vector2(1f, 0f);
            ivory = CreateBand("Ivory", atlas, BattleItemChoiceView.IvoryInk);
            coral = CreateBand("Coral", atlas, Coral);
            Draw();
        }

        RawImage CreateBand(string label, Texture texture, Color color)
        {
            var image = new GameObject(label, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            image.rectTransform.SetParent(chase, false);
            image.texture = texture;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        void Update()
        {
            if (rejected != null)
            {
                if (Input.GetKeyDown(KeyCode.R)) Recover(false);
                else if (Input.GetKeyDown(KeyCode.Escape)) Recover(true);
                return;
            }
            elapsed += Time.unscaledDeltaTime;
            // Unity reports 0.9 when the scene is ready for activation.
            float ready = Mathf.Clamp01(operation.progress / .9f);
            // Keep a hitch during asset integration from skipping the entire fill animation.
            float step = Mathf.Min(Time.unscaledDeltaTime, 1f / 15f) * 1.8f;
            fill = Mathf.MoveTowards(fill, ready, step);
            Draw();
            if (fill >= 1f) operation.allowSceneActivation = true;
        }

        void Draw()
        {
            var safe = Screen.safeArea;
            float scale = Mathf.Min(safe.width / 1920f, safe.height / 1080f);
            chase.sizeDelta = new Vector2(256f, 128f) * scale;
            chase.anchoredPosition = new Vector2(safe.xMax - Screen.width - 48f * scale, safe.yMin + 36f * scale);
            int frame = Mathf.FloorToInt(elapsed * (AtlasColumns * AtlasRows / StrideSeconds)) % (AtlasColumns * AtlasRows);
            DrawBand(coral, frame, 0f, fill);
            DrawBand(ivory, frame, fill, 1f);
        }

        static void DrawBand(RawImage band, int frame, float bottom, float top)
        {
            var rect = band.rectTransform;
            rect.anchorMin = new Vector2(0f, bottom);
            rect.anchorMax = new Vector2(1f, top);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            int rowFromBottom = AtlasRows - 1 - frame / AtlasColumns;
            band.uvRect = new Rect((frame % AtlasColumns) / (float)AtlasColumns,
                (rowFromBottom + bottom) / AtlasRows, 1f / AtlasColumns, (top - bottom) / AtlasRows);
        }

        internal void Recover(bool leave)
        {
            current = null;
            try
            {
                Time.timeScale = 1f;
                if (leave) StartMenuPlay.LoadStartRoom();
                else rejected.Load();
                gameObject.SetActive(false);
                Destroy(gameObject);
            }
            catch (Exception ex)
            {
                current = this;
                Time.timeScale = 0;
                Debug.LogWarning(ex.Message);
            }
        }

        void Finish(AsyncOperation completed)
        {
            // Awake must acknowledge the pending run before the loading overlay is removed.
            rejected = S.AppServices.RunContext.Unclaimed;
            if (rejected != null)
            {
                Time.timeScale = 0;
                chase.gameObject.SetActive(false);
                var notice = new GameObject("Transfer failed", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                notice.transform.SetParent(transform,false);
                notice.rectTransform.sizeDelta = new Vector2(Screen.width,Screen.height);
                notice.font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "PingFang SC", "Noto Sans CJK SC" }, 32);
                notice.fontSize = Mathf.Clamp(Screen.width / 40, 18, 36);
                notice.alignment = TextAnchor.MiddleCenter;
                notice.text = $"未能进入 {rejected.MapId}，本局进度已保留\n\nR  重试      Esc  返回开始房间";
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                ProgressionPanel.CloseButton(transform, () => Recover(true));
                return;
            }
            current = null;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (operation != null)
            {
                operation.completed -= Finish;
                operation.allowSceneActivation = true;
            }
            if (current == this) current = null;
        }
    }
}
