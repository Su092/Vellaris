using S.Core;
using S.Player;
using S.Infrastructure.Flow;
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
        [SerializeField] float thirdPersonWeaponDrop = .04f;
        [SerializeField] bool startInThirdPerson;
        [SerializeField] Vector3 shoulderOffset = new Vector3(.78f, .22f, -3.1f);
        [SerializeField, Min(.05f)] float switchDuration = .36f;

        [SerializeField] ElasticMotionSettings elasticMotion = new ElasticMotionSettings();
        QingciElasticMotion elasticPose;
        SupportHand supportHand;
        TavernPose tavernPose;
        QingciRetarget retarget;
        QingciRoll roll;
        float readyWeight;
        bool hitPending;
        Pose gameplayGrip;
        internal void NotifyDamage() => hitPending = true;

        internal const float ModelScale = 1.155f;
        internal AnimationClip Idle => idle;
        internal PlayerRoster Roster { get; private set; }
        internal PlayerRoster.Character Character { get; private set; }
        Mesh generatedHands;
        const float BodyRevealDistance = .85f;
        const float ShoulderTurnTime = .06f;
        const float MaxShoulderLagDegrees = 7f;
        // The run pose lifts the shoulder seam. Lower the hands with the same blend as the animation.
        internal const float RunHandsDrop = .084f;
        internal static readonly Quaternion HandsRotation = Quaternion.Euler(-30f, 0f, 0f);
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

        // Keep the original interaction point independent of squash, sway and prop scaling.
        internal Vector3 MuzzlePosition => gameplayGrip.position +
            gameplayGrip.rotation * weaponMount.InverseTransformPoint(weapon.MuzzlePosition);
        // The session can sample a new weapon clip after the player's LateUpdate.
        internal void PlayShot(bool sustained)
        {
            weapon.Fire(sustained, battle.Gun.Mode == AttackMode.FullAuto || battle.Gun.Mode == AttackMode.Burst3);
            FollowSupport();
        }

        internal void UpdateCharge()
        {
            weapon.UpdateCharge(battle.Gun.ChargeActive, Time.deltaTime);
            FollowSupport();
        }

        void FollowSupport()
        {
            if (weapon.Grip.support && !roll.Altered && !roll.Concealed) supportHand.Apply(weapon);
        }

        void Awake()
        {
            battle = GetComponent<BattleSession>();
            viewCamera = battle ? battle.eyes : GetComponentInChildren<Camera>();
            eyeLocal = transform.InverseTransformPoint(viewCamera.transform.position);
            controller = GetComponent<CharacterController>();
            movement = GetComponent<LandscapeWalkTest>();

            thirdPerson = startInThirdPerson;
            if (thirdPerson)
            {
                transition = 1f;
                boomDistance = shoulderOffset.magnitude;
            }
            Roster = PlayerRoster.Load();
            BuildBody(Roster.Selected);
        }

        internal bool ThirdPerson => thirdPerson;

        internal void RestoreView(bool shoulder)
        {
            thirdPerson = shoulder;
            transition = shoulder ? 1f : 0f;
            boomDistance = shoulder ? shoulderOffset.magnitude : 0f;
            cameraAngles = new Vector2(movement.LookPitch, transform.eulerAngles.y);
        }

        void Start()
        {
            if (!thirdPerson) return;
            cameraAngles = new Vector2(movement.LookPitch, transform.eulerAngles.y);
            UpdateCamera(0f);
        }

        internal void SwitchRoomCharacter(PlayerRoster.Character next)
        {
            if (battle || Character == next) return;
            ReleaseBody();
            bodyRoot.gameObject.SetActive(false);
            Destroy(bodyRoot.gameObject);
            runWeight = 0f;
            BuildBody(next);
            skin.enabled = movement.isActiveAndEnabled;
            Roster.Select(next);
        }

        void BuildBody(PlayerRoster.Character character)
        {
            Character = character;
            var body = Instantiate(character.model, transform);
            bodyRoot = body.transform;
            feetLocal = controller.center - Vector3.up * (controller.height * .5f);
            bodyRoot.localPosition = feetLocal;
            body.transform.localRotation = Quaternion.identity;
            body.transform.localScale = Vector3.one * ModelScale;
            skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
            fullBody = skin.sharedMesh;
            retarget = character.model == model ? null : new QingciRetarget(bodyRoot, model);
            if (!battle) tavernPose = new TavernPose(bodyRoot);
            var motion = retarget?.Source ?? bodyRoot;
            if (retarget != null) generatedHands = CreateHands(skin, !battle);
            shading = new MaterialPropertyBlock();
            if (handsFieldOfView > 0f)
                shading.SetFloat(HandProjectionY, 1f / Mathf.Tan(.5f * Mathf.Deg2Rad * handsFieldOfView));
            // Both room and battle locomotion use the reference rig before retargeting.
            rightHand = motion.Find("Rig/Root/Bounce/Hips/Chest/Arm.R/Hand.R");
            if (battle)
            {
                supportHand = new SupportHand(bodyRoot, retarget != null);
                weaponMount = new GameObject("Right hand weapon mount").transform;
                weaponMount.SetParent(transform, false);
                WeaponPrefab = defaultWeapon;
                weapon = Instantiate(defaultWeapon, weaponMount, false);
            }
            SetBodyVisible(thirdPerson && boomDistance >= BodyRevealDistance);
            if (!motion.TryGetComponent<Animator>(out var animator)) animator = motion.gameObject.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create(character.id + " locomotion");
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
            retarget?.Apply(0f, skin.sharedMesh != fullBody);
            elasticPose = new QingciElasticMotion(motion, rightHand, movement.Terrain, elasticMotion);
            if (battle)
            {
                roll = new QingciRoll(controller, bodyRoot, skin, feetLocal, movement.Terrain);
                roll.BindAccessories(weapon.gameObject);
                SampleGameplayGrip();
                UpdateWeaponMount();
            }
        }

        // Share the FBX's bind poses, UVs and bone indices between both camera views.
        static Mesh CreateHands(SkinnedMeshRenderer renderer, bool rightOnly)
        {
            var bones = renderer.bones;
            var include = new bool[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                var bone = bones[i].name;
                include[i] = bone == "Arm.R" || bone == "Hand.R" ||
                    (!rightOnly && (bone == "Arm.L" || bone == "Hand.L"));
            }
            var source = renderer.sharedMesh;
            var weights = source.boneWeights;
            var indices = source.triangles;
            int count = 0;
            for (int i = 0; i < indices.Length; i += 3)
            {
                if (!include[weights[indices[i]].boneIndex0] ||
                    !include[weights[indices[i + 1]].boneIndex0] ||
                    !include[weights[indices[i + 2]].boneIndex0]) continue;
                indices[count++] = indices[i];
                indices[count++] = indices[i + 1];
                indices[count++] = indices[i + 2];
            }
            var hands = Instantiate(source);
            hands.name = source.name + " Hands";
            hands.SetTriangles(indices, 0, count, 0);
            return hands;
        }

        internal void EquipWeapon(BattleHeldWeapon prefab)
        {
            supportHand.Restore();
            var next = Instantiate(prefab,weaponMount,false);
            next.SetView(skin.sharedMesh == fullBody,shading);
            weapon.gameObject.SetActive(false);
            Destroy(weapon.gameObject);
            weapon = next;
            roll.BindAccessories(next.gameObject);
            WeaponPrefab = prefab;
        }

        void LateUpdate()
        {
            if (battle && !battle.Playing) return;
            if (!battle)
            {
                // Keep the avatar in the paused scene. Dialogue hides it for the close-up.
                if (Time.timeScale == 0f) return;
                if (!movement.isActiveAndEnabled)
                {
                    skin.enabled = false;
                    return;
                }
            }
            var input = BattleInputSnapshot.Sample();
            bool useShoulderCamera = battle || startInThirdPerson;
            if (useShoulderCamera && input.SwitchViewDown) thirdPerson = !thirdPerson;
            float dt = Time.deltaTime;
            // The first frame after resuming can still have zero scaled time.
            if (dt <= 0f) return;

            var velocity = controller.velocity;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            runWeight = Mathf.MoveTowards(runWeight, Mathf.InverseLerp(.08f, 1.8f, speed), dt * 7f);
            supportHand?.Restore();
            roll?.Restore();
            elasticPose.Restore();
            if (useShoulderCamera) UpdateCamera(dt);
            else bodyRoot.localPosition = handsOffset - Vector3.up * (RunHandsDrop * runWeight);
            mixer.SetInputWeight(0, 1f - runWeight);
            mixer.SetInputWeight(1, runWeight);
            // Advance the run cycle by distance travelled, including partial-speed movement.
            runMotion.SetSpeed(Mathf.Clamp(speed, 0f, PlayerDef.SprintSpeed) / PlayerDef.WalkSpeed);
            graph.Evaluate(dt);
            if (weapon)
            {
                SampleGameplayGrip();
                float ready = input.FireHeld && !battle.UIPointer && !battle.Clearing ? 1f : 0f;
                readyWeight = Mathf.MoveTowards(readyWeight, ready, dt * (ready > readyWeight ? 10f : 4f));
            }
            elasticPose.Apply(dt, transform.InverseTransformDirection(velocity), controller.isGrounded,
                hitPending, skin.sharedMesh == fullBody, viewCamera.transform.rotation, readyWeight);
            retarget?.Apply(dt, skin.sharedMesh != fullBody, elasticPose.FloorOffsets);
            hitPending = false;
            if (!battle)
            {
                // Empty hands hang below the first-person camera in the tavern.
                skin.enabled = skin.sharedMesh == fullBody;
                if (skin.enabled) tavernPose.PlayerStep(dt, runWeight, controller.isGrounded);
                return;
            }
            float remaining = elasticMotion.rollEnabled ? movement.SprintRemaining : 0f;
            roll.Show(remaining, velocity, dt, skin.sharedMesh == fullBody,
                elasticMotion.rollSoftness, elasticMotion.rollSpin);
            weaponMount.localScale = Vector3.one * roll.AccessoryScale;
            UpdateWeaponMount();
            weapon.Tick(battle.Gun, dt, battle.FocusActive);
            // The new rigs have shorter palms. Apply the visual correction only
            // after sampling the grip. UpdateCamera resets the offset next frame.
            if (bodyRoot.parent == viewCamera.transform) bodyRoot.localPosition += Character.handViewOffset;
            FollowSupport();
        }

        void SampleGameplayGrip()
        {
            var lens = viewCamera.transform;
            var grip = rightHand.TransformPoint(rightHandGrip);
            if (bodyRoot.parent == lens) grip += lens.TransformVector(firstPersonWeaponOffset);
            gameplayGrip = new Pose(grip, lens.rotation);
        }

        void UpdateWeaponMount()
        {
            var mount = ResolveMount(rightHand, bodyRoot, viewCamera.transform, bodyRoot.parent == transform,
                elasticPose, retarget, rightHandGrip, firstPersonWeaponOffset, thirdPersonWeaponDrop, elasticMotion);
            weaponMount.SetPositionAndRotation(mount.position, mount.rotation);
        }

        internal static Pose ResolveMount(Transform rightHand, Transform bodyRoot, Transform lens,
            bool fullBody, QingciElasticMotion elasticPose, QingciRetarget retarget, Vector3 rightHandGrip,
            Vector3 firstPersonWeaponOffset, float thirdPersonWeaponDrop, ElasticMotionSettings elasticMotion)
        {
            // The other rigs have a centred palm. Qingci's inset is specific
            // to the off-axis hand on its original skin.
            bool fullPose = fullBody && elasticPose.PosingArms;
            Quaternion pose = fullPose ? elasticPose.CarryRotation : lens.rotation;
            Vector3 grip;
            if (retarget != null && fullBody)
                grip = retarget.Palm;
            else if (fullPose)
                grip = rightHand.position + bodyRoot.localScale.x *
                    (rightHand.rotation * (rightHandGrip * elasticMotion.palmDepth) + pose * elasticMotion.palmInset);
            else
                grip = rightHand.TransformPoint(rightHandGrip);
            if (!fullBody)
                grip += lens.TransformVector(firstPersonWeaponOffset);
            else
                grip -= pose * Vector3.up * thirdPersonWeaponDrop;
            return new Pose(grip, pose);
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
            skin.sharedMesh = showBody ? fullBody : (generatedHands ? generatedHands : firstPersonHands);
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
            int assist = GameSettings.Current.assist;
            if (assist > 0 && battle && (!hit.collider || hit.collider.gameObject.layer != BattleSession.EnemyLayer))
                return battle.AssistAim(origin, target, range, assist);
            return (target - origin).normalized;
        }

        void ReleaseBody()
        {
            if (graph.IsValid()) graph.Destroy();
            if (generatedHands) Destroy(generatedHands);
            generatedHands = null;
        }

        void OnDestroy()
        {
            roll?.Dispose();
            ReleaseBody();
        }
    }
}
