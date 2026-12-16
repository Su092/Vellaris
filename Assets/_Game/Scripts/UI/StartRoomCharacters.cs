using S.Battle;
using S.Player;
using UnityEngine;
using UnityEngine.UI;
using static S.UI.ProgressionPanel;

namespace S.UI
{
    internal sealed class StartRoomCharacters
    {
        internal sealed class Guest
        {
            internal readonly Transform slot;
            internal PlayerRoster.Character character;
            readonly BattlePlayerView player;
            readonly Vector3 home;
            readonly System.Random random;
            readonly float offset;
            Transform model;
            QingciRetarget retarget;
            TavernPose pose;
            Vector3 destination;
            float wait, speed, pace, phase, greetingTime;

            internal string Hint { get; private set; }

            internal Guest(Transform parent, Vector3 position, PlayerRoster.Character occupant, BattlePlayerView player, int index)
            {
                this.player = player;
                home = destination = position;
                offset = index * .73f;
                random = new System.Random(System.Environment.TickCount + index * 7919);
                wait = .35f + offset;
                slot = new GameObject("Guest").transform;
                slot.SetParent(parent, false);
                slot.SetPositionAndRotation(position, Quaternion.Euler(0f, (index % 2 == 0 ? 1 : -1) * (115f + index * 12f), 0f));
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
                pose = new TavernPose(model);
                Animate(0f);
            }

            float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

            void PickDestination()
            {
                var here = slot.position;
                for (int i = 0; i < 12; i++)
                {
                    float angle = Range(0, 2f * Mathf.PI);
                    var goal = home + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * Range(.8f, 2.5f);
                    // Keep the entrance-to-portal aisle open on both sides.
                    float aisle = Mathf.Lerp(-1.05f, 1.03f, Mathf.InverseLerp(-5.65f, 8.51f, goal.z));
                    if ((goal.x - aisle) * Mathf.Sign(home.x) < 1.02f) continue;
                    Vector3 path = goal - here;
                    float length = path.magnitude;
                    if (length < 1.05f || length > 3.4f) continue;
                    if (Blocked(path / length, length)) continue;
                    destination = goal;
                    pace = Range(.55f, .92f);
                    return;
                }
                wait = Range(.4f, .9f);
            }

            bool Blocked(Vector3 direction, float distance)
            {
                // Sweep above the floor. Include guests and furnishings, but not triggers.
                var feet = slot.position;
                return Physics.CapsuleCast(feet + Vector3.up * .46f, feet + Vector3.up * .83f,
                    .42f, direction, distance, BattleSession.MapMask, QueryTriggerInteraction.Ignore);
            }

            internal void Stop()
            {
                destination = slot.position;
                speed = greetingTime = 0f;
                wait = Range(1.4f, 3.8f);
            }

            void Wander(float dt, Vector3 toPlayer)
            {
                if (wait > 0f)
                {
                    wait -= dt;
                    if (wait <= 0f) PickDestination();
                    return;
                }
                var path = destination - slot.position;
                float distance = path.magnitude;
                if (distance < .015f) { Stop(); return; }
                var direction = path / distance;
                var facing = Quaternion.LookRotation(direction);
                slot.rotation = Quaternion.RotateTowards(slot.rotation, facing, 155f * dt);
                if (Quaternion.Angle(slot.rotation, facing) > 10f) return;
                speed = Mathf.MoveTowards(speed, Mathf.Min(pace, Mathf.Sqrt(4f * distance)), 2f * dt);
                float step = Mathf.Min(distance, speed * dt);
                if ((toPlayer.sqrMagnitude < .92f && Vector3.Dot(direction, toPlayer) > 0f)
                    || Blocked(direction, step + .06f))
                {
                    Stop();
                    return;
                }
                slot.position += direction * step;
                phase = Mathf.Repeat(phase + step * 2f * Mathf.PI / .68f, 2f * Mathf.PI);
            }

            internal float Tick(bool speaking)
            {
                var toPlayer = Vector3.ProjectOnPlane(player.transform.position - slot.position, Vector3.up);
                float dt = Time.deltaTime;
                if (dt > 0f)
                {
                    if (speaking)
                    {
                        var facing = toPlayer.sqrMagnitude > .0001f ? Quaternion.LookRotation(toPlayer) : slot.rotation;
                        slot.rotation = Quaternion.RotateTowards(slot.rotation, facing, 220f * dt);
                        if (Quaternion.Angle(slot.rotation, facing) < 25f) greetingTime += dt;
                    }
                    else Wander(dt, toPlayer);
                    Animate(dt);
                }
                return toPlayer.magnitude;
            }

            void Animate(float dt)
            {
                float time = Time.time + offset;
                var idle = player.Idle;
                var motion = retarget?.Source ?? model;
                idle.SampleAnimation(motion.gameObject, Mathf.Repeat(time, idle.length));
                retarget?.Apply(dt);
                pose.GuestStep(time, phase, speed, greetingTime);
            }
        }

        readonly LandscapeWalkTest walker;
        readonly BattlePlayerView player;
        readonly Camera camera;
        readonly Guest[] guests;
        // Five roster slots, including the controllable character. Only floor materials read these.
        static readonly int FootContacts = Shader.PropertyToID("_TavernFeet");
        readonly Vector4[] feet = new Vector4[5];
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
                guests[i] = new Guest(root, positions[i], occupant == player.Character ? roster.Default : occupant, player, i);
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
            current = ui.Label(panel, "", 218, 91, 430, 54, 27, Ink, TextAnchor.MiddleRight);
            CloseButton(panel, Close, 60, 58);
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
            feet[0] = Talking ? Vector4.zero : (Vector4)player.transform.position + new Vector4(0, 0, 0, 1);
            Guest target = null;
            float best = .68f;
            for (int i = 0; i < guests.Length; i++)
            {
                var guest = guests[i];
                float distance = guest.Tick(guest == speaker);
                if (i + 1 < feet.Length) feet[i + 1] = (Vector4)guest.slot.position + new Vector4(0, 0, 0, 1);
                if (Talking || !walker.isActiveAndEnabled || distance > 1.85f) continue;
                var head = guest.slot.position + Vector3.up * .72f;
                float score = Vector3.Dot(eyes.forward, (head - playerEye).normalized) - .04f * distance;
                if (score <= best) continue;
                if (Physics.Linecast(playerEye, head, out var hit, BattleSession.MapMask, QueryTriggerInteraction.Ignore) && hit.transform != guest.slot) continue;
                target = guest;
                best = score;
            }
            Shader.SetGlobalVectorArray(FootContacts, feet);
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
            speaker.Stop();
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
            // Frame from the player's side, independent of the guest's previous heading.
            float t = Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - openedAt) / .32f);
            // Pull the shoulder camera in along its clear path before approaching the guest.
            var pivot = Vector3.Lerp(origin, player.EyePosition, Mathf.Clamp01(t * 2f));
            var offset = Vector3.ProjectOnPlane(pivot - feet, Vector3.up);
            var direction = offset.sqrMagnitude > .0001f ? offset.normalized : speaker.slot.forward;
            float distance = 1.55f;
            var at = feet + Vector3.up * .96f;
            if (Physics.SphereCast(at, .12f, direction, out var hit, distance, BattleSession.MapMask, QueryTriggerInteraction.Ignore))
                distance = Mathf.Max(.6f, hit.distance - .04f);
            var position = feet + direction * Mathf.Lerp(offset.magnitude, distance, t);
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
            speaker.Stop();
            speaker = null;
            if (dialogue) dialogue.SetActive(false);
            if (camera) camera.transform.SetLocalPositionAndRotation(previousPosition, previousRotation);
            if (walker) walker.enabled = true;
            Cursor.lockState = previousLock;
            Cursor.visible = previousCursor;
        }
    }
}
