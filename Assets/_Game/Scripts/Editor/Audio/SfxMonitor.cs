using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace S.EditorTools.Audio
{
    // Preview remains editor-only. Never create listeners or modify the user's scene for auditioning.
    internal sealed class SfxMonitor : EditorWindow
    {
        static readonly System.Type Preview = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");
        static readonly MethodInfo Play = Preview?.GetMethod("PlayPreviewClip", BindingFlags.Static | BindingFlags.Public |
            BindingFlags.NonPublic, null, new[] { typeof(AudioClip), typeof(int), typeof(bool) }, null);
        static readonly MethodInfo Stop = Preview?.GetMethod("StopAllPreviewClips", BindingFlags.Static |
            BindingFlags.Public | BindingFlags.NonPublic);
        Vector2 scroll;
        SfxCatalog catalog;
        double nextRepaint;
        bool auditioning;

        [MenuItem("Tools/Audio/SFX Monitor")]
        static void Open() => GetWindow<SfxMonitor>("音效调试");

        void OnInspectorUpdate()
        {
            if (EditorApplication.isPlaying && EditorApplication.timeSinceStartup > nextRepaint)
            {
                nextRepaint = EditorApplication.timeSinceStartup + .2;
                Repaint();
            }
        }

        void StopPreview()
        {
            if (auditioning) Stop?.Invoke(null, null);
            auditioning = false;
        }

        void OnDisable() => StopPreview();

        void OnGUI()
        {
            if (!catalog) catalog = AssetDatabase.LoadAssetAtPath<SfxCatalog>(SfxCatalogBuilder.CatalogPath);
            if (!catalog)
            {
                EditorGUILayout.HelpBox("请先运行 Tools/Audio/Validate & Build SFX Catalog", MessageType.Warning);
                return;
            }

            var runtime = SfxRuntime.Instance;
            bool live = EditorApplication.isPlaying && runtime && runtime.Session != null;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("点击编号试听原始素材，数字不代表音量。", EditorStyles.boldLabel);
                if (GUILayout.Button("停止试听", GUILayout.Width(90))) StopPreview();
            }
            if (Play == null || Stop == null)
                EditorGUILayout.HelpBox("此编辑器未提供试听接口，点击编号会定位到对应 AudioClip。", MessageType.Info);
            if (live)
            {
                GUILayout.Label($"本次首次预热 {runtime.LoadMilliseconds:F2} ms    临时静音只影响游戏音效，重新进入播放模式后重置");
                using (new EditorGUILayout.HorizontalScope())
                {
                    runtime.SetMuted(GUILayout.Toggle(runtime.Muted, "全部静音"));
                    foreach (var pool in runtime.Pools)
                        runtime.SetGroupMuted(pool.group.id, GUILayout.Toggle(runtime.GroupMuted(pool.group.id),
                            $"{pool.group.id}  峰值 {pool.Peak}/{pool.voices.Length}"));
                }
            }
            else EditorGUILayout.HelpBox("进入战斗或靶场后显示实时计数。", MessageType.Info);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("规则", GUILayout.Width(110));
                GUILayout.Label("素材", GUILayout.Width(136));
                if (live)
                    foreach (string label in new[] { "请求", "启动", "合并", "超距", "静默", "缺失", "拒绝", "被抢占", "峰值" })
                        GUILayout.Label(label, GUILayout.Width(50));
            }
            foreach (var rule in catalog.rules)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(new GUIContent(rule.id.ToString(), rule.eventId), GUILayout.Width(110));
                    using (new EditorGUILayout.HorizontalScope(GUILayout.Width(136)))
                    {
                        for (int i = 0; i < rule.clips.Length; i++)
                        {
                            var clip = rule.clips[i];
                            if (!clip || !GUILayout.Button(new GUIContent((i + 1).ToString(), clip.name), GUILayout.Width(30))) continue;
                            EditorGUIUtility.PingObject(clip);
                            if (Play == null || Stop == null) continue;
                            StopPreview();
                            Play.Invoke(null, new object[] { clip, 0, false });
                            auditioning = true;
                        }
                        GUILayout.FlexibleSpace();
                    }
                    if (!live) continue;
                    var s = runtime.Stats[(int)rule.id];
                    foreach (int count in new[] { s.requests, s.started, s.merged, s.distant, s.muted, s.missing, s.rejected, s.stolen, s.peak })
                        GUILayout.Label(count.ToString(), GUILayout.Width(50));
                }
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
