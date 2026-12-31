using S.AppServices.SpecialAmmoServices;
using S.Core;
using S.Infrastructure.PhysicsQuery;
using UnityEngine;

namespace S.Battle
{
    public sealed partial class BattleSession
    {
        // Called once per actual loss of enemy health, including delayed damage.
        internal void OnWeaponDamage(Part frame, float lost, bool killed, BattleEnemy victim, bool passiveButterfly)
        {
            if (frame == Part.SeedCore)
            {
                float shield = SourceGun(frame)?.ShieldFromDamage(lost) ?? 0f;
                if (shield > 0f)
                {
                    Shields.Add(shield);
                    Hud?.RefreshShield();
                }
            }
            if (!killed || passiveButterfly || (frame != Part.VineHornFrame && frame != Part.ButterflyConchFrame)) return;
            var gun = SourceGun(frame);
            if (gun == null) return;
            ref readonly var weapon = ref Catalog.GetWeapon(frame);
            if (frame == Part.VineHornFrame)
            {
                if (Random.value < weapon.PassiveValue) gun.Recover(weapon.PassiveCount);
                return;
            }

            // This child cannot split or recursively produce further kill butterflies.
            Vector3 point = victim.Aim;
            var target = Combat.Nearest(point, weapon.PassiveRadius, ignore: victim);
            Vector3 axis = target ? (target.Aim - point).normalized : transform.forward;
            if (axis.sqrMagnitude < .001f) axis = transform.forward;
            var child = Fragment(frame, weapon.BaseDamage * weapon.PassiveValue * gun.Effects.DamageScale,
                12f, 2f * gun.Effects.Duration, gun.Effects.Area);
            child.Kind = Part.Butterfly;
            child.Trajectory = Part.Homing;
            child.PassiveButterfly = true;
            child.Range = weapon.PassiveRadius;
            BattleProjectile.Launch(this, point, axis, child, true, initialTarget: target);
        }

        void CallPassiveMeteor()
        {
            const Part frame = Part.LilyBellStaffFrame;
            ref readonly var weapon = ref Catalog.GetWeapon(frame);
            ref readonly var ammo = ref Catalog.GetAmmo(Part.Meteor, 1);
            Vector3 origin = PlayerAimPosition;
            using var nearby = PhysicsQueryService.OverlapSphere(origin, ammo.DefaultRange, TargetMask);
            BattleEnemy selected = null;
            int count = 0;
            for (int i = 0; i < nearby.Count; ++i)
            {
                if (!nearby.Buffer[i].TryGetComponent<BattleEnemy>(out var enemy) || enemy.IsDead || enemy.Hp <= 0f) continue;
                if (Random.Range(0, ++count) == 0) selected = enemy;
            }
            if (!selected || !Catalog.TryGetSpecialAmmo(Part.Meteor, 1, out var spec)) return;
            var meteor = Fragment(frame, weapon.BaseDamage * weapon.PassiveValue * Gun.Effects.DamageScale,
                0f, spec.Duration, Gun.Effects.Area);
            meteor.Kind = Part.Meteor;
            meteor.VisualVariant = AmmoArt.NextVariant(Part.Meteor);
            meteor.Radius = ammo.BaseRadius * meteor.Area;
            StartCoroutine(DropMeteor(meteor, spec, selected.Aim, Vector3.down, false, weapon.PassiveRadius));
        }

        Transform companionPivot;
        BattleHeldWeapon companion;
        ChannelLaserService companionLaser;

        void HideCompanion()
        {
            companionLaser?.CancelChannel();
            if (companionPivot) companionPivot.gameObject.SetActive(false);
        }

        void TickCompanion(float dt)
        {
            const Part frame = Part.JellyfishFrame;
            var gun = SourceGun(frame);
            if (gun == null || gun == Gun || Safe)
            {
                if (companionPivot && companionPivot.gameObject.activeSelf) HideCompanion();
                return;
            }
            if (!companion)
            {
                var prefab = System.Array.Find(menus.WeaponChoices, w => w && w.Frame == frame);
                if (!prefab) return;
                companionPivot = new GameObject("Jellyfish Companion").transform;
                companionPivot.SetParent(transform, false);
                companion = Instantiate(prefab, companionPivot, false);
                companion.SetView(true, null);
                companionLaser = new ChannelLaserService(this, this);
            }
            if (!companionPivot.gameObject.activeSelf) companionPivot.gameObject.SetActive(true);
            companion.Tick(gun, dt, false);
            Vector3 eye = PlayerAimPosition;
            Vector3 at = eye - transform.right * .82f + Vector3.up * (.12f + .065f * Mathf.Sin(Time.time * 3f));
            if (Physics.Linecast(eye, at, MapMask, QueryTriggerInteraction.Ignore)) at = eye;
            companionPivot.position = at;
            float range = Mathf.Min(gun.ReadyRange, Catalog.GetWeapon(frame).PassiveRadius);
            if (range <= 0f) return;
            var target = Combat.Nearest(at, range);
            if (!target) { companionPivot.rotation = transform.rotation; return; }
            Vector3 point = target.Aim;
            var direction = point - at;
            if (direction.sqrMagnitude < .0001f) return;
            companionPivot.rotation = Quaternion.LookRotation(direction);
            Vector3 origin = companion.MuzzlePosition;
            if (Physics.Linecast(at, origin, MapMask, QueryTriggerInteraction.Ignore) ||
                Physics.Linecast(origin, point, MapMask, QueryTriggerInteraction.Ignore)) return;
            if (!gun.TryFire(out var shot)) return;
            companion.Fire(false, true);
            bool paying = gun.Channeling;
            Fire(shot);
            foreach (var extra in gun.ExtraShots) Fire(extra);

            void Fire(Shot current)
            {
                current.FixedAim = true;
                var axis = (point - origin).normalized;
                if (current.Kind == Part.ChargeLaser)
                {
                    companionLaser.BeginLaser(current, origin, axis, false, paying ? gun : null, false);
                    paying = false;
                }
                else Emit(current, current.Kind == Part.Meteor ? point : origin, axis, false, false);
            }
        }
    }
}
