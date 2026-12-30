using System.Collections.Generic;
using S.Infrastructure.Content;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    [RequireComponent(typeof(Camera)), DisallowMultipleComponent]
    public sealed class EliteContours : MonoBehaviour
    {
        const CameraEvent DrawEvent = CameraEvent.BeforeForwardAlpha;
        static readonly int Mask = Shader.PropertyToID("_EliteSilhouetteMask");
        static readonly int Identity = Shader.PropertyToID("_EliteSilhouetteId");
        static readonly int BossCenter = Shader.PropertyToID("_BossContourCenter");
        static readonly int SampleStep = Shader.PropertyToID("_EliteSilhouetteStep");

        readonly List<SkinnedMeshRenderer> bodies = new List<SkinnedMeshRenderer>();
        readonly List<SkinnedMeshRenderer> visible = new List<SkinnedMeshRenderer>();
        readonly HashSet<SkinnedMeshRenderer> bosses = new HashSet<SkinnedMeshRenderer>();
        readonly Plane[] frustum = new Plane[6];
        Camera view;
        CommandBuffer commands;
        Material contour;

        public void Track(SkinnedMeshRenderer body, bool boss = false)
        {
            if (!bodies.Contains(body)) bodies.Add(body);
            if (boss) bosses.Add(body);
            else bosses.Remove(body);
        }

        public void Untrack(SkinnedMeshRenderer body)
        {
            bodies.Remove(body);
            bosses.Remove(body);
        }

#if UNITY_EDITOR
        internal bool TracksBoss(SkinnedMeshRenderer body) => bosses.Contains(body);
#endif

        void OnEnable()
        {
            view = GetComponent<Camera>();
            contour = new Material(ContentCatalog.EliteContourShader)
                { hideFlags = HideFlags.HideAndDontSave };
            commands = new CommandBuffer { name = "Elite silhouettes" };
            view.AddCommandBuffer(DrawEvent, commands);
        }

        void OnPreCull()
        {
            commands.Clear();
            if (bodies.Count == 0) return;
            GeometryUtility.CalculateFrustumPlanes(view, frustum);
            visible.Clear();
            for (int i = 0; i < bodies.Count; i++)
            {
                var body = bodies[i];
                if (body && body.enabled && !body.forceRenderingOff && body.gameObject.activeInHierarchy &&
                    (view.cullingMask & (1 << body.gameObject.layer)) != 0 &&
                    GeometryUtility.TestPlanesAABB(frustum, body.bounds))
                    visible.Add(body);
            }
            if (visible.Count == 0) return;

            int width = Mathf.Max(1, view.scaledPixelWidth);
            int height = Mathf.Max(1, view.scaledPixelHeight);
            commands.GetTemporaryRT(Mask, width, height, 24, FilterMode.Point, RenderTextureFormat.RFloat,
                RenderTextureReadWrite.Linear);
            commands.SetRenderTarget(Mask);
            commands.ClearRenderTarget(true, true, Color.clear);
            DrawBodies(0);

            commands.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            float radius = Mathf.Max(1f, height / 360f);
            commands.SetGlobalVector(SampleStep, new Vector4(1f / width, 1f / height, radius, Time.time));
            DrawBodies(1);
            commands.ReleaseTemporaryRT(Mask);
        }

        void DrawBodies(int pass)
        {
            for (int i = 0; i < visible.Count; i++)
            {
                var body = visible[i];
                // The signed float mask keeps each silhouette unique and marks bosses without an extra pass.
                bool boss = bosses.Contains(body);
                commands.SetGlobalFloat(Identity, boss ? -(i + 1) : i + 1);
                if (boss && pass == 1)
                    commands.SetGlobalVector(BossCenter, view.WorldToViewportPoint(body.bounds.center));
                int subMeshCount = body.sharedMesh.subMeshCount;
                for (int part = 0; part < subMeshCount; part++)
                    commands.DrawRenderer(body, contour, part, pass);
            }
        }

        void OnDisable()
        {
            if (view && commands != null) view.RemoveCommandBuffer(DrawEvent, commands);
            commands?.Release();
            if (contour) Destroy(contour);
        }
    }
}
