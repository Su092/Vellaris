using System.IO;
using S.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace S.EditorTools
{
    [CustomEditor(typeof(LandscapeTonePreview))]
    public sealed class LandscapeTonePreviewEditor : Editor
    {
        const string ScenePath = "Assets/_Game/Res/Scene/Arena/Arena_Scene_ToneTest.unity";

        [MenuItem("S/Environment/场景色调测试")]
        static void Open()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
            Selection.activeGameObject = Camera.main.gameObject;
        }

        public override void OnInspectorGUI()
        {
            var preview = (LandscapeTonePreview)target;
            EditorGUILayout.HelpBox("在 Game 视图看效果。播放时按 1–6 换色，按 0 查看原色。Tab 开始行走，再按一次回到原机位。", MessageType.Info);
            DrawDefaultInspector();
            using (new EditorGUI.DisabledScope(!preview.isActiveAndEnabled))
            {
                if (!GUILayout.Button("导出当前机位的六色对照图")) return;
                var path = EditorUtility.SaveFilePanel("导出六色对照图", Directory.GetCurrentDirectory(), "Arena-Tones", "png");
                if (!string.IsNullOrEmpty(path)) Export(preview, path);
            }
        }

        // Render within the same frame so grass, pose and camera are identical across the six panels.
        internal static void Export(LandscapeTonePreview preview, string path)
        {
            const int width = 1074, height = 588, gutter = 19;
            const int marginX = 34, marginY = 37;
            var camera = preview.GetComponent<Camera>();
            var original = preview.Selection;
            var target = camera.targetTexture;
            var active = RenderTexture.active;
            var buffer = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.sRGB, 4);
            var sheet = new Texture2D(2 * (marginX + width) + gutter, 2 * marginY + 3 * height + 2 * gutter,
                TextureFormat.RGB24, false);
            try
            {
                var pixels = sheet.GetRawTextureData<byte>();
                for (int i = 0; i < pixels.Length; ++i) pixels[i] = 50;
                camera.targetTexture = buffer;
                for (int i = 0; i < 6; i++)
                {
                    preview.Selection = (LandscapeTonePreview.Tone)(i + 1);
                    camera.Render();
                    RenderTexture.active = buffer;
                    sheet.ReadPixels(new Rect(0, 0, width, height),
                        marginX + (i % 2) * (width + gutter), marginY + (2 - i / 2) * (height + gutter), false);
                }
                File.WriteAllBytes(path, sheet.EncodeToPNG());
            }
            finally
            {
                preview.Selection = original;
                camera.targetTexture = target;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(buffer);
                DestroyImmediate(sheet);
            }
        }
    }
}
