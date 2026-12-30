using S.Core;
using S.Battle;
using S.World;
using S.Infrastructure.Flow;
using UnityEngine;

namespace S.Player
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class LandscapeWalkTest : MonoBehaviour
    {
        [SerializeField] Transform eyes;
        [SerializeField] MeshCollider terrain;

        readonly PlayerDef rules = new PlayerDef();
        CharacterController capsule;
        LandscapePlayArea playArea;
        LandscapeGrassField grass;
        float verticalSpeed;
        float pitch;

        BattleSession battle;
        float sprintLeft, sprintCooldown;

        internal MeshCollider Terrain => terrain;
        internal float SprintRemaining { get; private set; }
        internal float LookPitch => pitch;

        internal BattleSession ActiveBattle => battle;
        public void BindBattle(BattleSession session)
        {
            battle = session;
            if (!battle) sprintLeft = sprintCooldown = SprintRemaining = 0f;
        }

        [System.Serializable]
        internal struct Snapshot
        {
            public Vector3 position;
            public float yaw, pitch, vertical, sprint, cooldown;
        }

        internal Snapshot Capture() => new Snapshot
        {
            position = transform.position, yaw = transform.eulerAngles.y, pitch = pitch,
            vertical = verticalSpeed, sprint = sprintLeft, cooldown = sprintCooldown
        };

        internal void Restore(Snapshot state)
        {
            var controller = GetComponent<CharacterController>();
            controller.enabled = false;
            transform.SetPositionAndRotation(state.position, Quaternion.Euler(0, state.yaw, 0));
            controller.enabled = true;
            pitch = state.pitch;
            eyes.localRotation = Quaternion.Euler(pitch, 0, 0);
            verticalSpeed = state.vertical;
            sprintLeft = SprintRemaining = state.sprint;
            sprintCooldown = state.cooldown;
        }

        void Awake()
        {
            capsule = GetComponent<CharacterController>();
            if (terrain)
            {
                playArea = terrain.GetComponent<LandscapePlayArea>();
                grass = terrain.GetComponent<LandscapeGrassField>();
            }
            pitch = Mathf.DeltaAngle(0f, eyes.localEulerAngles.x);
        }

        void Start() => SetCursor(!battle || battle.Playing);
        void OnDisable() => SetCursor(false);

        internal static void SetCursor(bool captured)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            if (BattleFrameSimulation.Auto) captured = false;
#endif
            Cursor.lockState = captured ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !captured;
        }

        void Update()
        {
            if (S.UI.SceneLoadingView.PortalActive || (battle && !battle.Playing)) return;
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            if (BattleFrameSimulation.Auto)
            {
                Walk(BattleFrameSimulation.Movement, Time.deltaTime, false, false);
                return;
            }
#endif

            var frame = BattleInputSnapshot.Sample();
            if (!battle && Input.GetKeyDown(KeyCode.Escape)) SetCursor(false);
            else if (frame.FirePressed && (!battle || !battle.UIPointer)) SetCursor(true);

            var movement = Vector2.zero;
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                var settings = GameSettings.Current;
                float sensitivity = settings.sensitivity * .0002f;
                float yaw = Input.GetAxisRaw("Mouse X") * sensitivity * settings.horizontal * (settings.invertX ? -1 : 1);
                float dy = Input.GetAxisRaw("Mouse Y") * sensitivity * settings.vertical * (settings.invertY ? -1 : 1);
                Look(yaw, dy);
                movement = new Vector2(
                    Axis("Horizontal", GameAction.Right, GameAction.Left, KeyCode.D, KeyCode.A, KeyCode.RightArrow, KeyCode.LeftArrow),
                    Axis("Vertical", GameAction.Forward, GameAction.Backward, KeyCode.W, KeyCode.S, KeyCode.UpArrow, KeyCode.DownArrow));
            }
            bool captured = Cursor.lockState == CursorLockMode.Locked && (!battle || !battle.UIPointer);
            Walk(movement, Time.deltaTime, captured && frame.SprintDown, captured && frame.JumpDown);
        }

        void Look(float yaw, float dy)
        {
            if (battle && battle.TryMoveRackGaze(yaw, dy)) return;
            pitch = Mathf.Clamp(pitch - dy, -85f, 85f);
            transform.Rotate(0f, yaw, 0f);
            if (!battle) eyes.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        // Keep legacy joystick and arrow input unless a bound key overrides the axis.
        static float Axis(string axis, GameAction positive, GameAction negative,
            KeyCode originalPositive, KeyCode originalNegative, KeyCode arrowPositive, KeyCode arrowNegative)
        {
            bool pos = GameSettings.Held(positive), neg = GameSettings.Held(negative);
            if (pos || neg) return (pos ? 1 : 0) - (neg ? 1 : 0);
            if (Input.GetKey(originalPositive) || Input.GetKey(originalNegative) ||
                Input.GetKey(arrowPositive) && System.Array.IndexOf(GameSettings.Current.keys, arrowPositive) >= 0 ||
                Input.GetKey(arrowNegative) && System.Array.IndexOf(GameSettings.Current.keys, arrowNegative) >= 0) return 0f;
            return Input.GetAxisRaw(axis);
        }

        internal void Walk(Vector2 input, float dt, bool sprintDown, bool jumpDown)
        {
            if (dt <= 0f) return;
            input = Vector2.ClampMagnitude(input, 1f);
            float speed = PlayerDef.WalkSpeed;
            if (battle)
            {
                if (sprintCooldown <= .00001f && input.sqrMagnitude > 0 && sprintDown)
                {
                    sprintLeft = PlayerDef.SprintTime;
                    sprintCooldown = PlayerDef.SprintCooldown;
                    battle.Sounds.Play(SfxId.RollStart);
                }
                // Sample the same remaining time as the folding pose, also in first person.
                float unfold = PlayerDef.SprintTime * (1f - QingciRoll.UnfoldAt);
                if (SprintRemaining > unfold && sprintLeft <= unfold)
                    battle.Sounds.Play(SfxId.RollUnfold);
                SprintRemaining = sprintLeft;
                // Only accelerate for the fraction of this frame still inside the sprint.
                if (sprintLeft > 0f)
                    speed = Mathf.Lerp(speed, PlayerDef.SprintSpeed, sprintLeft / dt);
                sprintLeft = Mathf.Max(0f, sprintLeft - dt);
                if (sprintLeft < .00001f) sprintLeft = 0f;
                sprintCooldown = Mathf.Max(0f, sprintCooldown - dt);
            }
            if (capsule.isGrounded && jumpDown)
                verticalSpeed = Mathf.Sqrt(2 * rules.Gravity * PlayerDef.JumpHeight);
            if (battle && battle.Gun != null)
            {
                battle.Gun.SetStationary(input.sqrMagnitude < .0001f && !jumpDown);
                speed *= battle.MoveMultiplier;
            }
            var delta = (transform.right * input.x + transform.forward * input.y) * (speed * dt);
            Vector3 position = transform.position;
            var target = new Vector2(position.x + delta.x, position.z + delta.z);
            float inset = capsule.radius + capsule.skinWidth;
            if (playArea) target = playArea.ClampPosition(target, inset);
            delta.x = target.x - position.x;
            delta.z = target.y - position.z;
            if (capsule.isGrounded && verticalSpeed < 0f) verticalSpeed = -2f;
            verticalSpeed -= rules.Gravity * dt;
            delta.y = verticalSpeed * dt;
            capsule.Move(delta);
            if (!playArea) return;
            // Slopes and obstacle contacts can deflect the controller outwards during Move.
            Vector3 resolved = transform.position;
            var horizontal = new Vector2(resolved.x, resolved.z);
            var clamped = playArea.ClampPosition(horizontal, inset);
            if ((clamped - horizontal).sqrMagnitude > 1e-10f)
            {
                transform.position = new Vector3(clamped.x, resolved.y, clamped.y);
                // Keep the controller's next sweep at the corrected edge even if two
                // movement updates occur before the next physics step.
                if (playArea.Boundary != null) Physics.SyncTransforms();
            }
            if (grass && grass.isActiveAndEnabled && capsule.isGrounded)
                grass.Brush(position, transform.position, dt);
        }
    }
}
