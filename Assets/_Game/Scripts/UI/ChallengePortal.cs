using S.AppServices;
using S.Battle;
using S.Infrastructure.Flow;
using S.Player;
using UnityEngine;

namespace S.UI
{
    // Measure reach from the player and aim from the active camera in either view.
    public sealed class ChallengePortal : MonoBehaviour
    {
        [SerializeField] MeshRenderer veil;
        [SerializeField, Min(.1f)] float interactionRadius = 2.4f;
        RoomTestPanel maps;
        int openedFrame;

        // Pass the entry build only to the room we are returning to, never to a save slot.
        internal BattleSession.RangeLoadout ReturnedLoadout { get; set; }

        internal static void ReturnToRoom(BattleSession.RangeLoadout loadout)
        {
            if (SceneLoadingView.IsLoading) return;
            StartMenuPlay.LoadStartRoom().completed += _ =>
            {
                var gate = FindAnyObjectByType<ChallengePortal>();
                if (gate) gate.ReturnedLoadout = loadout;
            };
        }

        void Awake() => BattleExit.ConfigureVortex(veil, SceneFlowService.StartRoomName);

        internal bool InReach(Vector3 eye, Camera view)
        {
            if (!isActiveAndEnabled || !view || SceneLoadingView.IsLoading) return false;
            var center = veil.transform.position;
            var offset = eye - center;
            if (Mathf.Abs(offset.y) > 1.45f || Vector3.Dot(offset, transform.forward) <= 0f ||
                offset.x * offset.x + offset.z * offset.z > interactionRadius * interactionRadius) return false;

            var lens = view.transform;
            if (Vector3.Dot(lens.forward, transform.forward) > -.25f ||
                Vector3.Dot(lens.forward, (center - lens.position).normalized) < .72f) return false;
            return !Physics.Linecast(eye, center, out var hit, BattleSession.MapMask, QueryTriggerInteraction.Ignore) ||
                hit.transform == transform;
        }

        internal void Open(LandscapeWalkTest walker)
        {
            maps ??= new RoomTestPanel(walker, this);
            openedFrame = Time.frameCount;
            maps.Open();
        }

        internal void Enter(string mapId, BattleSession range, string nickname)
        {
            RunContext.BeginChallenge(mapId, new BattleSession.RangeLoadout(range), nickname);
            BattleExit.ConfigureVortex(veil, mapId);
            SceneLoadingView.FromPortal(veil.transform, range.eyes);
        }

        void LateUpdate()
        {
            // Do not reuse the same F press that opened the panel as a selection.
            if (maps?.IsOpen == true && openedFrame != Time.frameCount && !SceneLoadingView.IsLoading)
                maps.InputStep();
        }

        void OnDisable() => maps?.Close();
    }
}
