using S.Core;
using S.Player;
using S.Infrastructure.Flow;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    // Resolve the camera after player movement, before BattleSession fires in LateUpdate.
    [DefaultExecutionOrder(-150)]
    [RequireComponent(typeof(CharacterController))]
    public sealed partial class BattlePlayerView : MonoBehaviour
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
        QingciLocomotion locomotion;
        SupportHand bodySupport, handSupport;
        SupportHand Support => ShowingBody ? bodySupport : handSupport;
        QingciRoll roll;
        DashStrokes rollStrokes;
        CarrySway bodySway, handSway;
        CarrySway Sway => ShowingBody ? bodySway : handSway;
        Transform leftFoot, rightFoot;
        Quaternion armRotation = Quaternion.identity;
        float readyWeight, swayTime, swing, restWeight, shotRecovery;
        const float RangeDrawDuration = .65f;
        float rangeDrawLeft;
        bool hitPending;
        HitReaction hitReaction;

        internal void NotifyDamage(Vector3 direction, float strength)
        {
            hitPending = true;
            hitReaction.Strike(direction, strength);
        }

        internal const float ModelScale = 1.155f;
        internal AnimationClip Idle => idle;
        internal QingciMotionSource MotionSource => new QingciMotionSource(model, idle, run, elasticMotion);
        internal PlayerRoster Roster { get; private set; }
        internal PlayerRoster.Character Character { get; private set; }
        SkinnedMeshRenderer handsSkin;
        PlayerRoster.Character qingci;
        Vector3 firstPersonGrip;
        // Use the rendered rig even during a camera blend or when a wall hides the body.
        internal bool IsRolling => movement && movement.SprintRemaining > 0f;
        internal bool ShowingBody => bodyRoot.parent == transform;
        Vector3 ActiveGrip => ShowingBody ? Character.points.gripOffset : firstPersonGrip;
        const float BodyRevealDistance = .85f;
        const float ShoulderTurnTime = .06f;
        const float MaxShoulderLagDegrees = 7f;
        // The run pose lifts the shoulder seam. Lower the hands with the same blend as the animation.
        internal const float RunHandsDrop = .084f;
        internal static readonly Quaternion HandsRotation = Quaternion.Euler(-30f, 0f, 0f);
        static readonly int HandsProperty = Shader.PropertyToID("_FirstPersonHands");
        static readonly int HandProjectionY = Shader.PropertyToID("_HandProjectionY");
        MaterialPropertyBlock shading;
        Transform bodyRoot, weaponMount;
        BattleHeldWeapon weapon;
        Mesh fullBody;
        Vector3 feetLocal;

        BattleSession battle;
        Camera viewCamera;
        CharacterController controller;
        float sceneHeight, sceneRadius;
        Vector3 sceneCenter;
        LandscapeWalkTest movement;
        Vector2 cameraAngles;
        SkinnedMeshRenderer skin;
        Vector3 eyeLocal;
        float transition, boomDistance;
        Vector3 previousEye, previousBoomDirection;
        float obstacleDistance, obstacleVelocity;
        bool thirdPerson;

        // Keep the authored shoulder pivot and combat target independent of camera mode.
        internal Vector3 EyePosition => transform.TransformPoint(feetLocal + (eyeLocal - feetLocal) * Character.bodyScale);
        Vector3 FirstPersonEye => transform.TransformPoint(Character.points.FirstPersonEye(eyeLocal, feetLocal.y));

        // Read the active port after the carry pose, grip correction and weapon animation.
        internal Vector3 MuzzlePosition => weapon.MuzzlePosition;
        // The session can sample a new weapon clip after the player's LateUpdate.
        internal void PlayShot(bool sustained)
        {
            shotRecovery = .2f;
            weapon.Fire(sustained, automatic: true);
            FollowSupport();
        }

        internal void UpdateCharge()
        {
            weapon.UpdateCharge(battle.Gun.ChargeActive, Time.deltaTime);
            FollowSupport();
        }

        void FollowSupport()
        {
            if (weapon.Grip.support && !roll.Altered && !roll.Concealed) Support.Apply(weapon);
        }

        void Awake()
        {
            battle = GetComponent<BattleSession>();
            viewCamera = battle ? battle.eyes : GetComponentInChildren<Camera>();
            eyeLocal = transform.InverseTransformPoint(viewCamera.transform.position);
            controller = GetComponent<CharacterController>();
            sceneHeight = controller.height;
            sceneRadius = controller.radius;
            sceneCenter = controller.center;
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
            if (bodyRoot) UpdateCamera(0f);
        }

        void Start()
        {
            if (!thirdPerson) return;
            cameraAngles = new Vector2(movement.LookPitch, transform.eulerAngles.y);
            UpdateCamera(0f);
        }

        internal void ObserveGuests(float distance, bool talking) =>
            locomotion?.Performance?.Observe(distance, talking);

        internal void SwitchRoomCharacter(PlayerRoster.Character next)
        {
            if (Character == next || battle && !battle.InRoomRange) return;
            Rebuild(next, battle);
            Roster.Select(next);
            if (pendingRig != null) PrepareRangeRig(pendingRig.Fallback);
        }

        // Only the first visit needs a cold rig. Never put the preview weapon into the loadout.
        sealed class RangeRig
        {
            internal PlayerRoster.Character Character;
            internal BattleHeldWeapon Fallback, Prefab, Weapon;
            internal Transform Root;
            internal QingciLocomotion Motion;

            internal void Release()
            {
                Motion.Dispose();
                if (Root) Destroy(Root.gameObject);
            }
        }

        RangeRig pendingRig;

        internal void PrepareRangeRig(BattleHeldWeapon fallback)
        {
            pendingRig?.Release();
            var prefab = Character.initialWeapon ? Character.initialWeapon : fallback;
            var root = CreateBodyRoot(Character);
            pendingRig = new RangeRig
            {
                Character = Character, Fallback = fallback, Prefab = prefab,
                Root = root,
                Motion = CreateLocomotion(root, Character, true, movement.Terrain),
                Weapon = Instantiate(prefab, root, false)
            };
            root.gameObject.SetActive(false);
        }

        internal void SetRangeWeapon(BattleSession owner, BattleHeldWeapon selected)
        {
            WeaponPrefab = selected;
            Rebuild(Character, owner);
            rangeDrawLeft = owner ? RangeDrawDuration : 0f;
        }

        void Rebuild(PlayerRoster.Character next, BattleSession owner)
        {
            ReleaseBody();
            bodyRoot.gameObject.SetActive(false);
            Destroy(bodyRoot.gameObject);
            if (weaponMount)
            {
                weaponMount.gameObject.SetActive(false);
                Destroy(weaponMount.gameObject);
            }
            weapon = null;
            weaponMount = null;
            handSupport = bodySupport = null;
            handSway = bodySway = null;
            roll = null;
            armRotation = Quaternion.identity;
            readyWeight = shotRecovery = swing = restWeight = 0f;
            hitPending = false;
            hitReaction = default;
            battle = owner;
            BuildBody(next);
            if (!battle) skin.enabled = ShowingBody && movement.isActiveAndEnabled;
        }

        void BuildBody(PlayerRoster.Character character)
        {
            // Rebuilds also run on character swaps and when entering/leaving the room range.
            // Always start from the scene capsule and keep its bottom on the same plane.
            float height = sceneHeight * character.bodyScale;
            if (controller.height != height)
            {
                controller.radius = sceneRadius * character.bodyScale;
                controller.height = height;
                controller.center = sceneCenter + Vector3.up * ((height - sceneHeight) * .5f);
            }
            BuildRig(character, battle, movement.Terrain);
            if (battle)
            {
                handSway = new CarrySway(locomotion.Source);
                bodySway = locomotion.Retarget == null ? handSway : new CarrySway(bodyRoot);
                var hips = locomotion.Source.Find("Rig/Root/Bounce/Hips");
                leftFoot = hips.Find("Leg.L/Foot.L");
                rightFoot = hips.Find("Leg.R/Foot.R");
                // The tavern walker has no landscape terrain. Exclude the range floor from wall clearance.
                roll = new QingciRoll(controller, bodyRoot, skin, feetLocal,
                    battle.InRoomRange ? battle.ground : movement.Terrain);
                roll.BindAccessories(weapon.gameObject);
                UpdateWeaponMount();
            }
        }

        Transform CreateBodyRoot(PlayerRoster.Character character)
        {
            var root = Instantiate(character.model, transform).transform;
            root.SetLocalPositionAndRotation(feetLocal, Quaternion.identity);
            root.localScale = Vector3.one * (ModelScale * character.bodyScale);
            return root;
        }

        void BuildRig(PlayerRoster.Character character, bool armed, MeshCollider terrain)
        {
            Character = character;
            qingci = Roster.Qingci;
            firstPersonGrip = qingci.points.gripOffset;
            feetLocal = controller.center - Vector3.up * (controller.height * .5f);
            var prepared = armed ? pendingRig : null;
            if (prepared != null)
            {
                pendingRig = null;
                if (prepared.Character != character || prepared.Prefab != WeaponPrefab)
                {
                    prepared.Release();
                    prepared = null;
                }
            }
            bodyRoot = prepared?.Root ?? CreateBodyRoot(character);
            if (prepared != null) bodyRoot.gameObject.SetActive(true);
            rackHead = bodyRoot.Find("Rig/Root/Bounce/Hips/Chest/Head");
            headLook = Vector2.zero;
            headOffsetApplied = false;
            if (transition == 0f) viewCamera.transform.position = FirstPersonEye;
            skin = bodyRoot.GetComponentInChildren<SkinnedMeshRenderer>();
            locomotion = prepared?.Motion ?? CreateLocomotion(bodyRoot, character, armed, terrain);
            // Tavern motion installs elbow weights and volume corrections on the visible mesh.
            fullBody = skin.sharedMesh;
            // The same animated skeleton drives Qingci's hands and the third-person retarget.
            handsSkin = locomotion.Source.GetComponentInChildren<SkinnedMeshRenderer>();
            if (handsSkin != skin) handsSkin.sharedMesh = firstPersonHands;
            shading = new MaterialPropertyBlock();
            if (handsFieldOfView > 0f)
                shading.SetFloat(HandProjectionY, 1f / Mathf.Tan(.5f * Mathf.Deg2Rad * handsFieldOfView));
            if (armed)
            {
                handSupport = new SupportHand(locomotion.Source, false);
                bodySupport = locomotion.Retarget == null ? handSupport : new SupportHand(bodyRoot, true);
            }
            if (battle)
            {
                weaponMount = new GameObject("Right hand weapon mount").transform;
                weaponMount.SetParent(transform, false);
                if (!WeaponPrefab) WeaponPrefab = character.initialWeapon ? character.initialWeapon : defaultWeapon;
                weapon = prepared?.Weapon ?? Instantiate(WeaponPrefab, weaponMount, false);
                if (prepared != null) weapon.transform.SetParent(weaponMount, false);
            }
            SetBodyVisible(thirdPerson && boomDistance >= BodyRevealDistance);
            locomotion.Retarget?.Apply(0f, !ShowingBody);
        }

        QingciLocomotion CreateLocomotion(Transform body, PlayerRoster.Character character, bool armed,
            MeshCollider terrain, bool includeSkin = true, float offset = 0f) =>
            new QingciLocomotion(body, character.model == model ? null : model, idle, run,
                terrain, elasticMotion, armed, includeSkin, offset, armed ? null : character.id);

        internal QingciLocomotion CreateGuestMotion(Transform body, PlayerRoster.Character character, float offset) =>
            CreateLocomotion(body, character, false, movement.Terrain, includeSkin: false, offset: offset);

        internal void EquipWeapon(BattleHeldWeapon prefab)
        {
            Support.Restore();
            var next = Instantiate(prefab,weaponMount,false);
            next.SetView(ShowingBody,shading);
            weapon.gameObject.SetActive(false);
            Destroy(weapon.gameObject);
            weapon = next;
            roll.BindAccessories(next.gameObject);
            WeaponPrefab = prefab;
        }

        void LateUpdate()
        {
            if (battle && !battle.Playing)
            {
                if (battle.BattleFinished) ReleaseStrokes();
                return;
            }
            if (!battle)
            {
                // Keep the avatar in the paused scene. Dialogue hides it for the close-up.
                if (Time.timeScale == 0f) return;
                if (!movement.isActiveAndEnabled)
                {
                    handsSkin.enabled = false;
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
            if (headOffsetApplied)
            {
                rackHead.localRotation = sampledHead;
                headOffsetApplied = false;
            }
            Support?.Restore();
            Sway?.Restore();
            roll?.Restore();
            double previousStride = locomotion.StrideCycles;
            locomotion.Advance(dt, velocity);
            if (battle && battle.Sounds.Meadow && controller.isGrounded && !IsRolling &&
                velocity.x * velocity.x + velocity.z * velocity.z > .01f &&
                System.Math.Floor(previousStride * 2) < System.Math.Floor(locomotion.StrideCycles * 2))
                battle.Sounds.Play(SfxId.GrassStep);
            if (useShoulderCamera) UpdateCamera(dt);
            else bodyRoot.localPosition = handsOffset - Vector3.up * (RunHandsDrop * locomotion.RunWeight);
            if (weapon)
            {
                shotRecovery = Mathf.Max(0f, shotRecovery - dt);
                bool firing = !IsRolling && (input.FireHeld || input.FirePressed) && !battle.UIPointer && !battle.Clearing;
                float ready = firing || battle.Gun.ChargeActive || battle.Gun.Channeling ||
                    battle.FocusActive || shotRecovery > 0f ? 1f : 0f;
                // Only the entrance uses the slower lift. A shot or roll takes priority.
                if (rangeDrawLeft > 0f)
                    rangeDrawLeft = ready > 0f || IsRolling ? 0f : Mathf.Max(0f, rangeDrawLeft - Mathf.Min(dt, .05f));
                bool resting = ready == 0f && battle.Gun.ReloadLeft <= 0f && !IsRolling;
                restWeight = Mathf.MoveTowards(restWeight, resting ? 1f : 0f, dt * (resting ? 4f : 18f));
                swayTime = Mathf.Repeat(swayTime + dt, 200f * Mathf.PI);
                // Read the authored phase before directional steps or a jump redirect the feet.
                var feet = locomotion.Source.InverseTransformVector(leftFoot.position - rightFoot.position);
                float phase = controller.isGrounded ? Mathf.Clamp(feet.z / .11f, -1f, 1f) : 0f;
                swing = Mathf.Lerp(swing, phase * locomotion.RunWeight, 1f - Mathf.Exp(-24f * dt));
                readyWeight = Mathf.MoveTowards(readyWeight, ready, dt * (ready > readyWeight ? 10f : 4f));
            }
            ApplyBodyPose(dt, velocity, controller.isGrounded);
            FollowRack(dt);
            hitPending = false;
            if (!battle)
            {
                // Empty hands hang below the first-person camera in the tavern.
                if (handsSkin != skin) handsSkin.enabled = false;
                skin.enabled = ShowingBody;
                return;
            }
            var local = transform.InverseTransformDirection(velocity);
            float side = Mathf.Clamp(local.x / PlayerDef.WalkSpeed, -1f, 1f);
            float lowered = Mathf.SmoothStep(0f, 1f, rangeDrawLeft / RangeDrawDuration);
            if (!ShowingBody && lowered > 0f)
                bodyRoot.localPosition += Vector3.down * (.42f * lowered);
            armRotation = Sway.Apply(ShowingBody ? transform.rotation : viewCamera.transform.rotation,
                swayTime, swing, side * swing, Mathf.SmoothStep(0f, 1f, restWeight), ShowingBody, lowered);
            float remaining = elasticMotion.rollEnabled ? movement.SprintRemaining : 0f;
            roll.Show(remaining, velocity, dt, ShowingBody,
                elasticMotion.rollSoftness, elasticMotion.rollSpin);
            if (remaining > 0f)
                rollStrokes ??= new DashStrokes(transform, battle, false);
            float rollHeight = .43f * controller.radius / .34f;
            rollStrokes?.Tick(viewCamera, transform.TransformPoint(feetLocal), rollHeight,
                velocity, remaining > 0f, !ShowingBody, dt);
            // Lower the idle hands while inspecting a display. Keep the normal pose for an attack.
            if (!ShowingBody && battle.RackFocus > 0f && !IsRolling)
                bodyRoot.localPosition += Vector3.down * (.22f * battle.RackFocus * (1f - readyWeight));
            weaponMount.localScale = Vector3.one * roll.AccessoryScale;
            UpdateWeaponMount();
            weapon.Tick(battle.Gun, dt, battle.FocusActive);
            if (!ShowingBody) bodyRoot.localPosition += qingci.handViewOffset;
            FollowSupport();
        }

        void ApplyBodyPose(float dt, Vector3 velocity, bool grounded)
        {
            var push = hitReaction.Sample(transform, dt);
            if (IsRolling) push *= .25f;
            // Camera-space hands have no visible chest. Move them before resolving
            // the grip so the weapon follows without rotating the camera.
            if (!ShowingBody)
                bodyRoot.localPosition += new Vector3(.055f * push.x, .025f * push.z, .05f * push.z);
            locomotion.Apply(dt, transform.InverseTransformDirection(velocity), grounded,
                ShowingBody, viewCamera.transform.rotation, hitPending, readyWeight,
                hitTilt: HitReaction.Tilt(push) * 15f);
        }

        void UpdateWeaponMount()
        {
            var mount = ResolveMount(locomotion.RightHand, bodyRoot, viewCamera.transform, ShowingBody,
                locomotion.Elastic, locomotion.Retarget, rightHandGrip, firstPersonWeaponOffset, thirdPersonWeaponDrop, elasticMotion,
                ActiveGrip, armRotation);
            weaponMount.SetPositionAndRotation(mount.position, mount.rotation);
        }

        internal static Pose ResolveMount(Transform rightHand, Transform bodyRoot, Transform lens,
            bool fullBody, QingciElasticMotion elasticPose, QingciRetarget retarget, Vector3 rightHandGrip,
            Vector3 firstPersonWeaponOffset, float thirdPersonWeaponDrop, ElasticMotionSettings elasticMotion,
            Vector3 gripOffset, Quaternion armRotation)
        {
            // The other rigs have a centred palm. Qingci's inset is specific
            // to the off-axis hand on its original skin.
            bool fullPose = fullBody && elasticPose.PosingArms;
            Quaternion pose = armRotation * (fullPose ? elasticPose.CarryRotation : lens.rotation);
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
            // First-person framing stays in camera space while the wrist turns about the palm.
            return new Pose(grip + (fullBody ? pose : lens.rotation) * gripOffset, pose);
        }

        Transform rackHead;
        Quaternion sampledHead;
        Vector2 headLook;
        bool headOffsetApplied;

        void FollowRack(float dt)
        {
            if (!battle || !battle.InRoomRange || !ShowingBody || !rackHead || IsRolling)
            {
                headLook = Vector2.zero;
                return;
            }
            var rack = battle.RoomRack;
            Vector2 target = Vector2.zero;
            if (rack && rack.Engaged)
            {
                // Aim at the panel from the head, not from the centred camera.
                Vector3 local = transform.InverseTransformDirection(rack.LookPoint() - rackHead.position);
                float yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                float pitch = -Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
                target = new Vector2(Mathf.Clamp(pitch * .38f, -14f, 9f),
                    Mathf.Clamp(yaw * .55f, -28f, 28f)) * rack.FocusAmount;
            }
            headLook = Vector2.Lerp(headLook, target, 1f - Mathf.Exp(-10f * dt));
            if (headLook.sqrMagnitude < .0001f) return;
            // Preserve the sampled idle/retarget pose and any secondary horn motion.
            sampledHead = rackHead.localRotation;
            var turn = Quaternion.Euler(headLook.x, headLook.y, 0f);
            rackHead.rotation = transform.rotation * turn * Quaternion.Inverse(transform.rotation) * rackHead.rotation;
            headOffsetApplied = true;
        }

        void UpdateCamera(float dt)
        {
            transition = Mathf.MoveTowards(transition, thirdPerson ? 1f : 0f, dt / switchDuration);
            float blend = Mathf.SmoothStep(0f, 1f, transition);
            Vector3 eye = Vector3.Lerp(FirstPersonEye, EyePosition, blend);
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
            float wanted = length * blend;
            Vector3 direction = boom.normalized;
            // Keep the manual perspective blend independent of collision recovery.
            if (wanted > 0f)
                boomDistance = Mathf.Min(wanted, CameraClearance(eye, direction, length, dt));
            else
            {
                previousBoomDirection = Vector3.zero;
                boomDistance = 0f;
            }
            lens.position = eye + direction * boomDistance;
            if (battle && battle.RoomRack && dt > 0f)
                battle.RoomRack.FrameDisplay(viewCamera, movement, dt);
            // A small gap between hide and reveal prevents flicker while grazing a wall.
            bool showBody = boomDistance >= (ShowingBody ? BodyRevealDistance : BodyRevealDistance + .1f);
            if (showBody != ShowingBody) SetBodyVisible(showBody);
            if (!showBody)
            {
                float lower = Mathf.SmoothStep(0f, .55f, boomDistance / BodyRevealDistance);
                bodyRoot.localPosition = handsOffset - Vector3.up * (RunHandsDrop * locomotion.RunWeight + lower);
            }
        }

        // Predict a short part of the camera sweep so a pillar or corner doesn't
        // force the whole correction into the first frame that clips it.
        float CameraClearance(Vector3 eye, Vector3 direction, float length, float dt)
        {
            const float lookAhead = .22f;
            const float retractTime = .11f, returnTime = .26f;

            // Cover the entire near plane, including its corners on wide screens.
            float near = viewCamera.nearClipPlane;
            float halfHeight = near * Mathf.Tan(.5f * viewCamera.fieldOfView * Mathf.Deg2Rad);
            float radius = Mathf.Sqrt(near * near + halfHeight * halfHeight * (1f + viewCamera.aspect * viewCamera.aspect)) + .04f;
            float limit = Physics.CheckSphere(eye, radius, BattleSession.MapMask, QueryTriggerInteraction.Ignore)
                ? 0f : Cast(eye, direction);

            if (dt <= 0f || previousBoomDirection == Vector3.zero)
            {
                obstacleDistance = limit;
                obstacleVelocity = 0f;
            }
            else
            {
                float goal = limit;
                float ahead = lookAhead / dt;
                // Bound prediction during a dash or a sudden mouse turn.
                var shift = Vector3.ClampMagnitude((eye - previousEye) * ahead, .66f);
                var turn = Vector3.ClampMagnitude((direction - previousBoomDirection) * ahead, .5f);
                if (limit > 0f && shift.sqrMagnitude + turn.sqrMagnitude > .0001f)
                {
                    float predicted = Cast(eye + shift, (direction + turn).normalized);
                    // When already following a wall, avoid pulling too far in and
                    // rebounding as the player stops. Anticipate deeper cuts fully.
                    float cut = Mathf.Max(0f, limit - predicted);
                    float weight = Mathf.SmoothStep(.5f, 1f, Mathf.InverseLerp(.62f, 1.2f, cut));
                    goal -= cut * weight;
                }

                if ((goal - obstacleDistance) * obstacleVelocity < 0f) obstacleVelocity = 0f;
                float damping = goal < obstacleDistance ? retractTime : returnTime;
                obstacleDistance = Mathf.SmoothDamp(obstacleDistance, goal, ref obstacleVelocity,
                    damping, Mathf.Infinity, dt);
                // Never let smoothing leave the near plane inside a real obstruction.
                if (obstacleDistance > limit)
                {
                    obstacleDistance = limit;
                    obstacleVelocity = 0f;
                }
            }
            previousEye = eye;
            previousBoomDirection = direction;
            return obstacleDistance;

            float Cast(Vector3 origin, Vector3 axis) =>
                Physics.SphereCast(origin, radius, axis, out var hit, length, BattleSession.MapMask, QueryTriggerInteraction.Ignore)
                    ? Mathf.Max(0f, hit.distance - .025f) : length;
        }

        void SetBodyVisible(bool showBody)
        {
            bodyRoot.SetParent(showBody ? transform : viewCamera.transform, false);
            bodyRoot.localRotation = showBody ? Quaternion.identity : HandsRotation;
            bodyRoot.localPosition = showBody ? feetLocal : handsOffset;
            // First-person hands share Qingci's camera-space rig and weapon sockets.
            if (locomotion.Retarget != null)
                locomotion.Source.localScale = showBody ? Vector3.one : Vector3.one / Character.bodyScale;
            var visible = showBody ? skin : handsSkin;
            if (skin == handsSkin) skin.sharedMesh = showBody ? fullBody : firstPersonHands;
            else (showBody ? handsSkin : skin).enabled = false;
            visible.enabled = true;
            visible.shadowCastingMode = showBody ? ShadowCastingMode.On : ShadowCastingMode.Off;
            shading.SetFloat(HandsProperty, showBody ? 0f : 1f);
            visible.SetPropertyBlock(shading);
            if (weapon) weapon.SetView(showBody, shading);
        }

        internal Vector3 ShotDirection(Vector3 origin, float range)
        {
            Transform lens = viewCamera.transform;
            // Begin the reticle query at the player's depth so a target behind the
            // character cannot turn a forward shot back toward the camera.
            Vector3 aim = battle && battle.AtWeaponRack
                ? viewCamera.ViewportPointToRay(new Vector2(.5f, .5f) + battle.RackGaze).direction
                : lens.forward;
            Vector3 rayStart = lens.position + aim * Mathf.Max(0f, Vector3.Dot(origin - lens.position, aim));
            int mask = BattleSession.MapMask | (1 << BattleSession.EnemyLayer);
            Vector3 target = Physics.Raycast(rayStart, aim, out var hit, range, mask, QueryTriggerInteraction.Ignore)
                ? hit.point : rayStart + aim * range;
            int assist = GameSettings.Current.assist;
            if (assist > 0 && battle && (!hit.collider || hit.collider.gameObject.layer != BattleSession.EnemyLayer))
                return battle.AssistAim(origin, target, range, assist);
            return (target - origin).normalized;
        }

        void ReleaseStrokes()
        {
            rollStrokes?.Dispose();
            rollStrokes = null;
        }

        void ReleaseBody()
        {
            ReleaseStrokes();
            locomotion?.Dispose();
            roll?.Dispose();
        }

        void OnDestroy()
        {
            pendingRig?.Release();
            ReleaseBody();
        }
    }
}
