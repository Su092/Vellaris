using System;
using System.IO;
using System.Linq;
using S.Core;
using S.Core.Balance;
using UnityEditor;
using UnityEngine;

namespace S.EditorTools.Balance
{
    public static class CoreLibraryCheck
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidDataException(reason);
        }

        static bool Close(float a, float b) => Mathf.Abs(a - b) < .001f;

        static ChainItem Item(Part part, int tier = 1) => new ChainItem(part) { Level = tier };

        static GunRuntime Build(params ChainItem[] slots)
        {
            var rack = new ChainItem[12];
            slots.CopyTo(rack, 0);
            return new GunRuntime(rack);
        }

        static Shot Fire(GunRuntime gun)
        {
            gun.Tick(1f);
            Check(gun.TryFire(out var shot), "Expected a valid shot");
            return shot;
        }

        static void CheckPassives()
        {
            var db = GameDataCatalog.Current;
            GunRuntime Gun(Part frame, Part round = Part.DewCore) =>
                new GunRuntime(new[] { Item(round) }, frame);
            foreach (var frame in db.EnabledFrames)
            {
                var row = db.GetWeapon(frame);
                foreach (var template in new[] { row.SimpleTemplate, row.Template })
                    Check(!row.FormatEffect(template).Contains("{"), "Weapon effect format " + frame);
                Check(row.Magazine >= 45, "Magazine floor " + frame);
                var mushroom = Fire(Gun(frame, Part.MushroomCore));
                Check(db.TryGetSpecialAmmo(Part.MushroomCore, 1, out var spec)
                    && Close(mushroom.SummonAttack(1, spec).Damage, (14f + row.BaseDamage * .4f) * .4f)
                    && Close(mushroom.Damage, row.BaseDamage * .65f), "Summon scaling " + frame);
            }
            var flute = Gun(Part.DewCore);
            for (int i = 0; i < 17; i++)
            {
                Check(flute.TryFire(out _), "Sustained fire");
                flute.Tick(.2f);
            }
            Check(flute.TryFire(out _) && Close(flute.Capture().cooldown, 1f / (5.5f * 1.3f)), "Attack speed cap");
            flute.Tick(5f);
            Check(flute.TryFire(out _) && Close(flute.Capture().cooldown, 1f / 5.5f), "Attack speed reset");
            var jaws = Gun(Part.FocusCore);
            jaws.RecordLuckyHit(false);
            jaws.RecordLuckyHit(false);
            Check(Close(jaws.LuckyBonus, .05f), "Lucky hit cooldown");
            jaws.Tick(.3f);
            jaws.RecordLuckyHit(false);
            Check(Close(jaws.LuckyBonus, .10f), "Lucky hit stack");
            jaws.RecordLuckyHit(true);
            Check(jaws.LuckyBonus == 0f, "Lucky hit reset");
            var seed = Gun(Part.SeedCore);
            Check(Close(seed.ShieldFromDamage(100), 2f) && seed.ShieldFromDamage(10) == 0f, "Shield interval");
            seed.Tick(.3f);
            Check(Close(seed.ShieldFromDamage(25), .5f), "Shield amount");
            Check(Close(Fire(Gun(Part.HornCore)).Life, 2.1f), "Duration independent of core");
            Check(Close(Fire(Gun(Part.LeafFluteFrame)).Area, 1.3f), "Caliber independent of core");
            var fruit = Gun(Part.GrenadeCore, Part.ChargeLaser);
            Check(fruit.TryFire(out _), "Fruit laser");
            for (int i = 0; i < 12; i++) { fruit.Tick(.2f); Check(fruit.PayBeamTick(), "Laser charge"); }
            fruit.EndChannel();
            fruit.Tick(.49f);
            Check(fruit.Ammo == 96, "No automatic recovery during channel");
            fruit.Tick(.01f);
            Check(fruit.Ammo == 111, "Fruit regeneration");
            fruit.Stow();
            fruit.TickReserve(.5f);
            Check(fruit.Ammo == fruit.Capacity, "Stowed fruit recovery");
            var star = Gun(Part.TwinStarLeafFrame);
            var lily = Gun(Part.LilyBellStaffFrame);
            for (int i = 1; i <= 11; i++)
            {
                Fire(star);
                Fire(lily);
                int bonus = i % 5 == 0 ? 1 : 0;
                Check(star.ExtraShots.Count == bonus && star.Ammo == star.Capacity - i * 2, "Twin free attack " + i);
                Check(lily.TakeMeteors() == bonus && lily.TakeMeteors() == 0, "Meteor " + i);
                if (i == 4)
                {
                    var saved = star.Capture();
                    star = Gun(Part.TwinStarLeafFrame);
                    star.Restore(saved);
                }
            }
            Debug.Log("WEAPON PASSIVE RULES PASS");
        }

        [MenuItem("Tools/Validation/Core and Plugin Library")]
        public static void Run()
        {
            var db = GameDataCatalog.Current;
            Check(Parts.Count == 62 && Parts.Available.Count(Parts.IsBullet) == 16 &&
                Parts.Available.Select(p => db.GetPart(p).DesignId).Distinct().Count() == 62, "Catalogue IDs");
            Check(db.EnabledFrames.Count == 12 && db.EnabledFrames.Select(w => db.GetWeapon(w).DefaultAmmo)
                .Distinct().Count() == 12, "Starting cores");
            Check(db.GetWeapon(Part.CrescentStaffFrame).DefaultAmmo == Part.MushroomCore &&
                !db.HasPart(Part.MoonSlash) && Parts.Migrate(Part.MoonSlash) == Part.MushroomCore,
                "Crescent Staff starting core and retired save ID");
            foreach (Part part in Enum.GetValues(typeof(Part)))
            {
                if (Parts.IsFrameOnly(part)) continue;
                Check(db.HasPart(Parts.Migrate(part)), "Missing save migration " + part);
            }
            var damage = new[] { 1.25f, 1.8f, 2.45f };
            var radius = new[] { 3.8f, 4.6f, 5.4f };
            var scale = new[] { .8f, .7f, .55f };
            for (int level = 1; level <= 3; level++)
            {
                Check(db.GetPart(Part.Split).IconKey == "com_icon_P46" &&
                    db.GetPartText(Part.Split).Description(level).Contains(new[] { "50%", "60%", "80%" }[level-1]),
                    "Split display " + level);
                var split = Build(Item(Part.DewCore), Item(Part.Split, level), null, Item(Part.FocusCore), Item(Part.DewCore));
                Check(Fire(split).Effects.SplitCount == 0, "Split affected a left core");
                var hit = Fire(split);
                Check(hit.Kind == Part.FocusCore && hit.Pellets == 1 && hit.Effects.SplitCount == 3 &&
                    Close(hit.Effects.SplitRatio, new[] { .5f, .6f, .8f }[level - 1]) &&
                    Fire(split).Effects.SplitCount == 0, "Split scope or ratio " + level);
                var shot = Fire(Build(Item(Part.Meteor, level)));
                Check(shot.Pellets == 1 && shot.Burst == 1 && Close(shot.Damage, 16f * damage[level - 1]) &&
                    db.TryGetSpecialAmmo(shot.Kind, level, out var sp) && sp.MaxCount == 1 &&
                    Close(sp.EffectRadius, radius[level - 1]) && Close(sp.Duration, .8f) &&
                    Close(sp.PrimaryRatio, 28.35f) && Close(sp.SecondaryRatio, 18f) &&
                    Close(sp.ExtraParam, 45f), "Meteor " + level);
                var leaf = Fire(Build(Item(Part.TwinLeaf, level)));
                Check(Close(leaf.Speed, 18f) && Close(leaf.Life, 51f / 18f) && Close(leaf.Range, 51f),
                    "Twin leaf flight " + level);
                Check(db.TryGetSpecialAmmo(Part.TwinLeaf, level, out var leaves) && leaves.MaxCount == 2 &&
                    Close(leaves.EffectRadius, .216f) && Close(leaves.SecondaryRatio, 1f / .7f) &&
                    Close(leaf.FromBase(leaves.PrimaryRatio), 16f * new[] { .4f, .6f, .9f }[level - 1]), "Leaf pair " + level);
                var twins = Build(Item(Part.TwinCast, level), Item(Part.Meteor), Item(Part.Meteor), Item(Part.HornCore));
                Check(Fire(twins).Kind == Part.Meteor && twins.ExtraShots.Count == 1 &&
                    twins.ExtraShots[0].Kind == Part.Meteor && twins.Capacity - twins.Ammo ==
                    GunRuntime.AmmoCost(10 * scale[level - 1]), "Twin pair fee " + level);
                Check(Fire(twins).Kind == Part.HornCore && twins.ExtraShots.Count == 0, "Paired cursor");
                var impact = Build(Item(Part.DewCore), Item(Part.ImpactRelay, level), Item(Part.Meteor));
                var main = Fire(impact);
                Check(main.Links.Length == 1 && main.Links[0].Right.Kind == Part.Meteor &&
                    main.Links[0].ImpactLimit == 4 && impact.Capacity - impact.Ammo == 3 &&
                    Fire(impact).Kind == Part.DewCore, "Impact relay");
                var kill = Fire(Build(Item(Part.DewCore), Item(Part.KillRelay, level), Item(Part.Gravity)));
                Check(kill.Links[0].BossThreshold == 5 && Close(kill.Links[0].DamageScale,
                    new[] { 1.2f, 1.5f, 1.9f }[level - 1]), "Kill relay");
                foreach (var beam in new[] { Part.FocusCore, Part.ChargeLaser })
                {
                    var bounce = Fire(Build(Item(Part.Bounce, level), Item(beam)));
                    Check(bounce.IsBeam && bounce.Effects.Bounces == level, "Beam bounce " + beam);
                }
                var storage = Build(Item(Part.Volley, level), Item(Part.DewCore));
                Check(!storage.Trigger(true, true, .05f, out _) &&
                    !storage.Trigger(false, true, 3f, out _) && storage.StoredCount == 3 + 3 * level &&
                    storage.Ammo == storage.Capacity, "Storage " + level);
                int count = storage.StoredCount;
                Check(storage.Trigger(false, false, .01f, out var stored) && stored.Prepaid &&
                    storage.ExtraShots.Count == count - 1 && storage.Ammo == storage.Capacity - count * 2 &&
                    stored.Damage > 16f * 1.15f, "Release " + level);
                var reload = Build(Item(Part.Overflow, level), Item(Part.Fireworks, level),
                    Item(Part.QuickReload, level), Item(Part.DewCore));
                Fire(reload);
                reload.StartReload();
                Check(reload.ReloadDuration < 1.5f && reload.TakeFireworks() == 2 * level + 2 &&
                    reload.TakeFireworks() == 0, "Reload effects " + level);
                reload.Tick(2f);
                for (int i = 0; i < level + 2; i++)
                    Check(Fire(reload).Damage > 16f * 1.15f && reload.Ammo == reload.Capacity, "Free opening rounds");
                Fire(reload);
                Check(reload.Ammo == reload.Capacity - 2, "Free round limit");
            }

            for (int level = 1; level <= 3; level++)
            foreach (var kind in new[] { Part.RamCore, Part.PufferCore, Part.MushroomCore })
            {
                var gun = Build(Item(Part.FireRate), Item(Part.Caliber), Item(Part.Duration),
                    Item(Part.Amplifier), Item(Part.Burn), Item(Part.Plague), Item(Part.Freeze),
                    Item(Part.Lightning), Item(Part.Overload), Item(kind, level), Item(Part.ImpactRelay), Item(Part.RamCore));
                var carrier = Fire(gun);
                carrier.StartFlight();
                Check(db.TryGetSpecialAmmo(kind, level, out var cfg) && carrier.Links.Length == 1 &&
                    carrier.SummonCore != null && Close(carrier.SummonRate, 1.2f), "Summon carrier " + kind);
                var attack = carrier.SummonAttack(7, cfg);
                const float summonPower = (14f + 16f * .4f) * 1.2f * 1.5f;
                Check(attack.SummonerId == 7 && attack.SummonCore == null && attack.Links == null &&
                    attack.Progress == null && attack.Effects == carrier.Effects && Close(attack.BaseDamage, 20.4f) &&
                    attack.Burn > 0 && attack.Plague > 0 && attack.Freeze > 0 && attack.Lightning > 0 &&
                    Close(attack.Damage, summonPower * cfg.PrimaryRatio) && Close(attack.FromBase(1f), summonPower),
                    "Summon snapshot " + kind + level);
                if (kind == Part.MushroomCore)
                {
                    ref readonly var horn = ref db.GetAmmo(Part.HornCore, level);
                    Check(attack.Kind == Part.HornCore && Close(attack.Radius, horn.BaseRadius * .3f * 1.3f) &&
                        Close(attack.Life, horn.Lifetime * 1.35f) && Close(attack.Range, horn.DefaultRange * 1.35f),
                        "Mushroom wave scaling " + level);
                }
                else
                {
                    var skill = carrier.SummonAttack(7, cfg, special: true);
                    Check(Close(skill.Damage, summonPower * cfg.SecondaryRatio) && Close(skill.FromBase(1f), summonPower),
                        "Summon skill damage " + kind + level);
                }
            }

            var stackedSplit = Fire(Build(Item(Part.Split, 3), Item(Part.Split), Item(Part.DewCore)));
            Check(stackedSplit.Effects.SplitCount == 3 && Close(stackedSplit.Effects.SplitRatio, .8f) &&
                Close(stackedSplit.Damage, 16f * 1.15f), "Split should keep the highest tier and original damage");
            var echo = Build(Item(Part.DewCore), Item(Part.Echo, 3));
            Check(Fire(echo).Level == 1 && Fire(echo).Level == 3 && echo.CopySource(1) == 0, "Copied tier");
            var gap = Build(Item(Part.DewCore), null, Item(Part.Echo, 2));
            Check(!gap.IsBulletSlot(2) && gap.CopySource(2) == -1, "Mirror crossed gap");
            Check(Close(Fire(Build(Item(Part.Rest), Item(Part.DewCore))).Damage, 16f * 1.15f * 2.25f) &&
                Close(Fire(Build(Item(Part.Rest), null, Item(Part.DewCore))).Damage, 16f * 1.15f), "Rest cap or gap");
            var promoted = Item(Part.DewCore, 2);
            Check(Fire(Build(promoted, Item(Part.Promote))).Level == 3 && promoted.Level == 2 &&
                Close(Fire(Build(Item(Part.DewCore, 3), Item(Part.Promote))).Damage, 16f * 2.25f * 1.3f), "Promote");
            Check(Fire(Build(Item(Part.Pull), null, Item(Part.DewCore))).Effects.PullRadius == 0f &&
                Fire(Build(Item(Part.Pull), Item(Part.DewCore))).Effects.PullRadius > 0f, "Pull adjacency");
            var orbit = Build(Item(Part.Orbit), Item(Part.Homing), Item(Part.DewCore), Item(Part.SeedCore), Item(Part.Lance));
            Check(Fire(orbit).Trajectory == Part.Orbit && Fire(orbit).Trajectory == Part.Orbit &&
                Fire(orbit).Trajectory == default, "Orbit applies to two cores");
            var mixed = Fire(Build(Item(Part.Scatter), Item(Part.Scatter, 3), Item(Part.Pierce), Item(Part.Pierce, 2),
                Item(Part.Burst, 2), Item(Part.DewCore)));
            Check(mixed.Pellets == 3 && mixed.Pierce == 3 && mixed.Burst == 3 &&
                Close(mixed.Damage, 16f * 1.15f * .8f), "Highest and additive stacking");
            var reserve = Build(Item(Part.Refill), Item(Part.SwitchRate), Item(Part.DewCore));
            float power = Fire(reserve).Damage;
            reserve.Stow();
            reserve.TickReserve(1.9f);
            Check(reserve.Ammo < reserve.Capacity, "Early reserve reload");
            reserve.TickReserve(.2f);
            reserve.Draw();
            Check(reserve.Ammo == reserve.Capacity && Fire(reserve).Damage > power, "Reserve or redraw");
            reserve.Tick(4f);
            Check(Close(Fire(reserve).Damage, power), "Redraw buff expired");
            var laser = Build(Item(Part.ChargeLaser));
            Check(laser.SelectMode(AttackMode.Charge), "No charge mode");
            laser.Trigger(true, true, 0f, out _);
            laser.Trigger(false, true, 1.2f, out _);
            Check(laser.Trigger(false, false, 0f, out var beamShot) && beamShot.BeamTicks == 12 &&
                Close(beamShot.Damage, 16f * .6f), "Full charge");
            for (int i = 0; i < beamShot.BeamTicks; ++i) Check(laser.PayBeamTick(), "Beam payment");
            Check(laser.Capacity - laser.Ammo == 24, "Beam fees");
            CheckPassives();
            Debug.Log("CORE LIBRARY PASS");
        }
    }
}
