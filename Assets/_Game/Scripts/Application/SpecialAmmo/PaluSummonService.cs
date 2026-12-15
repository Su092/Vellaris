using System.Collections;
using System.Collections.Generic;
using S.Battle;
using S.Core;
using S.Core.Balance;
using S.Infrastructure.PhysicsQuery;
using UnityEngine;

namespace S.AppServices.SpecialAmmoServices
{
    internal sealed class PaluSummonService
    {
        const int Enemies = 1 << BattleSession.EnemyLayer;

        readonly BattleSession game;
        readonly MonoBehaviour coroutineHost;
        readonly List<GameObject> allies = new List<GameObject>(4);

        bool Finished => game.Safe || game.Screen == ScreenState.Defeat || game.Screen == ScreenState.Victory;

        public PaluSummonService(BattleSession game, MonoBehaviour coroutineHost)
        {
            this.game = game;
            this.coroutineHost = coroutineHost;
        }

        public void Summon(Shot shot, Vector3 point)
        {
            GameDataCatalog.Current.TryGetSpecialAmmo(Part.Palu, shot.Level, out var sp);
            int maxAllies = sp.MaxCount > 0 ? sp.MaxCount : 3;
            while (allies.Count >= maxAllies)
            {
                RetireAlly(allies[0]);
                allies.RemoveAt(0);
            }

            game.AmmoArt.Hatch(point);
            bool sculpted = true;
            var ally = game.AmmoArt.Model("PaluAlly", "帕鲁", point, Quaternion.identity, .35f);
            if (!ally)
            {
                sculpted = false;
                ally = CreateFallbackMarker("帕鲁", point + Vector3.up * .45f, .85f, game.white);
            }
            allies.Add(ally);
            coroutineHost.StartCoroutine(RunAllyFire(shot, ally, point, sculpted, sp));
        }

        GameObject CreateFallbackMarker(string label, Vector3 point, float diameter, Material material)
        {
            var obj = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(game.ground.transform, false);
            obj.transform.position = point;
            obj.transform.localScale = Vector3.one * diameter;
            obj.GetComponent<MeshFilter>().sharedMesh = game.WaterDrop.flight;
            obj.GetComponent<MeshRenderer>().sharedMaterial = material;
            return obj;
        }

        void RetireAlly(GameObject ally)
        {
            if (!ally || !ally.activeSelf) return;
            if (game.Playing)
                game.AmmoArt.Play("PaluAlly", ally.transform.position, ally.transform.rotation, .78f, .28f, 1f, 1f, Vector3.up * .17f);
            ally.SetActive(false);
            game.ObjectFactory.ReleaseTransient(ally);
        }

        IEnumerator RunAllyFire(Shot shot, GameObject ally, Vector3 point, bool sculpted, SpecialAmmoRow sp)
        {
            float fireInterval = sp.TickInterval > 0f ? sp.TickInterval : .75f;
            float baseLife = sp.Duration > 0f ? sp.Duration : (shot.Level == 1 ? 6f : shot.Level == 2 ? 10f : 15f);
            float targetRadius = sp.PrimaryRatio > 0f ? sp.PrimaryRatio : .085f;
            float targetSpeed = sp.SecondaryRatio > 0f ? sp.SecondaryRatio : 48f;
            float shotLife = sp.ExtraParam > 0f ? sp.ExtraParam : .65f;

            float age = 0f, next = fireInterval, firedAt = -1f;
            float duration = baseLife * shot.Duration;
            AmmoRow paluAmmo = GameDataCatalog.Current.GetAmmo(Part.Palu, shot.Level);
            float basePaluRadius = paluAmmo.BaseRadius > 0f ? paluAmmo.BaseRadius : .30f;
            float basePaluSpeed = paluAmmo.Speed > 0f ? paluAmmo.Speed : 16f;

            shot.Kind = Part.DewCore;
            shot.Pellets = Mathf.Max(1, shot.SummonPellets);
            shot.Radius *= targetRadius / basePaluRadius;
            shot.Speed *= targetSpeed / basePaluSpeed;
            shot.Range = shot.Speed * shotLife * (1f + shot.RangeBonus);

            while (ally && ally.activeSelf && age < duration && !Finished)
            {
                yield return null;
                if (!ally || !ally.activeSelf || !game.Playing) continue;
                age = Mathf.Min(duration, age + Time.deltaTime);
                if (sculpted)
                {
                    float growth = Mathf.Lerp(.44f, .83f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / .26f)));
                    float recoil = 1f - Mathf.Clamp01((age - firedAt) / .15f);
                    ally.transform.position = point + Vector3.up * (.017f + .017f * Mathf.Sin(age * 7f));
                    ally.transform.localScale = new Vector3(1f + .11f * recoil, 1f - .15f * recoil, 1f + .09f * recoil) * growth;
                }
                while (next <= age + .00001f)
                {
                    next += fireInterval;
                    var origin = point + Vector3.up * .45f;
                    BattleEnemy target = null;
                    float best = shot.Range;

                    using (var scope = PhysicsQueryService.OverlapSphere(origin, best, Enemies))
                    {
                        for (int i = 0; i < scope.Count; i++)
                        {
                            if (!scope.Buffer[i].TryGetComponent<BattleEnemy>(out var enemy) || enemy.Hp <= 0f) continue;
                            float distance = Vector3.Distance(origin, enemy.Aim);
                            if (distance >= best || Physics.Linecast(origin, enemy.Aim, BattleSession.MapMask)) continue;
                            best = distance;
                            target = enemy;
                        }
                    }

                    if (target)
                    {
                        if (sculpted)
                        {
                            var facing = target.Aim - origin;
                            facing.y = 0f;
                            if (facing.sqrMagnitude > .0001f) ally.transform.rotation = Quaternion.LookRotation(facing);
                            var muzzle = ally.transform.TransformPoint(game.AmmoArt.PaluMuzzle);
                            if (!Physics.Linecast(origin, muzzle, BattleSession.MapMask, QueryTriggerInteraction.Ignore) &&
                                !Physics.Linecast(muzzle, target.Aim, BattleSession.MapMask, QueryTriggerInteraction.Ignore))
                                origin = muzzle;
                            firedAt = age;
                        }
                        game.Emit(shot, origin, (target.Aim - origin).normalized, false, false);
                    }
                }
            }
            allies.Remove(ally);
            RetireAlly(ally);
        }
    }
}
