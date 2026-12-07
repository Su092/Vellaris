using S.Player;
using S.UI;
using UnityEngine;

namespace S.World
{
    [RequireComponent(typeof(Animation))]
    public sealed class StartRoomCrystalOrb : MonoBehaviour
    {
        [System.Serializable]
        sealed class Ring
        {
            public Transform pivot;
            [Tooltip("Final orientation in pedestal-local degrees.")]
            public Vector3 dockAngles;

            Vector3 startPosition;
            Quaternion startRotation;
            Quaternion targetRotation;

            public void Capture()
            {
                startPosition = pivot.localPosition;
                startRotation = pivot.localRotation;
                targetRotation = Quaternion.Euler(dockAngles);
            }

            public void Dock(Vector3 center, float progress, float direction)
            {
                if (progress >= 1f)
                {
                    pivot.SetLocalPositionAndRotation(center, targetRotation);
                    return;
                }

                var turn = Quaternion.AngleAxis(direction * 360f * progress, Vector3.up);
                var alignment = Quaternion.Slerp(startRotation, targetRotation, progress);
                // Interpolate the plane normal separately so a yaw change cannot dip the hoop into the tray.
                var normal = Vector3.Slerp(startRotation * Vector3.up, targetRotation * Vector3.up, progress);
                alignment = Quaternion.FromToRotation(alignment * Vector3.up, normal) * alignment;
                pivot.SetLocalPositionAndRotation(Vector3.Lerp(startPosition, center, progress), turn * alignment);
            }
        }

        enum Motion { Idle, Docking, Docked }

        [SerializeField] Ring inner;
        [SerializeField] Ring outer;
        [SerializeField] Vector3 localCenter;
        [SerializeField, Min(.1f)] float interactionRadius = 1.4f;
        [SerializeField, Min(.1f)] float dockDuration = 1.8f;
        [Tooltip("Maximum lift above the docking point, in meters.")]
        [SerializeField, Range(0f, .025f)] float dockedLift = .014f;
        [Tooltip("Inner ring hover cycle, in seconds.")]
        [SerializeField, Min(.5f)] float dockedPeriod = 3f;
        [SerializeField] Sprite pageCard;
        [SerializeField] Sprite pageAccent;
        [SerializeField] Font pageFont;
        Camera roomCamera;
        LandscapeWalkTest walker;
        OrbGrowthPage page;
        bool viewing, walkerWasEnabled, previousCursorVisible;
        CursorLockMode previousLock;
        Vector3 previousPosition, approach;
        Quaternion previousRotation;
        float previousFov, openedAt;
        Transform eyes;
        CanvasGroup pageInk;
        bool closing;
        Vector3 closePosition;
        Quaternion closeRotation;
        float closeFov, closeTime;
        Motion motion;
        float started;

        public bool IsDocked => motion == Motion.Docked;

        void Start()
        {
            roomCamera = Camera.main;
            eyes = roomCamera.transform;
            walker = eyes.GetComponentInParent<LandscapeWalkTest>();
        }

        void LateUpdate()
        {
            if (viewing && Input.GetKeyDown(KeyCode.Escape)) ClosePage();

            if (closing) ReturnCamera();
            else if (viewing) FrameOrb();

            if (motion == Motion.Docked)
            {
                float phase = (Time.time - started) * (2f * Mathf.PI / Mathf.Max(.5f, dockedPeriod));
                // Both hoops start at the dock with zero vertical speed and stay above the tray.
                inner.pivot.localPosition = localCenter + Vector3.up * (.5f * dockedLift * (1f - Mathf.Cos(phase)));
                outer.pivot.localPosition = localCenter + Vector3.up * (.375f * dockedLift * (1f - Mathf.Cos(.8f * phase)));
                return;
            }

            if (motion != Motion.Docking) return;
            float elapsed = Mathf.Clamp01((Time.time - started) / Mathf.Max(.1f, dockDuration));
            float progress = Mathf.SmoothStep(0f, 1f, elapsed);
            inner.Dock(localCenter, progress, 1f);
            outer.Dock(localCenter, progress, -1f);
            if (elapsed >= 1f)
            {
                motion = Motion.Docked;
                started = Time.time;
                if (viewing && !closing) page.gameObject.SetActive(true);
            }
        }

        internal bool CanInteract(out Vector3 delta)
        {
            delta = Vector3.zero;
            if (viewing || motion == Motion.Docking || !eyes) return false;
            delta = eyes.position - transform.TransformPoint(localCenter);
            return Mathf.Abs(delta.y) <= 1.5f && delta.x * delta.x + delta.z * delta.z <= interactionRadius * interactionRadius;
        }

        public bool TryInteract()
        {
            if (!CanInteract(out var delta)) return false;
            OpenPage(delta);
            if (IsDocked) return true;

            // Capture the visible pose before releasing the animation's transform bindings.
            inner.Capture();
            outer.Capture();
            var idle = GetComponent<Animation>();
            idle.Stop();
            idle.enabled = false;
            inner.Dock(localCenter, 0f, 1f);
            outer.Dock(localCenter, 0f, -1f);
            started = Time.time;
            motion = Motion.Docking;
            return true;
        }

        void OpenPage(Vector3 offset)
        {
            if (!page)
            {
                var root = new GameObject("局外养成", typeof(RectTransform), typeof(OrbGrowthPage));
                root.transform.SetParent(transform, false);
                page = root.GetComponent<OrbGrowthPage>();
                page.Build(pageCard, pageAccent, pageFont, ClosePage);
                pageInk = root.AddComponent<CanvasGroup>();
            }
            pageInk.alpha = 1;
            pageInk.interactable = pageInk.blocksRaycasts = true;
            page.gameObject.SetActive(IsDocked);
            previousPosition = eyes.localPosition;
            previousRotation = eyes.localRotation;
            previousFov = roomCamera.fieldOfView;
            previousLock = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            walkerWasEnabled = walker && walker.enabled;
            if (walkerWasEnabled) walker.enabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            approach = Vector3.ProjectOnPlane(offset, Vector3.up).normalized;
            if (approach.sqrMagnitude < .5f) approach = -transform.forward;
            openedAt = Time.unscaledTime;
            viewing = true;
        }

        void FrameOrb()
        {
            var focus = transform.TransformPoint(localCenter - Vector3.up * .14f);
            var position = focus + approach * 1.45f + Vector3.up * .39f;
            var rotation = Quaternion.LookRotation(focus - position);
            const float fov = 42f;
            // Frame the model center at 26% of the viewport width.
            float yaw = Mathf.Atan(.48f * roomCamera.aspect * Mathf.Tan(fov * .5f * Mathf.Deg2Rad));
            rotation *= Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            float t = Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - openedAt) / .45f);
            var parent = eyes.parent;
            eyes.SetPositionAndRotation(Vector3.Lerp(parent.TransformPoint(previousPosition), position, t),
                Quaternion.Slerp(parent.rotation * previousRotation, rotation, t));
            roomCamera.fieldOfView = Mathf.Lerp(previousFov, fov, t);
        }

        public void ClosePage()
        {
            if (!viewing || closing) return;
            closing = true;
            closeTime = Time.unscaledTime;
            closePosition = eyes.localPosition;
            closeRotation = eyes.localRotation;
            closeFov = roomCamera.fieldOfView;
            pageInk.interactable = pageInk.blocksRaycasts = false;
        }

        void ReturnCamera()
        {
            float t = Mathf.SmoothStep(0, 1, (Time.unscaledTime - closeTime) / .2f);
            pageInk.alpha = Mathf.Clamp01(1f - 1.5f * t);
            eyes.SetLocalPositionAndRotation(Vector3.Lerp(closePosition, previousPosition, t),
                Quaternion.Slerp(closeRotation, previousRotation, t));
            roomCamera.fieldOfView = Mathf.Lerp(closeFov, previousFov, t);
            if (t >= 1) RestoreView();
        }

        void RestoreView()
        {
            if (!viewing) return;
            closing = viewing = false;
            if (page) page.gameObject.SetActive(false);
            if (eyes) eyes.SetLocalPositionAndRotation(previousPosition, previousRotation);
            if (roomCamera) roomCamera.fieldOfView = previousFov;
            if (walkerWasEnabled && walker) walker.enabled = true;
            Cursor.lockState = previousLock;
            Cursor.visible = previousCursorVisible;
        }

        void OnDisable() => RestoreView();
    }
}
