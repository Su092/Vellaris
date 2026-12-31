using UnityEngine;

namespace S.World
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshRenderer))]
    public sealed class LandscapeDayNight : MonoBehaviour
    {
        [SerializeField] Material dayGround;
        [SerializeField] Material nightGround;
        [SerializeField] Material daySky;
        [SerializeField] Material nightSky;
        [SerializeField, Min(0f)] float transitionSeconds = 3f;

        [SerializeField] Transform obstacleGroup;
        [SerializeField] LandscapePropMotion.Pair[] motionMeshes;
        [SerializeField] Mesh mapleTree, mapleLeaf;
        LandscapePropMotion motion;
        bool started;

        [SerializeField, Tooltip("Optional automatic clock for scenery outside battle.")]
        StartMenuDayNightCycle cycle;
        static readonly int NightId = Shader.PropertyToID("_Night");
        static readonly int MapId = Shader.PropertyToID("_Map");
        static readonly int ArenaNightBlendId = Shader.PropertyToID("_ArenaNightBlend");
        static readonly int ArenaGreenBlendId = Shader.PropertyToID("_ArenaGreenBlend");
        MeshRenderer[] obstacles;
        Material originalObstacle, blendedObstacle;
        MeshRenderer surface;
        Material originalGround, originalSky;
        Material blendedGround, blendedSky;
        float phase, greenPhase;
        bool transitionDuringVictory;

        bool inkReady;
        public void WarmInk(Vector3 origin, Material material)
        {
            if (inkReady || !material) return;
            if (obstacleGroup) EnemyInkSplash.PrepareScenery(obstacleGroup);
            EnemyInkSplash.Prewarm(GetComponent<MeshCollider>(), origin, material);
            inkReady = true;
        }

        public Transform ObstacleGroup => obstacleGroup;
        public bool TargetIsNight { get; private set; }
        public bool TargetIsGreen { get; private set; }
        public float GreenBlend => Mathf.SmoothStep(0f, 1f, greenPhase);
        public float NightBlend => Mathf.SmoothStep(0f, 1f, phase) * (1f - GreenBlend);

        /// <summary>Request a period. Repeating the request preserves the transition in progress.</summary>
        public void SetNight(bool night, bool duringVictory = false)
        {
            transitionDuringVictory = duringVictory;
            TargetIsNight = night;
            SetGreen(false);
        }

        // The underlying day/night target is remembered while the green palette is visible.
        public void SetGreen(bool green) => TargetIsGreen = green;

        void OnEnable()
        {
            if (!dayGround || !nightGround || !daySky || !nightSky)
            {
                Debug.LogError("Assign both ground and sky palettes to LandscapeDayNight.", this);
                enabled = false;
                return;
            }

            surface = GetComponent<MeshRenderer>();
            originalGround = surface.sharedMaterial;
            originalSky = RenderSettings.skybox;
            blendedGround = new Material(dayGround) { hideFlags = HideFlags.DontSave };
            blendedSky = new Material(daySky) { hideFlags = HideFlags.DontSave };
            if (obstacleGroup)
            {
                obstacles = obstacleGroup.GetComponentsInChildren<MeshRenderer>();
                if (obstacles.Length > 0)
                {
                    originalObstacle = obstacles[0].sharedMaterial;
                    blendedObstacle = new Material(originalObstacle) { hideFlags = HideFlags.DontSave };
                    foreach (var obstacle in obstacles) obstacle.sharedMaterial = blendedObstacle;
                }
            }
            ApplyPalette();
            surface.sharedMaterial = blendedGround;
            RenderSettings.skybox = blendedSky;
            if (started) BindMotion();
        }

        // Let battle initialization build ink receivers and colliders from the original meshes.
        void Start()
        {
            started = true;
            BindMotion();
        }

        void BindMotion()
        {
            if (blendedObstacle && motionMeshes != null && motionMeshes.Length > 0)
                motion = new LandscapePropMotion(obstacles, blendedObstacle, motionMeshes, mapleTree, mapleLeaf);
        }

        void Update()
        {
            motion?.Tick(Time.deltaTime);
            if (cycle)
            {
                TargetIsNight = cycle.TargetIsNight;
                if (phase != cycle.Phase)
                {
                    phase = cycle.Phase;
                    ApplyPalette();
                }
                return;
            }
            float target = TargetIsNight ? 1f : 0f;
            float greenTarget = TargetIsGreen ? 1f : 0f;
            if (phase == target && greenPhase == greenTarget) return;
            float dt = transitionDuringVictory ? Time.unscaledDeltaTime : Time.deltaTime;
            if (dt <= 0f) return;
            float step = transitionSeconds > 0f ? dt / transitionSeconds : 1f;
            phase = Mathf.MoveTowards(phase, target, step);
            greenPhase = Mathf.MoveTowards(greenPhase, greenTarget, step);
            ApplyPalette();
        }

        void ApplyPalette()
        {
            float weight = Mathf.SmoothStep(0f, 1f, phase);
            Shader.SetGlobalFloat(ArenaNightBlendId, NightBlend);
            Shader.SetGlobalFloat(ArenaGreenBlendId, GreenBlend);
            blendedGround.Lerp(dayGround, nightGround, weight);
            // Material.Lerp can perturb even equal floats. Relief selects the maple courtyard by exact map ID.
            if (dayGround.HasProperty(MapId)) blendedGround.SetFloat(MapId, dayGround.GetFloat(MapId));
            blendedSky.Lerp(daySky, nightSky, weight);
            if (blendedObstacle) blendedObstacle.SetFloat(NightId, weight);
        }

        void OnDisable()
        {
            motion?.Restore();
            motion = null;
            Shader.SetGlobalFloat(ArenaNightBlendId, 0f);
            Shader.SetGlobalFloat(ArenaGreenBlendId, 0f);
            if (surface && blendedGround && surface.sharedMaterial == blendedGround)
                surface.sharedMaterial = originalGround;
            if (blendedSky && RenderSettings.skybox == blendedSky)
                RenderSettings.skybox = originalSky;
            if (blendedObstacle)
            {
                foreach (var obstacle in obstacles)
                    if (obstacle && obstacle.sharedMaterial == blendedObstacle) obstacle.sharedMaterial = originalObstacle;
                Destroy(blendedObstacle);
                blendedObstacle = null;
            }
            if (blendedGround) Destroy(blendedGround);
            if (blendedSky) Destroy(blendedSky);
        }
    }
}
