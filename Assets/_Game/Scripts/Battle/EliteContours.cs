using System.Collections.Generic;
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
        static readonly int SampleStep = Shader.PropertyToID("_EliteSilhouetteStep");

        readonly List<SkinnedMeshRenderer> bodies = new();
        readonly List<SkinnedMeshRenderer> visible = new();
        readonly Plane[] frustum = new Plane[6];
        Camera view;
        CommandBuffer commands;
        Material contour;

        public void Track(SkinnedMeshRenderer body)
        {
            if (!bodies.Contains(body)) bodies.Add(body);
        }

        public void Untrack(SkinnedMeshRenderer body) => bodies.Remove(body);

        void OnEnable()
        {
            view = GetComponent<Camera>();
            contour = new Material(Resources.Load<Shader>("Battle_Shader_EliteContour"))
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
            foreach (var body in bodies)
                if (body && body.enabled && !body.forceRenderingOff && body.gameObject.activeInHierarchy &&
                    (view.cullingMask & (1 << body.gameObject.layer)) != 0 &&
                    GeometryUtility.TestPlanesAABB(frustum, body.bounds))
                    visible.Add(body);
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
            commands.SetGlobalVector(SampleStep, new Vector4(1f / width, 1f / height, radius, 0));
            DrawBodies(1);
            commands.ReleaseTemporaryRT(Mask);
        }

        void DrawBodies(int pass)
        {
            for (int i = 0; i < visible.Count; i++)
            {
                var body = visible[i];
                commands.SetGlobalFloat(Identity, i + 1);
                for (int part = 0; part < body.sharedMesh.subMeshCount; part++)
                    commands.DrawRenderer(body, contour, part, pass);
            }
        }

        void OnDisable()
        {
            view.RemoveCommandBuffer(DrawEvent, commands);
            commands.Release();
            Destroy(contour);
        }
    }
}
