using S.Battle.UI;
using UnityEngine;

namespace S.Battle
{
    internal static class BattleExit
    {
        // Day swatches from LandscapeDaylight (Map01 uses Arena_Shader_Palette).
        // Map08 uses both the coral cap and teal stem.
        static (Color current, Color ground) Palette(string id) => id switch
        {
            "Map01" => (new Color32(210, 62, 101, 255), new Color32(211, 167, 159, 255)),
            "Map02" => (new Color32(112, 89, 216, 255), new Color32(206, 172, 214, 255)),
            "Map03" => (new Color32(85, 157, 221, 255), new Color32(234, 192, 227, 255)),
            "Map04" => (new Color32(53, 169, 180, 255), new Color32(181, 216, 165, 255)),
            "Map05" => (new Color32(229, 51, 37, 255), new Color32(243, 227, 207, 255)),
            "Map06" => (new Color32(41, 71, 114, 255), new Color32(158, 185, 220, 255)),
            "Map07" => (new Color32(189, 81, 42, 255), new Color32(245, 181, 82, 255)),
            "Map08" => (new Color32(255, 118, 88, 255), new Color32(39, 119, 118, 255)),
            _ => (new Color32(72, 200, 172, 255), Color.white)
        };

        internal static Transform Create(BattleSession game, GameObject prefab, Vector3 position,
            float yaw, string map, bool alternate)
        {
            var root = new GameObject("Map exit " + map).transform;
            root.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            var collider = root.gameObject.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, 1.45f, 0f);
            collider.size = new Vector3(1.46f, 2.9f, .18f);

            // Clone just the vortex. The frame, its LODs and the start-room interaction stay behind.
            var veil = Object.Instantiate(prefab.transform.Find("C1_MoonGate"), root, false);
            veil.localScale = new Vector3(2.1f, 3.3f, 1f);
            var surface = veil.GetComponent<MeshRenderer>();
            Color current = ConfigureVortex(surface, map, alternate);
            var beacon = Color.Lerp(current, Color.white, .22f);
            game.Hud.AddMarker(root, BattleHudView.Marker.Exit, beacon);
            StationGuide.Attach(game, root, StationGuide.Kind.Exit, beacon);
            return root;
        }

        // Both the field exits and the challenge gate use the same frameless C1
        // material. FromPortal reads these renderer overrides for the transition.
        internal static Color ConfigureVortex(MeshRenderer surface, string map, bool alternate = false)
        {
            var props = new MaterialPropertyBlock();
            props.SetFloat("_BattleExit", 1f);
            props.SetFloat("_TimeOffset", alternate ? 2.4f : 0f);
            // The return gate keeps the tavern material's own currents and highlights.
            Color current;
            if (map == S.Infrastructure.Flow.SceneFlowService.StartRoomName)
                current = surface.sharedMaterial.GetColor("_Current");
            else
            {
                var palette = Palette(map);
                current = palette.current;
                props.SetFloat("_MapPalette", 1f);
                props.SetColor("_Current", current);
                props.SetColor("_Porcelain", palette.ground);
            }
            surface.SetPropertyBlock(props);
            return current;
        }
    }
}
