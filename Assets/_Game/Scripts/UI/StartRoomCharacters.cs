using S.Battle;
using S.Player;
using UnityEngine;
using UnityEngine.UI;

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
            readonly Transform seat;
            readonly TavernProps props;
            readonly TavernSeat seating;
            internal bool Seated => seating?.Seated == true;
            internal bool Changing => seating?.Changing == true;
            internal bool FloorContact => seating?.FloorContact ?? true;
            internal bool BlocksView(Transform hit) => hit != slot && (!seat || hit.name != seat.name);
            // Walkable part of the fireplace lounge in world XZ, inset from the archway.
            static readonly Rect Lounge = Rect.MinMaxRect(10.65f, -2.35f, 16.6f, 4.2f);
            readonly System.Random random;
            readonly float offset;
            Transform model;
            QingciLocomotion locomotion;
            Vector3 destination;
            float wait, speed, pace, greetingTime;

            GameLanguage hintLanguage;
            string hint;
            public Transform Slot => slot;
            public string Hint
            {
                get
                {
                    if (hint == null || hintLanguage != Loc.Current)
                    {
                        hintLanguage = Loc.Current;
                        hint = Loc.Format("room.talk", GameText.Character(character));
                    }
                    return hint;
                }
            }

            internal Guest(Transform parent, Vector3 position, PlayerRoster.Character occupant, BattlePlayerView player, int index,
                Transform seat, TavernProps props)
            {
                this.player = player;
                this.seat = seat;
                this.props = props;
                offset = index * .73f;
                random = new System.Random(System.Environment.TickCount + index * 7919);
                if (seat)
                {
                    seating = new TavernSeat(seat, random);
                    position = seating.Position;
                }
                home = destination = position;
                wait = 3.7f + offset;
                slot = new GameObject("Guest").transform;
                slot.SetParent(parent, false);
                var facing = Vector3.ProjectOnPlane(player.transform.position - home, Vector3.up);
                slot.SetPositionAndRotation(position, seat ? seat.rotation : Quaternion.LookRotation(facing));
                var collider = slot.gameObject.AddComponent<CapsuleCollider>();
                collider.center = Vector3.up * .55f;
                collider.height = 1.1f;
                collider.radius = .36f;
                Place(occupant);
            }

            internal void Place(PlayerRoster.Character occupant)
            {
                locomotion?.Dispose();
                if (model)
                {
                    model.gameObject.SetActive(false);
                    Object.Destroy(model.gameObject);
                }
                character = occupant;
                hint = null;
                slot.name = "Guest " + occupant.id;
                // The slot owns both the model and its interaction capsule.
                slot.localScale = Vector3.one * occupant.bodyScale;
                model = Object.Instantiate(occupant.model, slot, false).transform;
                model.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                model.localScale = Vector3.one * BattlePlayerView.ModelScale;
                locomotion = player.CreateGuestMotion(model, character, Time.time + offset);
                locomotion.Performance.SetGuest(seat, props);
                seating?.Bind(locomotion.Performance);
                locomotion.StepGuest(0f, Vector3.zero, 0f);
            }

            float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

            void PickDestination()
            {
                var here = slot.position;
                for (int i = 0; i < 12; i++)
                {
                    float angle = Range(0, 2f * Mathf.PI);
                    var goal = home + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * Range(.7f, 1.55f);
                    if (!Lounge.Contains(new Vector2(goal.x, goal.z))) continue;
                    Vector3 path = goal - here;
                    float length = path.magnitude;
                    if (length < .75f || length > 2.4f) continue;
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
                wait = Range(4.2f, 7.1f);
            }

            void Wander(float dt, Vector3 toPlayer)
            {
                if (wait > 0f)
                {
                    wait -= dt;
                    if (wait <= 0f)
                    {
                        if (locomotion.Performance.Busy) wait = .1f;
                        else PickDestination();
                    }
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
            }

            public float Tick(bool speaking)
            {
                var toPlayer = Vector3.ProjectOnPlane(player.transform.position - slot.position, Vector3.up);
                float dt = Mathf.Min(Time.deltaTime, .08f);
                if (dt > 0f)
                {
                    var previous = slot.position;
                    var motion = locomotion.Performance;
                    motion.Observe(Vector3.Distance(player.transform.position, slot.position), speaking);
                    if (seating != null)
                    {
                        float vertical = seating.Tick(dt, slot, player.transform.position, speaking, motion);
                        if (speaking && !motion.Busy) greetingTime += dt;
                        locomotion.StepGuest(dt, Vector3.up * vertical, greetingTime, grounded: !seating.Airborne);
                        return toPlayer.magnitude;
                    }
                    if (speaking || motion.Greeting)
                    {
                        var facing = toPlayer.sqrMagnitude > .0001f ? Quaternion.LookRotation(toPlayer) : slot.rotation;
                        slot.rotation = Quaternion.RotateTowards(slot.rotation, facing, 220f * dt);
                        if (speaking && !motion.Busy && Quaternion.Angle(slot.rotation, facing) < 25f) greetingTime += dt;
                    }
                    else Wander(dt, toPlayer);
                    motion.Walking = wait <= 0;
                    locomotion.StepGuest(dt, (slot.position - previous) / dt, greetingTime);
                }
                return toPlayer.magnitude;
            }

            internal void Dispose() => locomotion.Dispose();
        }

        readonly LandscapeWalkTest walker;
        readonly BattlePlayerView player;
        readonly Camera camera;
        readonly Transform root;
        readonly Guest[] guests;
        readonly S.World.TavernVisitors visitors;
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

        internal StartRoomCharacters(LandscapeWalkTest walker, Vector3[] positions,
            Transform[] sofas, float secondSeatChance, S.World.TavernVisitors visitors)
        {
            this.walker = walker;
            this.visitors = visitors;
            player = walker.GetComponent<BattlePlayerView>();
            camera = walker.GetComponentInChildren<Camera>();
            root = new GameObject("Room characters").transform;
            var roster = player.Roster;
            int count = Mathf.Min(positions.Length, roster.Characters.Length - 1);
            guests = new Guest[count];
            var random = new System.Random();
            int seats = Mathf.Min(Mathf.Min(count, sofas.Length), random.NextDouble() < secondSeatChance ? 2 : 1);
            var assigned = new Transform[count];
            var choices = (Transform[])sofas.Clone();
            for (int i = 0; i < seats; i++)
            {
                int chair = random.Next(i, choices.Length);
                (choices[i], choices[chair]) = (choices[chair], choices[i]);
                int guest;
                do guest = random.Next(count); while (assigned[guest]);
                assigned[guest] = choices[i];
            }
            // Each alternate has a home slot. Qingci fills the selected one's slot on return.
            for (int i = 0; i < count; i++)
            {
                var occupant = roster.Characters[i + 1];
                guests[i] = new Guest(root, positions[i], occupant == player.Character ? roster.Default : occupant, player, i, assigned[i], visitors?.Props);
            }

            dialogue = Object.Instantiate(Resources.Load<GameObject>("Room_Prefab_Dialogue"), root, false);
            dialogue.name = "Character dialogue";
            var panel = dialogue.transform.Find("Conversation");
            name = panel.Find("Name").GetComponent<Text>();
            current = panel.Find("Current").GetComponent<Text>();
            line = panel.Find("Line").GetComponent<Text>();
            confirm = panel.Find("Switch").GetComponent<Button>();
            confirmLabel = confirm.GetComponentInChildren<Text>();
            confirm.onClick.AddListener(Switch);
            LocalizedText.Bind(panel, "Cancel/Face/Label", "room.wait");
            panel.Find("Cancel").GetComponent<Button>().onClick.AddListener(Close);
            panel.Find("CloseButton").GetComponent<Button>().onClick.AddListener(Close);
            dialogue.SetActive(false);
        }

        internal Guest Update()
        {
            var eyes = camera.transform;
            var playerEye = player.EyePosition;
            feet[0] = Talking ? Vector4.zero : (Vector4)player.transform.position + new Vector4(0, 0, 0, 1);
            Guest target = null;
            float best = .68f;
            float closest = visitors ? visitors.Nearest : float.PositiveInfinity;
            for (int i = 0; i < guests.Length; i++)
            {
                var guest = guests[i];
                float distance = guest.Tick(guest == speaker);
                closest = Mathf.Min(closest, distance);
                if (i + 1 < feet.Length) feet[i + 1] = !guest.FloorContact ? Vector4.zero : (Vector4)guest.Slot.position + new Vector4(0, 0, 0, 1);
                if (guest.Changing || Talking || !walker.isActiveAndEnabled || distance > (guest.Seated ? 2.15f : 1.85f)) continue;
                var head = guest.Slot.TransformPoint(Vector3.up * .72f);
                float score = Vector3.Dot(eyes.forward, (head - playerEye).normalized) - .04f * distance;
                if (score <= best) continue;
                if (Physics.Linecast(playerEye, head, out var hit, BattleSession.MapMask, QueryTriggerInteraction.Ignore) && guest.BlocksView(hit.transform)) continue;
                target = guest;
                best = score;
            }
            player.ObserveGuests(closest, Talking);
            Shader.SetGlobalVectorArray(FootContacts, feet);
            if (Talking)
            {
                FrameSpeaker();
                if (Input.GetKeyDown(KeyCode.Escape)) Close();
                else if (GameSettings.Down(GameAction.Interact)) Switch();
            }
            return target;
        }

        internal void Open(Guest guest)
        {
            speaker = guest;
            var eyes = camera.transform;
            previousPosition = eyes.localPosition;
            previousRotation = eyes.localRotation;
            previousLock = Cursor.lockState;
            previousCursor = Cursor.visible;
            walker.enabled = false;
            openedAt = Time.unscaledTime;
            guest.Stop();
            var character = guest.character;
            LanguageFonts.Apply(name);
            LanguageFonts.Apply(line);
            LanguageFonts.Apply(current);
            LanguageFonts.Apply(confirmLabel);
            name.text = GameText.Character(character);
            line.text = GameText.Greeting(character);
            current.text = Loc.Format("room.current", GameText.Character(player.Character));
            confirmLabel.text = Loc.Format("room.switch", name.text, GameSettings.Caption(GameAction.Interact));
            dialogue.SetActive(true);
            MenuNavigation.Open(confirm);
        }

        void FrameSpeaker()
        {
            var eyes = camera.transform;
            var origin = eyes.parent.TransformPoint(previousPosition);
            var feet = speaker.Slot.position;
            // Frame from the player's side, independent of the guest's previous heading.
            float t = Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - openedAt) / .32f);
            // Pull the shoulder camera in along its clear path before approaching the guest.
            var pivot = Vector3.Lerp(origin, player.EyePosition, Mathf.Clamp01(t * 2f));
            var offset = Vector3.ProjectOnPlane(pivot - feet, Vector3.up);
            var direction = offset.sqrMagnitude > .0001f ? offset.normalized : speaker.Slot.forward;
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
            var guest = speaker;
            if (guest == null) return;
            var previous = player.Character;
            player.SwitchRoomCharacter(guest.character);
            guest.Place(previous);
            Close();
        }

        internal void Dispose()
        {
            foreach (var guest in guests) guest.Dispose();
            if (root) Object.Destroy(root.gameObject);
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
