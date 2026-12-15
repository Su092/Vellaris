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

        public void BindBattle(BattleSession session) => battle = session;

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
            if (battle && !battle.Playing) return;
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
                float yaw = Input.GetAxisRaw("Mouse X") * 2f;
                pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 2f, -85f, 85f);
                transform.Rotate(0f, yaw, 0f);
                if (!battle) eyes.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                movement = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            }
            bool captured = Cursor.lockState == CursorLockMode.Locked && (!battle || !battle.UIPointer);
            Walk(movement, Time.deltaTime, captured && frame.SprintDown, captured && frame.JumpDown);
        }

        void Walk(Vector2 input, float dt, bool sprintDown, bool jumpDown)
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
                }
                SprintRemaining = sprintLeft;
                // Only accelerate for the fraction of this frame still inside the sprint.
                if (sprintLeft > 0f)
                    speed = Mathf.Lerp(speed, PlayerDef.SprintSpeed, sprintLeft / dt);
                sprintLeft = Mathf.Max(0f, sprintLeft - dt);
                if (sprintLeft < .00001f) sprintLeft = 0f;
                sprintCooldown = Mathf.Max(0f, sprintCooldown - dt);
                if (capsule.isGrounded && jumpDown)
                    verticalSpeed = Mathf.Sqrt(2 * rules.Gravity * PlayerDef.JumpHeight);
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
                transform.position = new Vector3(clamped.x, resolved.y, clamped.y);
            if (grass && grass.isActiveAndEnabled && capsule.isGrounded)
                grass.Brush(position, transform.position, dt);
        }
    }
}
