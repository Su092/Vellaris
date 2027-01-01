using S.Player;
using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    [RequireComponent(typeof(LandscapeWalkTest))]
    public sealed class StartRoomKeyPrompt : MonoBehaviour
    {
        [SerializeField] Vector3[] guestPositions;
        [SerializeField] Transform[] loungeSofas;
        [SerializeField, Range(0, 1)] float secondSeatChance = .3f;
        RoomTestPanel tests;
        StartRoomCharacters characters;
        ArchiveFocus archive;
        Text talkHint, confirmation, keyName;
        KeyCode shownKey;
        GameLanguage shownLanguage;
        bool boardPrompt;
        FontStyle keyStyle, hintStyle;
        PlayerRoster.Character current;
        float confirmedUntil;
        LandscapeWalkTest walker;
        StartRoomPortal portal;
        Canvas canvas;
        CanvasGroup appearance;

        void Start()
        {
            walker = GetComponent<LandscapeWalkTest>();
            portal = FindAnyObjectByType<StartRoomPortal>();
            canvas = Instantiate(Resources.Load<Canvas>("Room_Prefab_Prompt"), transform, false);
            canvas.name = "Room interaction prompt";
            canvas.enabled = false;
            appearance = canvas.transform.Find("Keycap").GetComponent<CanvasGroup>();
            keyName = appearance.transform.Find("F").GetComponent<Text>();
            talkHint = appearance.transform.Find("Hint").GetComponent<Text>();
            confirmation = canvas.transform.Find("Confirmation").GetComponent<Text>();
            keyStyle = keyName.fontStyle;
            hintStyle = talkHint.fontStyle;
            var visitors = FindAnyObjectByType<S.World.TavernVisitors>();
            characters = new StartRoomCharacters(walker, guestPositions, loungeSofas, secondSeatChance, visitors);
            if (visitors && visitors.ArchiveGlobe) archive = new ArchiveFocus(walker, visitors.ArchiveGlobe);
            UpdateKey();
            current = characters.Current;
        }

        void UpdateKey()
        {
            shownLanguage = Loc.Current;
            if (boardPrompt)
            {
                LanguageFonts.ApplyButton(keyName);
                LanguageFonts.ApplyButton(talkHint);
            }
            else
            {
                LanguageFonts.Apply(keyName);
                LanguageFonts.Apply(talkHint);
                keyName.fontStyle = keyStyle;
                talkHint.fontStyle = hintStyle;
            }
            LanguageFonts.Apply(confirmation);
            shownKey = GameSettings.Key(GameAction.Interact);
            keyName.text = GameSettings.Caption(shownKey);
            keyName.fontSize = Mathf.Clamp(54 / keyName.text.Length, 10, 32);
        }

        void LateUpdate()
        {
            if (shownLanguage != Loc.Current || shownKey != GameSettings.Key(GameAction.Interact)) UpdateKey();
            bool talking = characters.Talking;
            var guest = characters.Update();
            if (archive?.Active == true)
            {
                if (SceneLoadingView.IsLoading) archive.Close();
                else archive.Step(Time.unscaledDeltaTime, Input.GetKeyDown(KeyCode.Escape) || GameSettings.Down(GameAction.Interact));
                return;
            }
            if (talking || SceneLoadingView.IsLoading) return;
            if (tests?.IsOpen == true)
            {
                tests.InputStep();
                return;
            }
            if (walker.isActiveAndEnabled && Input.GetKeyDown(KeyCode.F12))
            {
                OpenTests();
                return;
            }
            var battle = walker.ActiveBattle;
            if (battle && !battle.Playing)
            {
                canvas.enabled = false;
                return;
            }
            bool nearStation = battle && battle.CanUseRoomStation;
            string board = battle && !nearStation ? battle.BoardHint : null;
            if (boardPrompt != (board != null))
            {
                boardPrompt = board != null;
                UpdateKey();
            }
            bool nearPortal = walker.isActiveAndEnabled && portal && portal.isActiveAndEnabled && portal.CanInteract();
            bool nearArchive = walker.isActiveAndEnabled && archive?.CanOpen() == true;
            if (nearArchive || nearStation || board != null) guest = null;
            bool available = nearStation || board != null || nearArchive || guest != null || nearPortal;
            talkHint.text = board ?? guest?.Hint ?? "";
            if (current != characters.Current)
            {
                current = characters.Current;
                confirmation.text = Loc.Format("room.switched", GameText.Character(current));
                confirmedUntil = Time.unscaledTime + 1.6f;
            }
            float remaining = confirmedUntil - Time.unscaledTime;
            confirmation.enabled = walker.isActiveAndEnabled && remaining > 0f;
            if (confirmation.enabled) confirmation.canvasRenderer.SetAlpha(Mathf.Clamp01(remaining / .35f));
            if (!canvas.enabled || !available) appearance.alpha = 0f;
            canvas.enabled = !GameSettings.Current.immersive && walker.isActiveAndEnabled &&
                (available || confirmation.enabled);
            if (!available) return;
            appearance.alpha = Mathf.MoveTowards(appearance.alpha, 1f, Time.unscaledDeltaTime / .14f);
            // BattleSession handles the station and board keys in Update, before the room prompt refreshes.
            if (nearStation || board != null || !GameSettings.Down(GameAction.Interact)) return;
            if (nearArchive)
            {
                canvas.enabled = false;
                archive.Open();
                return;
            }
            if (guest != null)
            {
                canvas.enabled = false;
                characters.Open(guest);
                return;
            }
            if (portal.TryInteract()) canvas.enabled = false;
            else if (!string.IsNullOrEmpty(portal.LoadError))
            {
                var notice = talkHint;
                notice.text = Loc.T("room.retry");
                notice.color = Color.white;
                if (!notice.GetComponent<Shadow>()) notice.gameObject.AddComponent<Shadow>();
                notice.rectTransform.anchoredPosition = Vector2.down * 72f;
            }
        }

        internal void OpenTests()
        {
            canvas.enabled = false;
            tests ??= new RoomTestPanel(walker);
            tests.Open();
        }

        void OnDestroy() => characters?.Dispose();

        void OnDisable()
        {
            archive?.Close();
            tests?.Close();
            characters?.Close();
            if (canvas) canvas.enabled = false;
        }
    }

    // The room camera normally belongs to the walker, just as during character dialogue.
    internal sealed class ArchiveFocus
    {
        static readonly int Bubbles = Shader.PropertyToID("_Bubbles");
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly LandscapeWalkTest walker;
        readonly S.Battle.BattlePlayerView player;
        readonly Camera camera;
        readonly Renderer near, far;
        Vector3 origin, destination;
        Quaternion rotation, aim;
        CursorLockMode cursorLock;
        bool cursorVisible, leaving;
        float fov, closeFov, progress;
        internal bool Active { get; private set; }

        internal ArchiveFocus(LandscapeWalkTest walker, Transform globe)
        {
            this.walker = walker;
            player = walker.GetComponent<S.Battle.BattlePlayerView>();
            camera = walker.GetComponentInChildren<Camera>();
            near = globe.Find("NPC_D_Orb_Near").GetComponent<Renderer>();
            far = globe.Find("NPC_D_Orb_Far").GetComponent<Renderer>();
        }

        internal bool CanOpen()
        {
            if (!near || !near.gameObject.activeInHierarchy || walker.ActiveBattle) return false;
            var center = near.transform.position;
            var offset = center - player.EyePosition;
            if (offset.sqrMagnitude > 4f) return false;
            var screen = camera.WorldToViewportPoint(center);
            if (screen.z <= 0 || Mathf.Abs(screen.x-.5f) >= .22f || Mathf.Abs(screen.y-.5f) >= .34f) return false;
            // The station's own capsule encloses the orb.
            return !Physics.Linecast(player.EyePosition, center, out var hit,
                S.Battle.BattleSession.MapMask, QueryTriggerInteraction.Ignore) ||
                hit.transform.IsChildOf(near.transform.parent);
        }

        internal void Open()
        {
            var eyes = camera.transform;
            origin = eyes.localPosition;
            rotation = eyes.localRotation;
            fov = camera.fieldOfView;
            cursorLock = Cursor.lockState;
            cursorVisible = Cursor.visible;
            walker.enabled = false;
            var center = near.transform.position;
            var side = Vector3.ProjectOnPlane(eyes.position-center, Vector3.up).normalized;
            var direction = (side + Vector3.up*.16f).normalized;
            float distance = 1.52f;
            if (Physics.SphereCast(center, .09f, direction, out var hit, distance,
                S.Battle.BattleSession.MapMask, QueryTriggerInteraction.Ignore))
                distance = Mathf.Max(.75f, hit.distance-.03f);
            destination = center + direction*distance;
            closeFov = 2*Mathf.Rad2Deg*Mathf.Atan(.41f/distance);
            aim = Quaternion.LookRotation(-direction);
            progress = 0;
            leaving = false;
            Active = true;
        }

        internal void Step(float dt, bool cancel)
        {
            leaving |= cancel;
            if (!leaving && progress >= 1) return;
            progress = Mathf.MoveTowards(progress, leaving ? 0 : 1, dt/(leaving ? .38f : .65f));
            float t = Mathf.SmoothStep(0,1,progress);
            var eyes = camera.transform;
            eyes.SetPositionAndRotation(Vector3.Lerp(eyes.parent.TransformPoint(origin),destination,t),
                Quaternion.Slerp(eyes.parent.rotation*rotation,aim,t));
            camera.fieldOfView = Mathf.Lerp(fov,closeFov,t);
            float opacity = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.18f,.95f,t));
            SetVisibility(near,opacity);
            SetVisibility(far,opacity);
            if (leaving && progress <= 0) Close();
        }

        void SetVisibility(Renderer target, float opacity)
        {
            if (!target) return;
            target.GetPropertyBlock(block);
            block.SetFloat(Bubbles,opacity);
            target.SetPropertyBlock(block);
        }

        internal void Close()
        {
            if (!Active) return;
            Active = false;
            SetVisibility(near,0);
            SetVisibility(far,0);
            if (camera)
            {
                camera.transform.SetLocalPositionAndRotation(origin,rotation);
                camera.fieldOfView = fov;
            }
            if (walker) walker.enabled = true;
            Cursor.lockState = cursorLock;
            Cursor.visible = cursorVisible;
        }
    }
}
