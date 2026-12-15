using UnityEngine;

namespace S.Battle
{
    // One stationary hit box on the parent, only the painted figure sways on impact.
    internal sealed class Scarecrow
    {
        readonly Transform figure;
        readonly MeshRenderer bullseye;
        readonly MaterialPropertyBlock paint = new();
        readonly Material pigment;
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly Color32 Straw = new(249, 191, 83, 255), Wood = new(126, 69, 57, 255),
            Ink = new(73, 41, 65, 255), Linen = new(255, 234, 179, 255),
            Coral = new(238, 73, 76, 255), Jade = new(66, 165, 150, 255);

        internal Scarecrow(Transform parent, Material material)
        {
            pigment = material;
            figure = new GameObject("草扎偶").transform;
            figure.SetParent(parent, false);
            Piece("木桩", "Cylinder", Wood, new(0, .55f, 0), new(.14f, .62f, .14f));
            Piece("底座", "Cylinder", Ink, new(0, .08f, 0), new(.65f, .08f, .65f));
            Piece("横杆", "Cylinder", Wood, new(0, 1.23f, 0), new(.09f, .84f, .09f), 90);
            foreach (int sign in new[] { -1, 1 })
            {
                Piece("袖", "Sphere", Jade, new(.42f * sign, 1.23f, 0), new(.43f, .23f, .25f), -9 * sign);
                for (int j = -1; j <= 1; j++)
                    Piece("麦穗", "Cube", Straw, new(.709f * sign, 1.23f + j * .055f, 0),
                        new(.27f, .05f, .09f), j * 16 * sign);
                Piece("束带", "Cylinder", Coral, new(.585f * sign, 1.23f, 0), new(.226f, .04f, .226f), 90);
            }
            Piece("衣身", "Sphere", Jade, new(0, 1.015f, 0), new(.82f, .91f, .56f));
            Piece("围巾", "Sphere", Coral, new(0, 1.385f, 0), new(.59f, .16f, .51f));
            Piece("布偶", "Sphere", Linen, new(0, 1.625f, 0), new(.59f, .53f, .52f));
            foreach (int sign in new[] { -1, 1 })
                Piece("纽扣", "Sphere", Ink, new(.108f * sign, 1.62f, -.237f), new(.055f, .087f, .04f));
            Piece("鼻子", "Cube", Coral, new(0, 1.56f, -.254f), new(.066f, .066f, .05f), 45);
            Piece("帽顶", "Sphere", Straw, new(0, 1.846f, 0), new(.62f, .49f, .58f), 8);
            Piece("帽带", "Cylinder", Wood, new(0, 1.85f, 0), new(.628f, .053f, .61f), 8);
            Piece("帽檐", "Cylinder", Straw, new(0, 1.8f, 0), new(.94f, .032f, .83f), 8);
            Piece("红环", "Sphere", Coral, new(0, 1.045f, -.218f), new(.61f, .61f, .19f));
            Piece("白环", "Sphere", Linen, new(0, 1.045f, -.267f), new(.443f, .443f, .126f));
            bullseye = Piece("靶心", "Sphere", Coral, new(0, 1.045f, -.305f), new(.244f, .244f, .101f));
        }

        MeshRenderer Piece(string name, string mesh, Color32 color, Vector3 position, Vector3 size, float tilt = 0)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(figure, false);
            part.transform.localPosition = position;
            var geometry = Resources.GetBuiltinResource<Mesh>(mesh + ".fbx");
            var bounds = geometry.bounds.size;
            // Built-in meshes use different unit extents. Cylinder heights here are half lengths.
            part.transform.localScale = new Vector3(size.x / bounds.x,
                size.y * (mesh == "Cylinder" ? 2f : 1f) / bounds.y, size.z / bounds.z);
            part.transform.localRotation = Quaternion.Euler(0, 0, tilt);
            part.GetComponent<MeshFilter>().sharedMesh = geometry;
            var surface = part.GetComponent<MeshRenderer>();
            surface.sharedMaterial = pigment;
            paint.SetColor(ColorId, color);
            surface.SetPropertyBlock(paint);
            return surface;
        }

        internal void Flash(float strength)
        {
            figure.localRotation = Quaternion.Euler(5f * Mathf.Sin(strength * Mathf.PI), 0, 0);
            paint.SetColor(ColorId, Color.Lerp(Coral, Color.white, strength));
            bullseye.SetPropertyBlock(paint);
        }
    }
}
