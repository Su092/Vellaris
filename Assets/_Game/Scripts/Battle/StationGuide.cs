using UnityEngine;
using UnityEngine.Rendering;
using S.Battle.UI;

namespace S.Battle
{
    internal sealed class StationGuide : MonoBehaviour
    {
        internal enum Kind { Station, Exit, Boss, Chest }
        BattleHudView hud;
        LineRenderer column;
        Color tint;
        float minAlpha, width;

        internal static GameObject Attach(BattleSession game, Transform target, Kind kind)
        {
            if (!game.GuideMaterial) return null;
            var guide = new GameObject(kind + " guide");
            guide.transform.SetParent(target, false);
            guide.AddComponent<StationGuide>().Bind(game, kind);
            return guide;
        }

        void Bind(BattleSession game, Kind kind)
        {
            hud = game.Hud;
            tint = kind switch
            {
                Kind.Boss => new Color32(255, 47, 85, 255),
                Kind.Chest => new Color32(255, 203, 16, 255),
                Kind.Exit => new Color32(72, 255, 212, 255),
                _ => Color.white
            };
            minAlpha = kind == Kind.Station ? 0f : .72f;
            width = kind == Kind.Chest ? 1.2f : kind == Kind.Station ? 1.65f : 2f;
            column = gameObject.AddComponent<LineRenderer>();
            column.sharedMaterial = game.GuideMaterial;
            column.shadowCastingMode = ShadowCastingMode.Off;
            column.receiveShadows = false;
            column.useWorldSpace = false;
            column.positionCount = 2;
            column.SetPosition(0, Vector3.up * (kind == Kind.Boss ? 1.4f : .2f));
            column.SetPosition(1, Vector3.up * (game.eyes.farClipPlane * 1.5f));
            LateUpdate();
        }

        void LateUpdate()
        {
            float distance = hud.MapOffset(transform.position).magnitude;
            tint.a = Mathf.SmoothStep(minAlpha, 1f, Mathf.InverseLerp(.2f, 1f, distance));
            // Narrow nearby beacons to avoid obscuring the target in first person.
            column.startWidth = column.endWidth = width * Mathf.Lerp(.22f, 1f, distance * 2.5f);
            column.enabled = tint.a > 0f;
            column.startColor = column.endColor = tint;
        }
    }
}
