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
        Text talkHint, confirmation, keyName;
        KeyCode shownKey;
        GameLanguage shownLanguage;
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
            characters = new StartRoomCharacters(walker, guestPositions, loungeSofas, secondSeatChance,
                FindAnyObjectByType<S.World.TavernVisitors>());
            UpdateKey();
            current = characters.Current;
        }

        void UpdateKey()
        {
            shownLanguage = Loc.Current;
            LanguageFonts.Apply(keyName);
            LanguageFonts.Apply(talkHint);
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
            bool nearPortal = walker.isActiveAndEnabled && portal && portal.isActiveAndEnabled && portal.CanInteract();
            bool available = guest != null || nearPortal;
            talkHint.text = guest?.Hint ?? "";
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
            if (!GameSettings.Down(GameAction.Interact)) return;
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
            tests?.Close();
            characters?.Close();
            if (canvas) canvas.enabled = false;
        }
    }
}
