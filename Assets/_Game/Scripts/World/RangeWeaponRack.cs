using S.Player;
using S.Core;
using S.Infrastructure.Flow;
using UnityEngine;

namespace S.World
{
    // All moving parts are in rack space. Only the backboard changes between pages.
    // Resolve hover after BattlePlayerView positions the lens and before combat and the HUD.
    [DefaultExecutionOrder(-110)]
    public sealed class RangeWeaponRack : MonoBehaviour
    {
        [SerializeField] Transform carriage;
        [SerializeField] GameObject[] boards;
        [SerializeField] Transform[] shutter;
        [SerializeField] Transform liner;
        [SerializeField] BoxCollider previous, next;
        [SerializeField] Transform upgradeStation;

        const float Duration = 1.16f;
        const float SeatedAt = .42f;
        const float Recess = .155f;
        const float Hood = 2.414f;
        const float Drop = 1.418f;
        int current, target;
        float elapsed;
        Camera lens;
        [SerializeField, Min(.1f)] float focusInSeconds = .7f, focusOutSeconds = .6f;
        const float ViewDistance = 3.85f;
        const float PanelHeight = 1.61f;
        float originalFov, focus;
        Vector2 pan;
        int viewFrame = -1;
        internal bool Engaged { get; private set; }
        internal float FocusAmount => Mathf.SmoothStep(0f, 1f, focus);
        internal bool Focused { get; private set; }
        internal Vector2 Gaze { get; private set; }
        bool dismissed;
        LandscapeWalkTest player;
        (Renderer item, Part frame)[][] slots;
        Renderer selected;
        Part frame;
        internal string Prompt { get; private set; }
        internal Part? InspectedFrame => selected ? frame : (Part?)null;
        [SerializeField] Vector2 interactionSize = new Vector2(3.2f, 1.15f);
        BoxCollider hover;
        MaterialPropertyBlock tint, focusTint;
        static readonly int RackHighlight = Shader.PropertyToID("_RackHighlight");
        static readonly int RackHalfSize = Shader.PropertyToID("_RackHalfSize");
        Renderer[] linings;
        Renderer litPanel;
        Vector3 lightCenter, halfSize;
        float lightProgress;

        public bool Turning { get; private set; }
        public int Page => current;

        void Awake()
        {
            tint = new MaterialPropertyBlock();
            focusTint = new MaterialPropertyBlock();
            linings = new Renderer[boards.Length];
            slots = new (Renderer, Part)[boards.Length][];
            for (int page = 0; page < boards.Length; page++)
            {
                var board = boards[page].transform;
                linings[page] = board.Find("Lining")?.GetComponent<Renderer>();
                slots[page] = new (Renderer, Part)[board.childCount];
                for (int i = 0; i < board.childCount; i++)
                {
                    var child = board.GetChild(i);
                    string id = child.name;
                    int split = id.IndexOf('_');
                    if (split > 0 && int.TryParse(id.Substring(0, split), out int value))
                        slots[page][i] = (child.GetComponent<Renderer>(), (Part)value);
                }
            }
            Select(0);
            Pose(0);
        }

        internal void SetEquipped(Part equipped, Part? reserve = null)
        {
            if (selected && (frame == equipped || frame == reserve)) HighlightWeapon(null);
            // Keep the peg meshes in place, including on the page behind the shutter.
            foreach (var page in slots)
                foreach (var slot in page)
                    if (slot.item) slot.item.enabled = slot.frame != equipped && slot.frame != reserve;
        }

        void Select(int index)
        {
            current = index;
            for (int i = 0; i < boards.Length; i++)
                boards[i].SetActive(i == index);
        }

        public void PreviousPage() => Begin(-1);
        public void NextPage() => Begin(1);

        void Begin(int direction)
        {
            if (Turning || boards.Length < 2 || !isActiveAndEnabled) return;
            target = (current + direction + boards.Length) % boards.Length;
            elapsed = 0;
            Turning = true;
            Highlight(null);
            HighlightWeapon(null);
        }

        static float Ease(float t, float from, float to) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, t));

        void Pose(float seconds)
        {
            // Hold the cover fully seated from 0.42 through 0.74 seconds.
            float t = Mathf.Min(seconds, Duration - seconds);
            carriage.localPosition = Vector3.back * (Recess * Ease(t, 0, .16f));
            float cover = Ease(t, .16f, SeatedAt);
            // Continuous inner sheet behind the overlapping leaves.
            float height = .035f + Drop * cover;
            liner.localPosition = new Vector3(0, 2.36f - height * .5f, .053f);
            liner.localScale = new Vector3(1, height, 1);
            for (int i = 0; i < shutter.Length; i++)
            {
                Vector3 pos = shutter[i].localPosition;
                pos.y = Hood - Drop * cover * (i + 1) / shutter.Length;
                shutter[i].localPosition = pos;
            }
        }

        void Update() => Advance(Time.deltaTime);

        void Advance(float deltaTime)
        {
            if (!Turning) return;
            // Never cross closure, swap and re-opening in a single rendered frame.
            float time = Mathf.Min(Duration, elapsed + deltaTime);
            if (current != target && time >= Duration * .5f)
            {
                bool seated = elapsed >= SeatedAt &&
                    Mathf.Abs(shutter[shutter.Length - 1].localPosition.y - (Hood - Drop)) < .0001f;
                if (!seated) time = SeatedAt;
                else
                {
                    time = Mathf.Min(time, Duration - SeatedAt);
                    Select(target);
                }
            }
            elapsed = time;
            Pose(elapsed);
            if (elapsed >= Duration) Turning = false;
        }

        void OnDisable()
        {
            RestoreLens();
            Turning = false;
            if (carriage) Pose(0);
        }

        void Highlight(BoxCollider button)
        {
            if (button == hover) return;
            if (hover) hover.GetComponentInChildren<Renderer>().SetPropertyBlock(null);
            hover = button;
            if (!button) return;
            tint.SetColor("_Color", new Color(1.65f, 2.1f, 1.85f, 1));
            button.GetComponentInChildren<Renderer>().SetPropertyBlock(tint);
        }

        internal bool InReach(Vector3 viewer)
        {
            var p = transform.InverseTransformPoint(viewer);
            return p.z >= .55f && p.z <= .55f + interactionSize.y &&
                   Mathf.Abs(p.x) <= interactionSize.x * .5f && Mathf.Abs(p.y) <= 1.7f;
        }

        internal bool InStationReach(Transform viewer)
        {
            if (!upgradeStation || !upgradeStation.gameObject.activeInHierarchy || Engaged || InReach(viewer.position))
                return false;
            // The stand faces the firing floor. Keep the archway behind it free of prompts.
            Vector3 delta = viewer.position - upgradeStation.position;
            return delta.sqrMagnitude <= 1.65f * 1.65f && Vector3.Dot(delta, transform.forward) >= -.15f &&
                   Vector3.Dot(delta, viewer.forward) <= 0f;
        }

        // Project the local bounds onto the face of the rack, including the tilt of each gun.
        void BeginLight(Renderer item)
        {
            var bounds = item.localBounds;
            var tr = item.transform;
            lightCenter = tr.TransformPoint(bounds.center);
            halfSize = Vector3.zero;
            for (int i = 0; i < 3; i++)
            {
                var axis = Vector3.zero;
                axis[i] = bounds.extents[i];
                var extent = tr.TransformVector(axis);
                halfSize.x += Mathf.Abs(Vector3.Dot(extent, transform.right));
                halfSize.y += Mathf.Abs(Vector3.Dot(extent, transform.up));
            }
            litPanel = linings[current];
            lightProgress = 0f;
        }

        void AdvanceLight(float dt)
        {
            if (!selected || lightProgress >= 1f) return;
            lightProgress = Mathf.Min(1f, lightProgress + dt / .14f);
            float strength = Mathf.SmoothStep(0f, 1f, lightProgress);
            focusTint.SetVector(RackHighlight, new Vector4(lightCenter.x, lightCenter.y, lightCenter.z, strength));
            focusTint.SetVector(RackHalfSize, Vector4.zero);
            selected.SetPropertyBlock(focusTint);
            if (!litPanel) return;
            focusTint.SetVector(RackHalfSize, halfSize);
            litPanel.SetPropertyBlock(focusTint);
        }

        void HighlightWeapon(Renderer item)
        {
            if (selected != item || (!item && litPanel))
            {
                if (selected) selected.SetPropertyBlock(null);
                if (litPanel) litPanel.SetPropertyBlock(null);
                litPanel = null;
                selected = item;
                if (item) BeginLight(item);
            }
            // Weapon prompts live on the inspection card. Page keys keep their short hint.
            Prompt = hover ? $"[{GameSettings.Caption(GameAction.Interact)}]" : null;
        }

        // The case has a solid movement collider across the entire display.
        // Test the visible board's individual meshes, ignoring only that case.
        void Aim(Ray ray)
        {
            BoxCollider button = null;
            Renderer item = null;
            float limit = 8f;
            if (Physics.Raycast(ray, out var wall, limit, Battle.BattleSession.MapMask, QueryTriggerInteraction.Ignore)
                && wall.transform != transform) limit = wall.distance;

            if (previous.Raycast(ray, out _, limit)) button = previous;
            else if (next.Raycast(ray, out _, limit)) button = next;
            else
            {
                foreach (var slot in slots[current])
                {
                    if (!slot.item || !slot.item.enabled) continue;
                    var t = slot.item.transform;
                    var b = slot.item.localBounds;
                    b.Expand(.045f);
                    var local = new Ray(t.InverseTransformPoint(ray.origin), t.InverseTransformDirection(ray.direction));
                    if (!b.IntersectRay(local, out float distance) || distance >= limit) continue;
                    limit = distance;
                    frame = slot.frame;
                    item = slot.item;
                }
            }
            Highlight(button);
            if (selected != item || !selected) HighlightWeapon(item);
        }

        // Input already includes the player's sensitivity and axis inversion. Keep the
        // cursor in viewport units so the same point drives selection and the HUD.
        internal void MoveGaze(float yaw, float up)
        {
            // Discard mouse motion during the dolly instead of queuing a jump on arrival.
            if (!Focused) return;
            float height = Mathf.Max(1f, lens.fieldOfView);
            Vector2 delta = new Vector2(yaw / lens.aspect, up) / height;
            Gaze = new Vector2(Mathf.Clamp(Gaze.x + delta.x, -.48f, .48f),
                Mathf.Clamp(Gaze.y + delta.y, -.47f, .47f));
        }

        internal void Dismiss()
        {
            dismissed = true;
            EndFocus();
        }

        void EndFocus()
        {
            Engaged = Focused = false;
            Gaze = Vector2.zero;
            if (hover || selected) { Highlight(null); HighlightWeapon(null); }
        }

        bool FacingDisplay()
        {
            var origin = transform.InverseTransformPoint(lens.transform.position);
            var forward = transform.InverseTransformDirection(lens.transform.forward);
            if (origin.z < .3f || forward.z > -.22f) return false;
            // Once engaged, looking toward an edge must not release and recapture the mouse.
            if (Engaged) return true;
            var display = new Bounds(new Vector3(0, 1.62f, .1f), new Vector3(3.82f, 1.8f, .8f));
            if (focus > 0f) display.Expand(.22f);
            return display.IntersectRay(new Ray(origin, forward));
        }

        void RestoreLens()
        {
            if (focus > 0f && lens) lens.fieldOfView = originalFov;
            focus = 0f;
            pan = Vector2.zero;
            EndFocus();
        }

        // Called after the normal eye / shoulder pose and before hands, head and aim.
        // Always blend from that live pose so walking out also restores the correct view.
        internal void FrameDisplay(Camera view, LandscapeWalkTest walker, float dt)
        {
            if (lens != view) RestoreLens();
            lens = view;
            player = walker;
            viewFrame = Time.frameCount;
            bool inReach = InReach(player.transform.position);
            if (!inReach) dismissed = false;
            var session = player.ActiveBattle;
            Engaged = inReach && !dismissed && player.isActiveAndEnabled && session &&
                session.Playing && !session.UIPointer && !session.IsRolling && FacingDisplay();
            if (!Engaged) EndFocus();
            if (!Engaged && focus <= 0f) return;
            if (focus <= 0f) originalFov = lens.fieldOfView;

            float seconds = Engaged ? focusInSeconds : focusOutSeconds;
            focus = Mathf.MoveTowards(focus, Engaged ? 1f : 0f,
                Mathf.Min(Time.unscaledDeltaTime, .05f) / Mathf.Max(.1f, seconds));
            float blend = FocusAmount;
            var cameraTransform = lens.transform;
            var position = transform.TransformPoint(0f, PanelHeight, ViewDistance);
            var facing = Quaternion.LookRotation(-transform.forward, transform.up);
            // Fit both keys at the front of the case, including a margin for the gaze pan.
            float halfHeight = Mathf.Max(1.22f, 2.24f / lens.aspect);
            float fov = 2f * Mathf.Rad2Deg * Mathf.Atan2(halfHeight, ViewDistance - .4f);
            lens.fieldOfView = Mathf.Lerp(originalFov, fov, blend);
            pan = Vector2.Lerp(pan, new Vector2(-4f * Gaze.y, 6f * Gaze.x), 1f - Mathf.Exp(-16f * dt));
            cameraTransform.SetPositionAndRotation(
                Vector3.Lerp(cameraTransform.position, position, blend),
                Quaternion.Slerp(cameraTransform.rotation, facing * Quaternion.Euler(pan.x, pan.y, 0f), blend));
            Focused = Engaged && focus >= 1f;
        }

        internal Vector3 LookPoint()
        {
            if (!Focused) return transform.TransformPoint(0f, PanelHeight, 0f);
            var ray = lens.ViewportPointToRay(new Vector2(.5f, .5f) + Gaze);
            var panel = new Plane(transform.forward, transform.position);
            return panel.Raycast(ray, out float distance) ? ray.GetPoint(distance) :
                transform.TransformPoint(0f, PanelHeight, 0f);
        }

        void LateUpdate()
        {
            if (viewFrame != Time.frameCount)
            {
                // Pausing, menus and leaving the room can suspend the player camera.
                if (focus > 0f) RestoreLens();
                if (dismissed && (!player || !InReach(player.transform.position))) dismissed = false;
                return;
            }
            if (!Focused) return;
            if (Turning || Cursor.lockState != CursorLockMode.Locked)
            {
                if (hover || selected) { Highlight(null); HighlightWeapon(null); }
                return;
            }

            Aim(lens.ViewportPointToRay(new Vector2(.5f, .5f) + Gaze));
            HandleRackInput();
            AdvanceLight(Time.unscaledDeltaTime);
        }

        void HandleRackInput()
        {
            if (Input.GetKeyDown(KeyCode.Q)) PreviousPage();
            else if (Input.GetKeyDown(KeyCode.E)) NextPage();
            else if (selected)
            {
                int slot = BattleInputSnapshot.Sample().QuickSlot;
                if (slot > 0) player.ActiveBattle.TakeFromRack(frame, slot - 1);
            }
            else if (hover && BattleInputSnapshot.Sample().InteractDown)
            {
                if (hover == previous) PreviousPage();
                else if (hover == next) NextPage();
            }
        }
    }
}
