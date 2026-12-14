using S.Core;
using S.Player;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

namespace S.Battle
{
    // Resolve the camera after player movement, before BattleSession fires in LateUpdate.
    [DefaultExecutionOrder(-150)]
    [RequireComponent(typeof(CharacterController))]
    public sealed class BattlePlayerView : MonoBehaviour
    {
        [SerializeField] GameObject model;
        [SerializeField] AnimationClip idle, run;
        [SerializeField] Mesh firstPersonHands;
        [SerializeField] BattleHeldWeapon defaultWeapon;
        internal BattleHeldWeapon WeaponPrefab { get; private set; }
        internal InstrumentRound Round => weapon.Round;
        [SerializeField] Vector3 rightHandGrip = new Vector3(.03f, .13f, .03f);
        [SerializeField] Vector3 handsOffset = new Vector3(-.08f, -.806f, .418f);
        [SerializeField, Tooltip("Optional vertical field of view for the hands. Zero uses the scene camera.")]
        float handsFieldOfView;
        [SerializeField] Vector3 firstPersonWeaponOffset = new Vector3(0f, -.09f, 0f);
        [SerializeField] Vector3 shoulderOffset = new Vector3(.78f, .22f, -3.1f);
        [SerializeField, Min(.05f)] float switchDuration = .36f;

        const float ModelScale = 1.155f;
        const float BodyRevealDistance = .85f;
        const float ShoulderTurnTime = .06f;
        const float MaxShoulderLagDegrees = 7f;
        // The run pose lifts the shoulder seam. Lower the hands with the same blend as the animation.
        const float RunHandsDrop = .084f;
        static readonly Quaternion HandsRotation = Quaternion.Euler(-30f, 0f, 0f);
        static readonly int HandsProperty = Shader.PropertyToID("_FirstPersonHands");
        static readonly int HandProjectionY = Shader.PropertyToID("_HandProjectionY");
        MaterialPropertyBlock shading;
        Transform bodyRoot, rightHand, weaponMount;
        BattleHeldWeapon weapon;
        Mesh fullBody;
        Vector3 feetLocal;

        BattleSession battle;
        Camera viewCamera;
        CharacterController controller;
        LandscapeWalkTest movement;
        Vector2 cameraAngles;
        SkinnedMeshRenderer skin;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable runMotion;
        Vector3 eyeLocal;
        float transition, boomDistance, runWeight;
        bool thirdPerson;

        internal Vector3 EyePosition => transform.TransformPoint(eyeLocal);

        internal Vector3 MuzzlePosition => weapon.MuzzlePosition;
        internal void PlayShot() => weapon.Fire();
        internal void UpdateCharge() => weapon.UpdateCharge(battle.Gun.ChargeActive, Time.deltaTime);

        void Awake()
        {
            battle = GetComponent<BattleSession>();
            viewCamera = battle ? battle.eyes : GetComponentInChildren<Camera>();
            eyeLocal = transform.InverseTransformPoint(viewCamera.transform.position);
            controller = GetComponent<CharacterController>();
            movement = GetComponent<LandscapeWalkTest>();

            var body = Instantiate(model, transform);
            bodyRoot = body.transform;
            feetLocal = controller.center - Vector3.up * (controller.height * .5f);
            bodyRoot.localPosition = feetLocal;
            body.transform.localRotation = Quaternion.identity;
            body.transform.localScale = Vector3.one * ModelScale;
            skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
            fullBody = skin.sharedMesh;
            shading = new MaterialPropertyBlock();
            if (handsFieldOfView > 0f)
                shading.SetFloat(HandProjectionY, 1f / Mathf.Tan(.5f * Mathf.Deg2Rad * handsFieldOfView));
            if (battle)
            {
                rightHand = bodyRoot.Find("Rig/Root/Bounce/Hips/Chest/Arm.R/Hand.R");
                weaponMount = new GameObject("Right hand weapon mount").transform;
                weaponMount.SetParent(transform, false);
                WeaponPrefab = defaultWeapon;
                weapon = Instantiate(defaultWeapon, weaponMount, false);
            }
            SetBodyVisible(false);
            if (!body.TryGetComponent<Animator>(out var animator)) animator = body.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create("Qingci locomotion");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, 2);
            var idleMotion = AnimationClipPlayable.Create(graph, idle);
            runMotion = AnimationClipPlayable.Create(graph, run);
            graph.Connect(idleMotion, 0, mixer, 0);
            graph.Connect(runMotion, 0, mixer, 1);
            mixer.SetInputWeight(0, 1f);
            var output = AnimationPlayableOutput.Create(graph, "Body", animator);
            output.SetSourcePlayable(mixer);
            graph.Play();
            graph.Evaluate(0f);
            if (weapon) UpdateWeaponMount();
        }

        internal void EquipWeapon(BattleHeldWeapon prefab)
        {
            var next = Instantiate(prefab,weaponMount,false);
            next.SetView(skin.sharedMesh == fullBody,shading);
            weapon.gameObject.SetActive(false);
            Destroy(weapon.gameObject);
            weapon = next;
            WeaponPrefab = prefab;
        }

        void LateUpdate()
        {
            if (battle && !battle.Playing) return;
            if (!battle)
            {
                skin.enabled = movement.isActiveAndEnabled;
                if (!skin.enabled) return;
            }
            if (battle && S.Infrastructure.Flow.BattleInputSnapshot.Sample().SwitchViewDown) thirdPerson = !thirdPerson;
            float dt = Time.deltaTime;

            var velocity = controller.velocity;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            runWeight = Mathf.MoveTowards(runWeight, Mathf.InverseLerp(.08f, 1.8f, speed), dt * 7f);
            if (battle) UpdateCamera(dt);
            else bodyRoot.localPosition = handsOffset - Vector3.up * (RunHandsDrop * runWeight);
            mixer.SetInputWeight(0, 1f - runWeight);
            mixer.SetInputWeight(1, runWeight);
            // Advance the run cycle by distance travelled, including partial-speed movement.
            runMotion.SetSpeed(Mathf.Clamp(speed, 0f, PlayerDef.SprintSpeed) / PlayerDef.WalkSpeed);
            graph.Evaluate(dt);
            if (!weapon) return;
            UpdateWeaponMount();
            weapon.Tick(battle.Gun, dt);
        }

        void UpdateWeaponMount()
        {
            var lens = viewCamera.transform;
            Vector3 grip = rightHand.TransformPoint(rightHandGrip);
            if (bodyRoot.parent == lens)
                grip += lens.TransformVector(firstPersonWeaponOffset);
            weaponMount.SetPositionAndRotation(grip, lens.rotation);
        }

        void UpdateCamera(float dt)
        {
            transition = Mathf.MoveTowards(transition, thirdPerson ? 1f : 0f, dt / switchDuration);
            Vector3 eye = EyePosition;
            Transform lens = viewCamera.transform;
            // Preserve the input heading for movement. Only the shoulder camera trails it.
            var target = new Vector2(movement.LookPitch, transform.eulerAngles.y);
            var error = new Vector2(cameraAngles.x - target.x, Mathf.DeltaAngle(target.y, cameraAngles.y));
            var lag = Vector2.ClampMagnitude(error * Mathf.Exp(-dt / ShoulderTurnTime), MaxShoulderLagDegrees);
            float shoulderBlend = Mathf.SmoothStep(0f, 1f, Mathf.Min(transition, boomDistance / BodyRevealDistance));
            cameraAngles = target + lag * shoulderBlend;
            lens.rotation = Quaternion.Euler(cameraAngles.x, cameraAngles.y, 0f);
            Vector3 boom = lens.rotation * shoulderOffset;
            float length = boom.magnitude;
            float wanted = length * Mathf.SmoothStep(0f, 1f, transition);
            Vector3 direction = boom.normalized;
            float clear = wanted;
            if (wanted > 0f)
            {
                // Cover the entire near plane, including its corners on wide screens.
                float near = viewCamera.nearClipPlane;
                float halfHeight = near * Mathf.Tan(.5f * viewCamera.fieldOfView * Mathf.Deg2Rad);
                float radius = Mathf.Sqrt(near * near + halfHeight * halfHeight * (1f + viewCamera.aspect * viewCamera.aspect)) + .04f;
                if (Physics.CheckSphere(eye, radius, BattleSession.MapMask, QueryTriggerInteraction.Ignore))
                    clear = 0f;
                else if (Physics.SphereCast(eye, radius, direction, out var hit, wanted, BattleSession.MapMask, QueryTriggerInteraction.Ignore))
                    clear = Mathf.Max(0f, hit.distance - .025f);
            }
            boomDistance = Mathf.Min(clear, Mathf.MoveTowards(boomDistance, wanted, 16f * dt));
            lens.position = eye + direction * boomDistance;
            bool showBody = boomDistance >= BodyRevealDistance;
            if (showBody != (bodyRoot.parent == transform)) SetBodyVisible(showBody);
            if (!showBody)
            {
                float lower = Mathf.SmoothStep(0f, .55f, boomDistance / BodyRevealDistance);
                bodyRoot.localPosition = handsOffset - Vector3.up * (RunHandsDrop * runWeight + lower);
            }
        }

        void SetBodyVisible(bool showBody)
        {
            bodyRoot.SetParent(showBody ? transform : viewCamera.transform, false);
            bodyRoot.localRotation = showBody ? Quaternion.identity : HandsRotation;
            bodyRoot.localPosition = showBody ? feetLocal : handsOffset;
            skin.sharedMesh = showBody ? fullBody : firstPersonHands;
            skin.shadowCastingMode = showBody ? ShadowCastingMode.On : ShadowCastingMode.Off;
            shading.SetFloat(HandsProperty, showBody ? 0f : 1f);
            skin.SetPropertyBlock(shading);
            if (weapon) weapon.SetView(showBody, shading);
        }

        internal Vector3 ShotDirection(Vector3 origin, float range)
        {
            Transform lens = viewCamera.transform;
            // Begin the reticle query at the player's depth so a target behind the
            // character cannot turn a forward shot back toward the camera.
            Vector3 rayStart = lens.position + lens.forward * Mathf.Max(0f, Vector3.Dot(origin - lens.position, lens.forward));
            int mask = BattleSession.MapMask | (1 << BattleSession.EnemyLayer);
            Vector3 target = Physics.Raycast(rayStart, lens.forward, out var hit, range, mask, QueryTriggerInteraction.Ignore)
                ? hit.point : rayStart + lens.forward * range;
            return (target - origin).normalized;
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
