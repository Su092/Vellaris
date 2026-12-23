using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace S.UI
{
    public sealed class SceneLoadingView : MonoBehaviour
    {
        const int AtlasColumns = 4, AtlasRows = 4;
        const float StrideSeconds = .75f;
        static SceneLoadingView current;
        public static bool IsLoading => current;

        AsyncOperation operation;
        [SerializeField] RectTransform chase;
        [SerializeField] RawImage ivory, coral;
        [SerializeField] Text notice;
        [SerializeField] Button close;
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

            var prefab = Resources.Load<SceneLoadingView>("Common_Prefab_Loading");
            if (!prefab) throw new InvalidOperationException("Missing Common_Prefab_Loading.");
            current = Instantiate(prefab);
            var root = current.gameObject;
            root.name = "Scene loading";
            DontDestroyOnLoad(root);
            try
            {
                current.Draw();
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
                notice.gameObject.SetActive(true);
                LanguageFonts.Apply(notice);
                notice.fontSize = Mathf.Clamp(Screen.width / 40, 18, 36);
                notice.alignment = TextAnchor.MiddleCenter;
                notice.text = Loc.Format("menu.mapError", rejected.MapId);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                close.gameObject.SetActive(true);
                close.onClick.AddListener(() => Recover(true));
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
