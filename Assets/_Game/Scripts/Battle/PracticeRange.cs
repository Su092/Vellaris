using S.Battle.UI;
using S.Core;
using UnityEngine;

namespace S.Battle
{
    internal sealed class PracticeRange
    {
        internal readonly PracticeDamage Combined = new();
        internal readonly BattleEnemy[] Targets;

        internal PracticeRange(BattleSession game, CapsuleCollider[] puppets)
        {
            Targets = new BattleEnemy[puppets.Length];
            // The collision proxies and art live under separate prefab branches.
            var art = game.ground.transform.root.GetComponentsInChildren<MeshRenderer>();
            for (int i = 0; i < puppets.Length; i++)
            {
                var proxy = puppets[i];
                var target = proxy.gameObject.AddComponent<BattleEnemy>();
                MeshRenderer visual = null;
                float nearest = .3f * .3f;
                foreach (var mesh in art)
                {
                    if (!mesh.name.StartsWith(proxy.name, System.StringComparison.Ordinal)) continue;
                    float distance = (mesh.bounds.center - proxy.bounds.center).sqrMagnitude;
                    if (distance >= nearest) continue;
                    visual = mesh;
                    nearest = distance;
                }
                target.InitPractice(game, null, proxy, visual);
                Targets[i] = target;
            }
        }

        internal PracticeRange(BattleSession game, Material pigment)
        {
            Targets = new BattleEnemy[3];
            var player = game.transform;
            var centre = player.position + player.forward * 8f;
            for (int i = 0; i < Targets.Length; i++)
            {
                var point = game.GroundBelow(centre + player.right * ((i - 1) * 2.3f));
                var target = new GameObject("稻草人 " + (i + 1)).AddComponent<BattleEnemy>();
                target.transform.SetPositionAndRotation(point, player.rotation);
                target.InitPractice(game, pigment);
                game.Hud.AddMarker(target.transform, BattleHudView.Marker.Enemy);
                Targets[i] = target;
            }
        }

        internal void Reset()
        {
            Combined.Reset();
            foreach (var target in Targets) target.ResetPractice();
        }
    }
}
