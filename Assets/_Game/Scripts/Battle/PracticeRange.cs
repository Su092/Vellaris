using S.Battle.UI;
using S.Core;
using UnityEngine;

namespace S.Battle
{
    internal sealed class PracticeTargetFeedback
    {
        readonly Transform figure;
        readonly MeshRenderer puppet;
        readonly Scarecrow scarecrow;
        readonly MaterialPropertyBlock paint;
        HitReaction reaction;
        float compression;

        internal PracticeTargetFeedback(Transform anchor, Material pigment, MeshRenderer visual)
        {
            if (visual)
            {
                puppet = visual;
                figure = visual.transform;
                paint = new MaterialPropertyBlock();
            }
            else
            {
                scarecrow = new Scarecrow(anchor, pigment);
                figure = scarecrow.Figure;
            }
        }

        internal void Strike(Vector3 direction, DamageKind kind)
        {
            float strength = HitReaction.Strength(kind);
            reaction.Strike(direction, strength);
            compression = kind is DamageKind.Burn or DamageKind.Plague ? .015f : .05f * strength;
        }

        internal void Tick(float dt)
        {
            if (!reaction.Active) return;
            var push = reaction.Sample(figure.parent, dt);
            figure.localRotation = Quaternion.Euler(HitReaction.Tilt(push) * 8f);
        }

        internal void Flash(float fraction)
        {
            float squash = compression * fraction * fraction;
            figure.localScale = new Vector3(1f + squash * .5f, 1f - squash, 1f + squash * .5f);
            if (puppet)
            {
                puppet.GetPropertyBlock(paint);
                paint.SetColor("_Color", Color.Lerp(Color.white, new Color(3f, 2f, 1.6f), fraction));
                puppet.SetPropertyBlock(paint);
            }
            else scarecrow.Flash(fraction);
        }

        internal void Reset()
        {
            reaction = default;
            figure.localRotation = Quaternion.identity;
        }
    }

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
                // Keep the authored footprint stationary while the mesh rocks about its feet.
                var model = proxy.transform;
                var anchor = new GameObject(proxy.name + " · 判定").transform;
                anchor.SetParent(model.parent, false);
                anchor.SetLocalPositionAndRotation(model.localPosition, model.localRotation);
                anchor.localScale = model.localScale;
                model.SetParent(anchor, false);
                model.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                model.localScale = Vector3.one;
                var target = anchor.gameObject.AddComponent<BattleEnemy>();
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
