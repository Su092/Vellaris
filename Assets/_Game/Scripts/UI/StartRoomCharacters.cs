using S.Battle;
using S.Player;
using UnityEngine;
using UnityEngine.UI;
using static S.UI.ProgressionPanel;

namespace S.UI
{
    // The occupied slot stays in place when its guest trades places with the player.
    internal sealed class StartRoomCharacters
    {
        internal sealed class Guest
        {
            internal readonly Transform slot;
            internal PlayerRoster.Character character;
            Transform model;
            readonly Quaternion home;
            readonly BattlePlayerView player;
            QingciRetarget retarget;
            internal Vector3 ViewDirection => home * Vector3.forward;
            internal string Hint { get; private set; }

            internal Guest(Transform parent, Vector3 position, PlayerRoster.Character occupant, BattlePlayerView player)
            {
                this.player = player;
                slot = new GameObject("Guest").transform;
                slot.SetParent(parent, false);
                slot.position = position;
                home = Quaternion.LookRotation(Vector3.ProjectOnPlane(player.transform.position - position, Vector3.up));
                slot.rotation = home;
                var collider = slot.gameObject.AddComponent<CapsuleCollider>();
                collider.center = Vector3.up * .55f;
                collider.height = 1.1f;
                collider.radius = .36f;
                Place(occupant);
            }

            internal void Place(PlayerRoster.Character occupant)
            {
                if (model)
                {
                    model.gameObject.SetActive(false);
                    Object.Destroy(model.gameObject);
                }
                character = occupant;
                Hint = "与" + occupant.displayName + "对话";
                slot.name = "Guest " + occupant.id;
                model = Object.Instantiate(occupant.model, slot, false).transform;
                model.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                model.localScale = Vector3.one * BattlePlayerView.ModelScale;
                var reference = player.Roster.Default.model;
                retarget = occupant.model == reference ? null : new QingciRetarget(model, reference);
            }

            internal float LookAt(Vector3 viewer, int index)
            {
                var direction = viewer - slot.position;
                direction.y = 0f;
                float distance = direction.magnitude;
                var facing = distance > .01f && distance < 2.5f ? Quaternion.LookRotation(direction) : home;
                slot.rotation = Quaternion.RotateTowards(slot.rotation, facing, 260f * Time.deltaTime);
                var idle = player.Idle;
                var motion = retarget?.Source ?? model;
                idle.SampleAnimation(motion.gameObject, Mathf.Repeat(Time.time + index * .73f, idle.length));
                retarget?.Apply(Time.deltaTime);
                return distance;
            }
        }

        readonly LandscapeWalkTest walker;
        readonly BattlePlayerView player;
        readonly Camera camera;
        readonly Guest[] guests;
        readonly GameObject dialogue;
        readonly Text name, line, confirmLabel, current;
        readonly Button confirm;
        Guest speaker;
        Vector3 previousPosition;
        Quaternion previousRotation;
        CursorLockMode previousLock;
        bool previousCursor;
        float openedAt;
        internal bool Talking => speaker != null;
        internal PlayerRoster.Character Current => player.Character;

        internal StartRoomCharacters(LandscapeWalkTest walker, Vector3[] positions, Font font, Sprite paper)
        {
            this.walker = walker;
            player = walker.GetComponent<BattlePlayerView>();
            camera = walker.GetComponentInChildren<Camera>();
            var root = new GameObject("Room characters").transform;
            var roster = player.Roster;
            guests = new Guest[Mathf.Min(positions.Length, roster.Characters.Length - 1)];
            // Each alternate has a home slot. Qingci fills the selected one's slot on return.
            for (int i = 0; i < guests.Length; i++)
            {
                var occupant = roster.Characters[i + 1];
                guests[i] = new Guest(root, positions[i], occupant == player.Character ? roster.Default : occupant, player);
            }

            dialogue = new GameObject("Character dialogue", typeof(RectTransform));
            dialogue.transform.SetParent(root, false);
            CanvasRoot(dialogue, 50, new Color32(48, 25, 49, 45));
            var ui = new ProgressionPanel(font, paper);
            var panel = Node(dialogue.transform, "Conversation", 0, 198, 1110, 298);
            panel.anchorMin = panel.anchorMax = new Vector2(.5f, 0);
            var image = panel.gameObject.AddComponent<Image>();
            image.sprite = paper;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 2.2f;
            image.color = Card;
            name = ui.Label(panel, "", -345, 91, 300, 67, 42, Ink, TextAnchor.MiddleLeft);
            current = ui.Label(panel, "", 276, 91, 430, 54, 27, Ink, TextAnchor.MiddleRight);
            line = ui.Label(panel, "", 0, 17, 988, 72, 34, Ink, TextAnchor.MiddleLeft);
            var cancel = ui.ActionButton(panel, "Cancel", 45, -78, 254, 76, Lilac, Close);
            ui.Label(cancel.transform, "再等等   Esc", 0, 0, 224, 64, 29, Ink);
            confirm = ui.ActionButton(panel, "Switch", 340, -78, 308, 76, Mint, Switch);
            confirmLabel = ui.Label(confirm.transform, "", 0, 0, 284, 64, 30, Ink);
            dialogue.SetActive(false);
        }

        internal Guest Update()
        {
            var eyes = camera.transform;
            var playerEye = player.EyePosition;
            Guest target = null;
            float best = .68f;
            for (int i = 0; i < guests.Length; i++)
            {
                var guest = guests[i];
                float distance = guest.LookAt(Talking ? eyes.position : playerEye, i);
                if (Talking || !walker.isActiveAndEnabled || distance > 1.85f) continue;
                var head = guest.slot.position + Vector3.up * .72f;
                float score = Vector3.Dot(eyes.forward, (head - playerEye).normalized) - .04f * distance;
                if (score <= best) continue;
                if (Physics.Linecast(playerEye, head, out var hit, BattleSession.MapMask, QueryTriggerInteraction.Ignore) && hit.transform != guest.slot) continue;
                target = guest;
                best = score;
            }
            if (Talking)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) Close();
                else if (GameSettings.Down(GameAction.Interact)) Switch();
                else FrameSpeaker();
            }
            return target;
        }

        internal void Open(Guest guest)
        {
            speaker = guest;
            var character = guest.character;
            name.text = character.displayName;
            line.text = character.greeting;
            current.text = "当前角色   " + player.Character.displayName;
            confirmLabel.text = "换成" + character.displayName + "   " + GameSettings.Caption(GameAction.Interact);
            var eyes = camera.transform;
            previousPosition = eyes.localPosition;
            previousRotation = eyes.localRotation;
            previousLock = Cursor.lockState;
            previousCursor = Cursor.visible;
            walker.enabled = false;
            openedAt = Time.unscaledTime;
            dialogue.SetActive(true);
            MenuNavigation.Open(confirm);
        }

        void FrameSpeaker()
        {
            var eyes = camera.transform;
            var origin = eyes.parent.TransformPoint(previousPosition);
            var feet = speaker.slot.position;
            // Move around the guest towards the aisle, never back through a wall.
            float t = Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - openedAt) / .32f);
            // Pull the shoulder camera in along its clear path before orbiting the guest.
            var pivot = Vector3.Lerp(origin, player.EyePosition, Mathf.Clamp01(t * 2f));
            var offset = Vector3.ProjectOnPlane(pivot - feet, Vector3.up);
            float yaw = Vector3.SignedAngle(offset, speaker.ViewDirection, Vector3.up);
            var direction = Quaternion.AngleAxis(yaw * Mathf.Max(0f, 2f * t - 1f), Vector3.up) * offset.normalized;
            var position = feet + direction * Mathf.Lerp(offset.magnitude, 1.46f, t);
            position.y = Mathf.Lerp(origin.y, feet.y + .96f, t);
            var rotation = Quaternion.LookRotation(feet + Vector3.up * .38f - position);
            eyes.SetPositionAndRotation(position, Quaternion.Slerp(eyes.parent.rotation * previousRotation, rotation, t));
        }

        void Switch()
        {
            if (!Talking) return;
            var previous = player.Character;
            player.SwitchRoomCharacter(speaker.character);
            speaker.Place(previous);
            Close();
        }

        internal void Close()
        {
            if (!Talking) return;
            speaker = null;
            if (dialogue) dialogue.SetActive(false);
            if (camera) camera.transform.SetLocalPositionAndRotation(previousPosition, previousRotation);
            if (walker) walker.enabled = true;
            Cursor.lockState = previousLock;
            Cursor.visible = previousCursor;
        }
    }
}
