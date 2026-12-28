using UnityEngine;

namespace S.World
{
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(MeshRenderer))]
    public sealed class LandscapePlayArea : MonoBehaviour
    {
        [SerializeField, Min(1f)] float radius = 104f;
        [SerializeField] TextAsset footprint;
        LandscapeFootprint shape;
        TextAsset loaded;

        internal LandscapeFootprint Boundary
        {
            get
            {
                if (loaded != footprint)
                {
                    shape = footprint ? new LandscapeFootprint(footprint) : null;
                    loaded = footprint;
                }
                return shape;
            }
        }

        static readonly int Circle = Shader.PropertyToID("_PlayCircle");
        MeshRenderer ground;
        MaterialPropertyBlock properties;
        Vector4 applied;

        public float Radius => Mathf.Max(1f, radius);
        public Vector2 Centre => new Vector2(transform.position.x, transform.position.z);

        public bool Contains(Vector2 position, float inset)
        {
            var local = position - Centre;
            var boundary = Boundary;
            if (boundary != null) return boundary.Contains(local, inset);
            float limit = Mathf.Max(0f, Radius - inset);
            return local.sqrMagnitude <= limit * limit;
        }

        public Vector2 ClampPosition(Vector2 position, float inset)
        {
            Vector2 centre = Centre;
            var boundary = Boundary;
            if (boundary != null) return centre + boundary.Clamp(position - centre, inset);
            return centre + Vector2.ClampMagnitude(position - centre, Mathf.Max(0f, Radius - inset));
        }

        void OnEnable()
        {
            ground = GetComponent<MeshRenderer>();
            properties = new MaterialPropertyBlock();
            UpdateCircle();
        }

        void Update() => UpdateCircle();

        void UpdateCircle()
        {
            var centre = Centre;
            var circle = new Vector4(centre.x, centre.y, footprint ? 0f : Radius, 0f);
            if (circle == applied) return;
            ground.GetPropertyBlock(properties);
            properties.SetVector(Circle, circle);
            ground.SetPropertyBlock(properties);
            applied = circle;
        }

        void OnDisable()
        {
            if (!ground) return;
            ground.GetPropertyBlock(properties);
            properties.SetVector(Circle, Vector4.zero);
            ground.SetPropertyBlock(properties);
            applied = Vector4.zero;
        }
    }
}
