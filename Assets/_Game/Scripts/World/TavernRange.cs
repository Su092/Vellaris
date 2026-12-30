using S.Battle;
using S.Battle.UI;
using S.Player;
using UnityEngine;

namespace S.World
{
    // The authored floor defines the room, independently of the rack's smaller interaction strip.
    [DefaultExecutionOrder(-180)]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class TavernRange : MonoBehaviour
    {
        [SerializeField] Transform training;
        [SerializeField] BattleHeldWeapon fallback;
        [SerializeField] BattleHudView hud;
        [SerializeField] WaterDropRound waterDrop;
        [SerializeField] Material white, black, crystal, ink;
        [SerializeField] Mesh pearl;

        LandscapeWalkTest walker;
        RangeWeaponRack rack;
        BattleSession session;
        BoxCollider floor;
        Mesh surface;

        void Start()
        {
            floor = GetComponent<BoxCollider>();
            walker = FindFirstObjectByType<LandscapeWalkTest>();
            rack = transform.root.GetComponentInChildren<RangeWeaponRack>();
            // Awake has built the tavern avatar. Warm the range before the first playable frame.
            if (walker) PrepareRange();
        }

        bool Inside(Vector3 position)
        {
            var p = transform.InverseTransformPoint(position) - floor.center;
            var half = floor.size * .5f;
            // Small dead band at the arch prevents repeated draw/holster on the threshold.
            return Mathf.Abs(p.x) < half.x - (session && session.enabled ? .04f : .24f)
                && Mathf.Abs(p.z) < half.z && p.y > -.4f && p.y < 3.8f;
        }

        void Update()
        {
            if (!walker || !walker.isActiveAndEnabled || Time.timeScale <= 0f) return;
            bool inside = Inside(walker.transform.position);
            if (inside == (session && session.enabled)) return;
            if (!inside) { session.LeaveRoomRange(); return; }
            session.EnterRoomRange(fallback);
        }

        void PrepareRange()
        {
            session = walker.gameObject.AddComponent<BattleSession>();
            session.eyes = walker.GetComponentInChildren<Camera>();
            session.ground = CombatFloor();
            session.hudPrefab = hud;
            session.white = white;
            session.black = black;
            session.crystal = crystal;
            session.inkSplashMaterial = ink;
            var targets = training.GetComponentsInChildren<CapsuleCollider>();
            session.PrepareRoomRange(rack, waterDrop, pearl, targets);
            walker.GetComponent<BattlePlayerView>().PrepareRangeRig(fallback);
        }

        // Ground queries for splash decals and area effects require a mesh in metre units.
        MeshCollider CombatFloor()
        {
            var b = new Bounds(floor.center, floor.size);
            var a = b.min;
            var c = b.max;
            surface = new Mesh { name = "Practice floor" };
            surface.vertices = new [] {
                a, new Vector3(c.x,a.y,a.z), new Vector3(c.x,a.y,c.z), new Vector3(a.x,a.y,c.z),
                new Vector3(a.x,c.y,a.z), new Vector3(c.x,c.y,a.z), c, new Vector3(a.x,c.y,c.z)
            };
            surface.triangles = new [] {
                4,7,6, 4,6,5, 0,1,2, 0,2,3, 0,4,5, 0,5,1,
                1,5,6, 1,6,2, 2,6,7, 2,7,3, 3,7,4, 3,4,0
            };
            surface.RecalculateNormals();
            var ground = gameObject.AddComponent<MeshCollider>();
            ground.sharedMesh = surface;
            floor.enabled = false;
            return ground;
        }

        void OnDestroy()
        {
            if (surface) Destroy(surface);
        }
    }
}
