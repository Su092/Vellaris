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
        // A challenge report can cover the arena before the player chooses a destination.
        public static bool IsLoading => current && current.operation != null;
        internal static bool PortalActive => current && current.vortex;
        const float ExpandTime = .68f, RevealTime = .66f;
        Material vortex;
        float clock, reveal, arrivalScale;
        bool arrived;
        S.Battle.UI.BattleSettlementView victory;
        internal static bool Covered => current && (!current.vortex || current.elapsed >= ExpandTime + .08f);

        // Only portal callers opt in. Saves, menus and retries keep the normal loading view.
        internal static void FromPortal(Transform portal, Camera camera)
        {
            if (!current || !portal || !camera) return;
            var veil = portal.GetComponentInChildren<MeshRenderer>();
            if (!veil || !veil.sharedMaterial || !veil.sharedMaterial.HasProperty("_Transit")) return;
            var block = new MaterialPropertyBlock();
            veil.GetPropertyBlock(block);
            var material = current.vortex = new Material(veil.sharedMaterial);
            if (block.GetFloat("_BattleExit") > .5f)
            {
                if (block.GetFloat("_MapPalette") > .5f)
                {
                    material.SetFloat("_MapPalette", 1f);
                    material.SetColor("_Current", block.GetColor("_Current"));
                    material.SetColor("_Porcelain", block.GetColor("_Porcelain"));
                }
                material.SetFloat("_BattleExit", 1f);
                material.SetFloat("_TimeOffset", block.GetFloat("_TimeOffset"));
            }

            // Match the C1 quad's local origin and radii. Capture the screen position only once.
            var gate = veil.transform;
            var origin = gate.TransformPoint(0f, -.05f / 3.3f, 0f);
            Vector3 center = camera.WorldToViewportPoint(origin);
            float height = .35f, width = height * .58f;
            if (center.z > camera.nearClipPlane)
            {
                float unit = camera.WorldToViewportPoint(origin + camera.transform.up).y - center.y;
                center.x = Mathf.Clamp01(center.x);
                center.y = Mathf.Clamp01(center.y);
                height = Mathf.Clamp(unit * gate.TransformVector(0f, 1.395f / 3.3f, 0f).magnitude, .05f, 1.1f);
                float projectedWidth = Mathf.Abs(Vector3.Dot(camera.transform.right,
                    gate.TransformVector(.54f / 1.4f, 0f, 0f)));
                width = Mathf.Clamp(unit * projectedWidth, height * .1f, height);
            }
            else center = new Vector3(.5f, .5f, 0f);
            material.SetVector("_Origin", new Vector4(center.x, center.y, width, height));
            // Draw with the rest of the UI instead of the gate's world geometry.
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            material.SetFloat("_Transit", 1f);
            material.SetFloat("_PortalNight", Shader.GetGlobalFloat("_ArenaNightBlend"));
            material.SetFloat("_DepthWrite", 0f);
            material.SetFloat("_DepthTest", (float)UnityEngine.Rendering.CompareFunction.Always);
            material.SetFloat("_Src", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_Dst", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            current.clock = Time.timeSinceLevelLoad + material.GetFloat("_TimeOffset");
            material.SetFloat("_Clock", current.clock);
            current.chase.gameObject.SetActive(false);
            var background = current.GetComponent<Image>();
            background.color = Color.white;
            background.material = material;
        }

        internal static void HoldForVictory(S.Battle.UI.BattleSettlementView view)
        {
            // Keep the arena and its report alive until the player dismisses the report.
            current.victory = view;
            view.transform.SetParent(current.transform, false);
        }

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

        internal static void PrepareOverlay()
        {
            if (current) return;
            var prefab = Resources.Load<SceneLoadingView>("Common_Prefab_Loading");
            if (!prefab) throw new InvalidOperationException("Missing Common_Prefab_Loading.");
            current = Instantiate(prefab);
            var root = current.gameObject;
            root.name = "Scene loading";
            DontDestroyOnLoad(root);
        }

        static AsyncOperation Begin(Func<AsyncOperation> start)
        {
            if (IsLoading) return current.operation;
            PrepareOverlay();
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
                if (!current.victory)
                {
                    Destroy(current.gameObject);
                    current = null;
                }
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
            if (vortex)
            {
                // Keep the portal moving even when the outgoing battle has stopped time.
                float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
                // Slow the background while the player is reading the report.
                clock += dt * (victory && Covered ? .18f : 1f);
                vortex.SetFloat("_Clock", clock);
                if (!arrived)
                {
                    elapsed += dt;
                    vortex.SetFloat("_Expand", Mathf.Clamp01(elapsed / ExpandTime));
                    // Render at least one fully covered frame before the scene can swap.
                    if (Covered && !victory && operation != null && operation.progress >= .9f) operation.allowSceneActivation = true;
                }
                else
                {
                    reveal += dt;
                    vortex.SetFloat("_Reveal", Mathf.Clamp01(reveal / RevealTime));
                    if (reveal >= RevealTime) Close();
                }
                return;
            }
            elapsed += Time.unscaledDeltaTime;
            if (operation == null) return;
            // Unity reports 0.9 when the scene is ready for activation.
            float ready = Mathf.Clamp01(operation.progress / .9f);
            // Keep a hitch during asset integration from skipping the entire fill animation.
            float step = Mathf.Min(Time.unscaledDeltaTime, 1f / 15f) * 1.8f;
            fill = Mathf.MoveTowards(fill, ready, step);
            Draw();
            if (fill >= 1f && !victory) operation.allowSceneActivation = true;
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
                if (vortex)
                {
                    var background = GetComponent<Image>();
                    background.material = null;
                    background.color = Color.black;
                    Destroy(vortex);
                    vortex = null;
                }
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
            if (vortex)
            {
                arrived = true;
                arrivalScale = Time.timeScale;
                Time.timeScale = 0f;
                return;
            }
            Close();
        }

        void Close()
        {
            if (arrived) Time.timeScale = arrivalScale;
            current = null;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (vortex) Destroy(vortex);
            if (operation != null)
            {
                operation.completed -= Finish;
                operation.allowSceneActivation = true;
            }
            if (current == this) current = null;
        }
    }
}
