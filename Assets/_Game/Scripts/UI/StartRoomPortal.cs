using S.Battle;
using UnityEngine;

namespace S.UI
{
    public sealed class StartRoomPortal : MonoBehaviour
    {
        [SerializeField, Min(.1f)] float interactionRadius = 1.4f;
        BattlePlayerView player;
        bool loading;
        string loadError;
        public string LoadError => loadError;

        // The interaction point stays fixed when the visible LOD changes.
        public Vector3 InteractionPoint => transform.TransformPoint(Vector3.up * 1.3f);

        void Start()
        {
            var camera = Camera.main;
            if (camera) player = camera.GetComponentInParent<BattlePlayerView>();
        }

        internal bool CanInteract()
        {
            if (loading || !player || SceneLoadingView.IsLoading) return false;
            Vector3 offset = player.EyePosition - InteractionPoint;
            return Mathf.Abs(offset.y) <= 2f && offset.x * offset.x + offset.z * offset.z <= interactionRadius * interactionRadius;
        }

        public bool TryInteract()
        {
            if (!CanInteract()) return false;
            loading = true;
            try
            {
                S.AppServices.RunContext.Begin();
                SceneLoadingView.FromPortal(transform.Find("C1_MoonGate"), Camera.main);
                return true;
            }
            catch (System.Exception ex)
            {
                loading = false;
                loadError = ex.Message;
                Debug.LogError(loadError);
                return false;
            }
        }
    }
}
