using S.Infrastructure.Flow;
using S.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace S.UI
{
    // The visit belongs to the loaded camera. Direct launches and the main menu range keep their own controls.
    internal sealed class RoomTestVisit : MonoBehaviour
    {
        LandscapeTonePreview preview;
        LandscapeTonePreview.Tone last;
        Text hint;
        float hideAt;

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
                var visit = Camera.main.gameObject.AddComponent<RoomTestVisit>();
                if (destination == SceneId.PracticeRange)
                {
                    visit.enabled = false; // The range uses its regular pause menu to return.
                    return;
                }
                visit.preview = visit.GetComponent<LandscapeTonePreview>();
                visit.preview.Selection = tone;
                var canvas = Instantiate(Resources.Load<Canvas>("Room_Prefab_Prompt"));
                canvas.name = "Palette controls";
                canvas.transform.Find("Keycap").gameObject.SetActive(false);
                visit.hint = canvas.transform.Find("Confirmation").GetComponent<Text>();
                visit.hint.rectTransform.sizeDelta = new Vector2(1760, 64);
                visit.hint.rectTransform.anchorMin = visit.hint.rectTransform.anchorMax = new Vector2(.5f, .94f);
                LanguageFonts.Apply(visit.hint);
                visit.ShowHint();
            }
        }

        void ShowHint()
        {
            last = preview.Selection;
            hint.text = Loc.Format("room.testKeys", Loc.T($"room.tone{(int)last}"));
            hint.enabled = true;
            hideAt = Time.unscaledTime + 6f;
        }

        internal static void ReturnToLobby()
        {
            if (!SceneLoadingView.IsLoading) SceneFlowService.Load(SceneId.StartRoom);
        }

        void LateUpdate()
        {
            if (SceneLoadingView.IsLoading) return;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                ReturnToLobby();
                return;
            }
            if (last != preview.Selection || Input.GetKeyDown(KeyCode.Tab)) ShowHint();
            if (Time.unscaledTime >= hideAt) hint.enabled = false;
        }
    }
}
