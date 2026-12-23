using S.Infrastructure.Flow;
using S.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace S.UI
{
    // Only the range needs a marker to distinguish a lobby visit from a main menu launch.
    internal sealed class RoomTestVisit : MonoBehaviour
    {
        internal static void Enter(SceneId destination, LandscapeTonePreview.Tone tone = default)
        {
            if (SceneLoadingView.IsLoading) return;
            SceneFlowService.Load(destination);
            SceneManager.sceneLoaded += Bind;

            void Bind(Scene scene, LoadSceneMode mode)
            {
                if (mode != LoadSceneMode.Single) return;
                SceneManager.sceneLoaded -= Bind;
                if (scene.name != SceneFlowService.NameOf(destination)) return;
                if (destination == SceneId.ToneTest)
                    Camera.main.GetComponent<LandscapeTonePreview>().Selection = tone;
                else if (destination == SceneId.PracticeRange)
                    Camera.main.gameObject.AddComponent<RoomTestVisit>();
            }
        }

        internal static void ReturnToLobby()
        {
            if (!SceneLoadingView.IsLoading) SceneFlowService.Load(SceneId.StartRoom);
        }
    }
}
