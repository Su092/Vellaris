using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public sealed class StationWeaponPreview : MonoBehaviour, IDragHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public RawImage picture;
        GameObject stage;
        Camera previewCamera;
        RenderTexture target;
        Transform pivot;
        float phase, yaw;

        internal PartDetailView Detail;
        BattleHeldWeapon shown;
        public void OnPointerEnter(PointerEventData e) { if (Detail && shown) Detail.ShowGun(this, shown); }
        public void OnPointerExit(PointerEventData e) { if (Detail) Detail.Leave(this); }

        internal void Show(BattleHeldWeapon source)
        {
            shown = source;
            if (stage) ReleasePreview();
            stage = new GameObject("Station model preview");
            stage.transform.position = new Vector3(0,-2000,0);
            pivot = new GameObject("Rotation pivot").transform;
            pivot.SetParent(stage.transform,false);
            var model = Instantiate(source,pivot,false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            var surfaces = model.GetComponentsInChildren<Renderer>();
            var bounds = surfaces[0].bounds;
            foreach (var renderer in surfaces)
            {
                bounds.Encapsulate(renderer.bounds);
                renderer.gameObject.layer = 5;
            }
            model.transform.position -= bounds.center - pivot.position;
            yaw = bounds.size.z > bounds.size.x ? 77 : -13;
            pivot.localRotation = Quaternion.Euler(0,yaw,0);
            previewCamera = new GameObject("Station camera").AddComponent<Camera>();
            previewCamera.transform.SetParent(stage.transform,false);
            previewCamera.enabled = false;
            previewCamera.orthographic = true;
            previewCamera.clearFlags = CameraClearFlags.SolidColor;
            previewCamera.backgroundColor = Color.clear;
            previewCamera.cullingMask = 1 << 5;
            previewCamera.allowHDR = false;
            previewCamera.transform.localPosition = new Vector3(0,.45f,-4) * bounds.size.magnitude;
            previewCamera.transform.LookAt(pivot);
            previewCamera.farClipPlane = bounds.size.magnitude*6 + 1;
            previewCamera.nearClipPlane = .01f;
            target = new RenderTexture(840,480,24,RenderTextureFormat.ARGB32);
            target.Create();
            previewCamera.targetTexture = target;
            previewCamera.aspect = (float)target.width/target.height;
            float diameter = new Vector2(bounds.size.x,bounds.size.z).magnitude;
            previewCamera.orthographicSize = Mathf.Max(bounds.size.y + diameter*.12f,diameter/previewCamera.aspect)*.57f;
            var key = new GameObject("Preview light").AddComponent<Light>();
            key.transform.SetParent(stage.transform,false);
            key.type = LightType.Point;
            key.cullingMask = previewCamera.cullingMask;
            key.transform.localPosition = new Vector3(-1,2,-2)*bounds.size.magnitude;
            key.range = bounds.size.magnitude*6;
            key.intensity = 1.6f;
            picture.texture = target;
            phase = 0;
            Draw();
        }

        void Draw()
        {
            stage.SetActive(true);
            previewCamera.Render();
            stage.SetActive(false);
        }

        void Update()
        {
            phase += Time.unscaledDeltaTime * 1.8f;
            picture.rectTransform.anchoredPosition = new Vector2(0,Mathf.Sin(phase)*8);
        }

        public void OnDrag(PointerEventData e)
        {
            if (!stage || e.button != PointerEventData.InputButton.Left) return;
            var rect = (RectTransform)transform;
            var camera = e.pressEventCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rect,e.position,camera,out var now);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rect,e.position-e.delta,camera,out var previous);
            yaw += (now.x-previous.x)*.55f;
            pivot.localRotation = Quaternion.Euler(0,yaw,0);
            Draw();
        }

        void OnDisable() => ReleasePreview();

        void ReleasePreview()
        {
            picture.texture = null;
            if (previewCamera) previewCamera.targetTexture = null;
            if (target) { target.Release(); Destroy(target); }
            if (stage) Destroy(stage);
            stage = null;
            target = null;
            previewCamera = null;
        }
    }
}
