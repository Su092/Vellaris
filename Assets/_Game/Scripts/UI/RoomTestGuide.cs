using S.Infrastructure.Flow;
using S.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace S.UI
{
    internal interface IRoomSpeaker
    {
        Transform Slot { get; }
        string Hint { get; }
        float Tick(bool speaking);
    }

    internal sealed class RoomTestGuide : IRoomSpeaker
    {
        readonly Transform player, model;
        readonly Text marker;
        readonly Camera camera;
        readonly GameObject dialogue;
        readonly Button[] tones = new Button[7];
        readonly Text line;
        public Transform Slot { get; }
        public string Hint => Loc.T("room.testHint");

        internal RoomTestGuide(Transform parent, Transform player, Camera camera, GameObject prefab,
            Vector3 position, Text marker, UnityEngine.Events.UnityAction close)
        {
            this.player = player;
            this.camera = camera;
            this.marker = marker;
            LocalizedText.Bind(marker, "room.tester");
            Slot = new GameObject("Test guide").transform;
            Slot.SetParent(parent, false);
            Slot.position = position;
            var collider = Slot.gameObject.AddComponent<CapsuleCollider>();
            collider.center = Vector3.up * .69f;
            collider.height = 1.35f;
            collider.radius = .37f;
            model = Object.Instantiate(prefab, Slot, false).transform;
            model.localScale = Vector3.one * 2.95f;
            model.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(player.position - position, Vector3.up));

            dialogue = Object.Instantiate(Resources.Load<GameObject>("Room_Prefab_TestDialogue"), parent, false);
            dialogue.name = "Test dialogue";
            var panel = dialogue.transform.Find("Conversation");
            LocalizedText.Bind(panel, "Name", "room.tester");
            line = panel.Find("Line").GetComponent<Text>();
            for (int i = 0; i < tones.Length; i++)
            {
                var choice = (LandscapeTonePreview.Tone)i;
                tones[i] = panel.Find("Tone" + i).GetComponent<Button>();
                LocalizedText.Button(tones[i], $"room.tone{i}");
                tones[i].onClick.AddListener(() => Enter(SceneId.ToneTest, choice));
            }
            var practice = panel.Find("Practice").GetComponent<Button>();
            LocalizedText.Button(practice, "room.testRange");
            practice.onClick.AddListener(() => Enter(SceneId.PracticeRange));
            var cancel = panel.Find("Cancel").GetComponent<Button>();
            LocalizedText.Button(cancel, "room.wait");
            cancel.onClick.AddListener(close);
            panel.Find("CloseButton").GetComponent<Button>().onClick.AddListener(close);
            dialogue.SetActive(false);
        }

        public float Tick(bool speaking)
        {
            var offset = Vector3.ProjectOnPlane(player.position - Slot.position, Vector3.up);
            float distance = offset.magnitude;
            if (distance > .01f && distance < 5f)
                model.rotation = Quaternion.RotateTowards(model.rotation, Quaternion.LookRotation(offset), Time.deltaTime * 220f);
            model.localPosition = Vector3.up * (.88f + .045f * Mathf.Sin(Time.time * 2.6f));
            var point = camera.WorldToScreenPoint(Slot.position + Vector3.up * 1.49f);
            marker.enabled = !speaking && distance < 7f && point.z > 0f;
            if (marker.enabled && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    (RectTransform)marker.transform.parent, point, null, out var local))
                marker.rectTransform.anchoredPosition = local;
            return distance;
        }

        internal void Open()
        {
            LanguageFonts.Apply(line);
            line.text = Loc.T("room.testLine");
            dialogue.SetActive(true);
            MenuNavigation.Open(tones[1]);
        }

        internal void InputStep()
        {
            if (SceneLoadingView.IsLoading) return;
            for (int i = 0; i < tones.Length; ++i)
            {
                if (!Input.GetKeyDown(KeyCode.Alpha0 + i) && !Input.GetKeyDown(KeyCode.Keypad0 + i)) continue;
                tones[i].onClick.Invoke();
                return;
            }
            if (GameSettings.Down(GameAction.Interact))
            {
                var selected = EventSystem.current?.currentSelectedGameObject;
                if (selected && selected.transform.IsChildOf(dialogue.transform) && selected.TryGetComponent<Button>(out var button))
                    button.onClick.Invoke();
            }
        }

        void Enter(SceneId scene, LandscapeTonePreview.Tone tone = default)
        {
            if (!dialogue.activeInHierarchy || SceneLoadingView.IsLoading) return;
            try { RoomTestVisit.Enter(scene, tone); }
            catch (System.Exception ex)
            {
                line.text = Loc.T("room.retry");
                Debug.LogWarning(ex.Message);
            }
        }

        internal void Close()
        {
            if (dialogue) dialogue.SetActive(false);
        }
    }
}
