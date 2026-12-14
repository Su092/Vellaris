using S.Core;
using S.Battle;
using S.World;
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
        float verticalSpeed;
        float pitch;

        BattleSession battle;
        float sprintLeft, sprintCooldown;

        internal float LookPitch => pitch;

        public void BindBattle(BattleSession session) => battle = session;

        void Awake()
        {
            capsule = GetComponent<CharacterController>();
            if (terrain) playArea = terrain.GetComponent<LandscapePlayArea>();
            pitch = Mathf.DeltaAngle(0f, eyes.localEulerAngles.x);
        }

        void Start() => SetCursor(true);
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
                Walk(BattleFrameSimulation.Movement, Time.deltaTime);
                return;
            }
#endif

            if (!battle && Input.GetKeyDown(KeyCode.Escape)) SetCursor(false);
            else if (S.Infrastructure.Flow.BattleInputSnapshot.Sample().FirePressed && (!battle || !battle.UIPointer)) SetCursor(true);

            var movement = Vector2.zero;
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                float yaw = Input.GetAxisRaw("Mouse X") * 2f;
                pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 2f, -85f, 85f);
                transform.Rotate(0f, yaw, 0f);
                if (!battle) eyes.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                movement = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            }
            Walk(movement, Time.deltaTime);
        }

        void Walk(Vector2 input, float dt)
        {
            input = Vector2.ClampMagnitude(input, 1f);
            float speed = PlayerDef.WalkSpeed;
            if (battle)
            {
                sprintLeft -= dt;
                sprintCooldown -= dt;
                if (sprintCooldown <= 0 && input.sqrMagnitude > 0 && Input.GetKeyDown(KeyCode.LeftShift))
                {
                    sprintLeft = PlayerDef.SprintTime;
                    sprintCooldown = PlayerDef.SprintCooldown;
                }
                if (sprintLeft > 0) speed = PlayerDef.SprintSpeed;
                if (capsule.isGrounded && Input.GetKeyDown(KeyCode.Space))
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
        }
    }
}
