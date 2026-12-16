using UnityEngine;

namespace S.World
{
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class StartMenuDayNightCycle : MonoBehaviour
    {
        [SerializeField, Min(0f)] float dayHoldSeconds = 27f;
        [SerializeField, Min(0.1f)] float transitionSeconds = 18f;
        [SerializeField, Min(0f)] float nightHoldSeconds = 27f;

        [SerializeField] bool driveRoomLighting;
        [SerializeField] Light[] roomKeyLights;
        static readonly int RoomKeys = Shader.PropertyToID("_TavernKeyLights");
        Matrix4x4 previousKeys;
        static readonly int RoomNight = Shader.PropertyToID("_ArenaNightBlend");
        static readonly int TavernActive = Shader.PropertyToID("_TavernActive");
        static readonly int NightBlend = Shader.PropertyToID("_StartMenuNightBlend");
        static float? nextRoomTime;
        float elapsed;
        float previousBlend, previousRoomNight, previousTavern;
        bool rendering;

        public float Duration => dayHoldSeconds + nightHoldSeconds + 2f * transitionSeconds;
        public float NightAmount { get; private set; }

        public float Phase { get; private set; }
        public bool TargetIsNight { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHandoff() => nextRoomTime = null;

        public void ContinueInStartRoom() => nextRoomTime = elapsed;

        void OnEnable()
        {
            SetCycleTime(nextRoomTime ?? 0f);
            nextRoomTime = null;
        }

        void Update() => SetCycleTime(elapsed + Time.deltaTime);

        public void SetCycleTime(float seconds)
        {
            elapsed = Mathf.Repeat(seconds, Duration);
            float sinceDay = elapsed - dayHoldSeconds;
            float sinceNight = sinceDay - transitionSeconds - nightHoldSeconds;
            TargetIsNight = sinceDay >= 0f && sinceNight < 0f;
            Phase = Mathf.Clamp01(sinceDay / transitionSeconds) - Mathf.Clamp01(sinceNight / transitionSeconds);
            NightAmount = Mathf.SmoothStep(0f, 1f, Phase);
        }

        // Bind for this camera only, including explicit Camera.Render previews.
        void OnPreRender()
        {
            previousBlend = Shader.GetGlobalFloat(NightBlend);
            Shader.SetGlobalFloat(NightBlend, NightAmount);
            if (driveRoomLighting)
            {
                // Pack the three shadow-casting fixtures for a single, continuous cel key.
                previousKeys = Shader.GetGlobalMatrix(RoomKeys);
                var keys = Matrix4x4.zero;
                for (int i = 0; roomKeyLights != null && i < Mathf.Min(roomKeyLights.Length, 3); i++)
                {
                    var lamp = roomKeyLights[i];
                    if (!lamp || !lamp.isActiveAndEnabled) continue;
                    var p = lamp.transform.position;
                    keys.SetRow(i, new Vector4(p.x, p.y, p.z, lamp.intensity * lamp.range));
                }
                Shader.SetGlobalMatrix(RoomKeys, keys);
                previousTavern = Shader.GetGlobalFloat(TavernActive);
                Shader.SetGlobalFloat(TavernActive, 1f);
                previousRoomNight = Shader.GetGlobalFloat(RoomNight);
                Shader.SetGlobalFloat(RoomNight, NightAmount);
            }
            rendering = true;
        }

        void OnPostRender() => RestoreBlend();
        void OnDisable() => RestoreBlend();

        void RestoreBlend()
        {
            if (!rendering) return;
            Shader.SetGlobalFloat(NightBlend, previousBlend);
            if (driveRoomLighting)
            {
                Shader.SetGlobalMatrix(RoomKeys, previousKeys);
                Shader.SetGlobalFloat(TavernActive, previousTavern);
                Shader.SetGlobalFloat(RoomNight, previousRoomNight);
            }
            rendering = false;
        }
    }
}
