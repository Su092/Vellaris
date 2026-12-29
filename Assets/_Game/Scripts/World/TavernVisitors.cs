using S.Player;
using UnityEngine;

namespace S.World
{
    [DisallowMultipleComponent]
    public sealed class TavernVisitors : MonoBehaviour
    {
        [System.Serializable]
        struct Visitor
        {
            public GameObject prefab;
            public TavernRole role;
            public float radius, height;
        }

        // Seven residents are placed in the scene. Each child is an optional visitor spot.
        const int MaxVisitors = 4;
        static int previousCount = -1;
        [SerializeField] TavernProps props;
        [SerializeField, Tooltip("进入酒馆时启用读书、持杯、递酒和装置联动")]
        bool objectInteractions;
        internal TavernProps Props => objectInteractions ? props : null;
        [SerializeField] Visitor[] pool;
        [SerializeField] TavernStation[] residents;
        [SerializeField] Transform viewer, globe, altar;
        internal Transform ArchiveGlobe => globe;
        const int Capacity = 7 + MaxVisitors;
        readonly TavernNpc[] actors = new TavernNpc[Capacity];
        TavernRelics relics;
        int active;
        internal float Nearest { get; private set; } = float.PositiveInfinity;
        static readonly int Contacts = Shader.PropertyToID("_TavernVisitors");
        static readonly Vector4[] Empty = new Vector4[Capacity];
        readonly Vector4[] footprints = new Vector4[Capacity];

        // Both starting a game and returning from an adventure load a fresh room.
        void Awake()
        {
            relics = new TavernRelics(globe, altar);
            var source = viewer.GetComponent<S.Battle.BattlePlayerView>().MotionSource;
            foreach (var resident in residents) actors[active++] = new TavernNpc(resident, source, Props);
            var random = new System.Random();
            var spots = new Transform[transform.childCount];
            for (int i = 0; i < spots.Length; i++) spots[i] = transform.GetChild(i);

            int limit = Mathf.Min(MaxVisitors, Mathf.Min(pool.Length, spots.Length));
            // Exclude the previous total within this session, even after an empty visit.
            int count = limit > 0 && previousCount >= 0 && previousCount <= limit
                ? (previousCount + random.Next(1, limit + 1)) % (limit + 1)
                : random.Next(limit + 1);
            previousCount = count;
            for (int i = 0; i < count; i++)
            {
                var visitor = Draw(pool, i, random);
                var spot = Draw(spots, i, random);
                var actor = Instantiate(visitor.prefab, spot, false);
                var body = actor.AddComponent<CapsuleCollider>();
                body.radius = visitor.radius;
                body.height = visitor.height;
                body.center = Vector3.up * (.5f * visitor.height);
                actors[active++] = new TavernNpc(new TavernStation { body = body, role = visitor.role }, source, Props);
            }
        }

        void OnDestroy()
        {
            for (int i = 0; i < active; i++) actors[i]?.Dispose();
        }

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, .1f);
            if (dt <= 0f) return;
            Vector3 observer = viewer.position;
            float spell = 0;
            Nearest = float.PositiveInfinity;
            for (int i = 0; i < active; i++)
            {
                var actor = actors[i];
                actor.Step(dt, observer);
                spell = Mathf.Max(spell, actor.Spell);
                footprints[i] = actor.Footprint;
                Nearest = Mathf.Min(Nearest, Vector3.Distance(observer, footprints[i]));
            }
            relics.Step(dt, observer, spell, objectInteractions);
            Shader.SetGlobalVectorArray(Contacts, footprints);
        }

        // Shuffle only the selected prefix. Neither a character nor a spot can be used twice.
        static T Draw<T>(T[] items, int index, System.Random random)
        {
            int pick = random.Next(index, items.Length);
            (items[index], items[pick]) = (items[pick], items[index]);
            return items[index];
        }

        void OnDisable()
        {
            Shader.SetGlobalVectorArray(Contacts, Empty);
        }
    }
}
