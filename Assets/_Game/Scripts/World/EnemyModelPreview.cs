using UnityEngine;

namespace S.World
{
    public sealed class EnemyModelPreview : MonoBehaviour
    {
        public AnimationClip walk;
        public AnimationClip attack;
        public AnimationClip deathBurst;
        public AnimationClip chargePrepare;
        public AnimationClip chargeLoop;
        public AnimationClip chargeEnd;

        [SerializeField] Material inkSplashMaterial;
        MeshCollider terrain;
        SkinnedMeshRenderer body;
        Vector3 restSize;
        bool splashPending;

        AnimationClip current;
        float elapsed, compressionDuration;

        void OnEnable()
        {
            if (!TryGetComponent<Animator>(out _)) gameObject.AddComponent<Animator>();
            body = transform.Find("Body")?.GetComponent<SkinnedMeshRenderer>();
            Play(walk);
            if (body && body.sharedMesh) restSize = EnemyInkSplash.MeasureBody(transform, body);
        }

        void Start()
        {
            var area = FindAnyObjectByType<LandscapePlayArea>();
            if (!area || !area.TryGetComponent(out terrain)) return;
            if (area.TryGetComponent<LandscapeDayNight>(out var palette)) palette.WarmInk(transform.position, inkSplashMaterial);
        }

        void Play(AnimationClip clip)
        {
            splashPending = clip == deathBurst;
            if (splashPending) compressionDuration = EnemyRupture.CompressionDuration(Random.value);
            current = clip;
            elapsed = 0f;
            current.SampleAnimation(gameObject, 0f);
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1)) Play(walk);
            if (Input.GetKeyDown(KeyCode.F2)) Play(attack);
            if (Input.GetKeyDown(KeyCode.Alpha3)) Play(deathBurst);
            if (chargePrepare && Input.GetKeyDown(KeyCode.Alpha4)) Play(chargePrepare);

            elapsed += Time.deltaTime;
            if (current == chargePrepare && elapsed >= current.length) Play(chargeLoop);
            if (current == chargeLoop && elapsed >= current.length * 3f) Play(chargeEnd);
            if ((current == attack || current == chargeEnd) && elapsed >= current.length) Play(walk);

            bool loop = current == walk || current == chargeLoop;
            float time = loop ? Mathf.Repeat(elapsed, current.length) : Mathf.Min(elapsed, current.length);
            if (current == deathBurst) time = Mathf.Min(EnemyRupture.PoseTime(elapsed, compressionDuration), current.length);
            current.SampleAnimation(gameObject, time);
            // The body visibility curve marks the explosion, including skipped frames.
            if (splashPending && body && !body.enabled)
            {
                splashPending = false;
                EnemyInkSplash.Spawn(transform, Vector3.Scale(restSize, transform.lossyScale), inkSplashMaterial, terrain: terrain, body: body);
            }
        }
    }
}
