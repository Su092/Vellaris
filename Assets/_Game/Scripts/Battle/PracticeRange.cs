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
            for (int i = 0; i < puppets.Length; i++)
            {
                var proxy = puppets[i];
                var target = proxy.gameObject.AddComponent<BattleEnemy>();
                target.InitPractice(game, null, proxy, proxy.GetComponent<MeshRenderer>());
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
