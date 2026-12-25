using S.Infrastructure.Flow;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace S.UI
{
    // Only the range needs a marker to distinguish a lobby visit from a main menu launch.
    internal sealed class RoomTestVisit : MonoBehaviour
    {
        internal static void EnterRange()
        {
            if (SceneLoadingView.IsLoading) return;
            SceneFlowService.Load(SceneId.PracticeRange);
            SceneManager.sceneLoaded += Bind;

            void Bind(Scene scene, LoadSceneMode mode)
            {
                if (mode != LoadSceneMode.Single) return;
                SceneManager.sceneLoaded -= Bind;
                if (scene.name == SceneFlowService.PracticeRangeName)
                    Camera.main.gameObject.AddComponent<RoomTestVisit>();
            }
        }

        internal static void ReturnToLobby()
        {
            if (!SceneLoadingView.IsLoading) SceneFlowService.Load(SceneId.StartRoom);
        }
    }
}
