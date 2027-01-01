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
            gun.Tick(1.1f);
            Check(gun.TryFire(out var shot), "Expected a valid shot");
            return shot;
        }

        // Stationary target, no kills. Assume all projectiles land, one bubble contact
        // plus its explosion, and surviving summons. This is an ideal damage comparison.
        static float MeasureDamage(Part frame, ChainItem[] rack, int tier)
        {
            const int fps = 60, seconds = 180;
            const float dt = 1f / fps;
            var db = GameDataCatalog.Current;
            var row = db.GetWeapon(frame);
            var gun = new GunRuntime(rack, frame);
            db.TryGetSpecialAmmo(row.DefaultAmmo, tier, out var sp);
            var random = new System.Random(731);
            int marks = 0, summons = 0, ticks = 0;
            float damage = 0f, pulse = 0f, pulseDamage = 0f;
            for (int step = 0; step < seconds * fps; step++)
            {
                gun.Tick(dt);
                Shot shot;
                if (row.DefaultAmmo == Part.ChargeLaser)
                {
                    if (gun.Channeling)
                    {
                        pulse += dt;
                        if (pulse + .00001f < sp.TickInterval) continue;
                        pulse -= sp.TickInterval;
                        if (gun.PayBeamTick()) damage += pulseDamage;
                        if (--ticks == 0) gun.EndChannel();
                        continue;
                    }
                    if (!gun.Trigger(!gun.Charging, gun.LaserChargeProgress < .9999f, dt, out shot)) continue;
                    pulseDamage = shot.Damage * (1 + (shot.Pellets - 1) * shot.SidePelletScale) * shot.Burst;
                    pulse = 0f;
                    ticks = shot.BeamTicks;
                    continue;
                }
                if (!gun.TryFire(out shot)) continue;
                // Count each impact for marks and summon caps. Treat delayed bursts as one volley.
                int launches = shot.Pellets * shot.Burst * (1 + gun.ExtraShots.Count);
                for (int i = 0; i < launches; i++)
                {
                    var pellet = shot.ForPellet(i % shot.Pellets);
                    float hit = pellet.Damage;
                    switch (shot.Kind)
                    {
                        case Part.FocusCore:
                            if (++marks % sp.MaxCount == 0) hit += pellet.FromBase(sp.PrimaryRatio);
                            bool lucky = random.NextDouble() < gun.LuckyBonus;
                            gun.RecordLuckyHit(lucky);
                            if (lucky) hit *= 2f;
                            break;
                        case Part.SeedCore: hit *= sp.MaxCount; break;
                        case Part.Bubble: hit += pellet.FromBase(sp.PrimaryRatio); break;
                        case Part.TwinLeaf: hit = hit * sp.MaxCount + pellet.FromBase(sp.PrimaryRatio); break;
                        case Part.Butterfly: hit += sp.MaxCount * pellet.FromBase(sp.PrimaryRatio); break;
                        case Part.MushroomCore:
                            // Each surviving summon attacks from its first full interval onward.
                            if (summons < sp.MaxCount + row.PassiveCount)
                            {
                                float remaining = seconds - step * dt;
                                damage += (int)(remaining * shot.SummonRate / sp.TickInterval) * pellet.SummonAttack(++summons, sp).Damage;
                            }
                            break;
                    }
                    damage += hit;
                }
                damage += gun.TakeMeteors() * row.BaseDamage * row.PassiveValue * gun.Effects.DamageScale;
            }
            return damage / seconds;
        }

        static void CheckStartingDamage()
        {
            const float target = 90f;
            var db = GameDataCatalog.Current;
            foreach (var frame in db.EnabledFrames)
            {
                var row = db.GetWeapon(frame);
                float interval = 1f / row.FireRate;
                Check(interval >= .25f && interval <= 1.1f, "Base interval " + frame);
                float dps = MeasureDamage(frame, new[] { Item(row.DefaultAmmo) }, 1);
                Debug.Log($"{frame} {row.Slots} slots, base interval {interval:F3}s, starting DPS {dps:F1}");
                float floor = frame == Part.JellyfishFrame ? target * .60f : target * .75f;
                // The fruit now waits a full second after channeling before the first 15 rounds.
                if (frame == Part.GrenadeCore)
                    Check(Math.Abs(dps - 63.9f) < .2f, "Fruit recharge DPS " + dps);
                else Check(dps >= floor && dps <= target * 1.25f, "Starting DPS " + frame);
            }
        }

        // A capacity change can cross an ammo rounding threshold and delay auto-reload.
        // Compare sustained output without kill refunds, allowing for the final partial volley.
        static void CheckSustainedUpgrades()
        {
            var db = GameDataCatalog.Current;
            var modifiers = new[] { Part.Burst, Part.Scatter, Part.Overload, Part.ShortMag,
                Part.Amplifier, Part.FireRate, Part.QuickReload, Part.Magazine };
            foreach (var frame in db.EnabledFrames)
            {
                var core = Item(db.GetWeapon(frame).DefaultAmmo);
                float baseline = MeasureDamage(frame, new[] { core }, 1);
                foreach (var modifier in modifiers)
                {
                    float previous = baseline;
                    for (int level = 1; level <= 3; level++)
                    {
                        float current = MeasureDamage(frame, new[] { Item(modifier, level), core }, 1);
                        Check(current >= previous * .99f,
                            $"{frame} {modifier} L{level} sustained DPS fell from {previous:F2} to {current:F2}");
                        previous = current;
                    }
                }
            }
            Debug.Log("SUSTAINED UPGRADES PASS");
        }

        static void CheckFullRacks()
        {
            var db = GameDataCatalog.Current;
            foreach (var variant in new[] { Part.Amplifier, Part.Burst, Part.Scatter, Part.Overload, Part.ShortMag })
            {
                var results = new float[db.EnabledFrames.Count];
                for (int i = 0; i < results.Length; i++)
                {
                    var frame = db.EnabledFrames[i];
                    var row = db.GetWeapon(frame);
                    // Same tier-three pool, spending extra slots in order. Charge laser
                    // pulses have fixed timing, so use beam damage instead of fire rate.
                    var mods = new[] {
                        row.DefaultAmmo == Part.ChargeLaser ? Part.Conductor : Part.FireRate,
                        Part.Magazine, Part.QuickReload, Part.Overload, Part.ShortMag, variant,
                        Part.Throttle, Part.Caliber, Part.Amplifier, Part.FireRate
                    };
                    var rack = new ChainItem[row.Slots];
                    for (int j = 0; j < rack.Length - 2; j++) rack[j] = Item(mods[j], 3);
                    rack[rack.Length - 2] = Item(row.DefaultAmmo, 3);
                    rack[rack.Length - 1] = Item(Part.Promote, 3);
                    results[i] = MeasureDamage(frame, rack, 3);
                    Debug.Log($"{variant} {frame} full DPS {results[i]:F1}");
                }
                float mean = results.Average();
                for (int i = 0; i < results.Length; i++)
                    Check(Math.Abs(results[i] - mean) <= mean * .30f,
                        $"{variant} {db.EnabledFrames[i]} DPS {results[i]:F1}, mean {mean:F1}");
            }
        }

        static void CheckStacking()
        {
            float plain = Fire(Build(Item(Part.DewCore))).Damage;
            var weights = new[] { 1f, .7f, .45f, .3f, .3f };
            GunRuntime Copies(Part kind) => Build(weights.Select(_ => Item(kind, 3)).Append(Item(Part.DewCore)).ToArray());
            float Product(float delta) => weights.Aggregate(1f, (value, w) => value * (1f + delta * w));
            var overload = Copies(Part.Overload);
            Check(Close(Fire(overload).Damage, plain * Product(.7f)) &&
                overload.Capacity - overload.Ammo == GunRuntime.AmmoCost(2 * Product(.4f)), "Repeated overdrive");
            var shortMag = Copies(Part.ShortMag);
            Check(Close(Fire(shortMag).Damage, plain * Product(.55f)) &&
                Close(shortMag.Effects.CapacityScale, Product(-.5f)) &&
                Close(shortMag.Effects.ReloadSpeed, 1f + .6f * weights.Sum()), "Repeated short magazines");
            var encore = Fire(Copies(Part.Encore)).Effects.Encores;
            Check(encore.Count == weights.Length && weights.Select((w, i) => Close(encore[i], .45f * w)).All(x => x),
                "Independent encore probabilities");
            var mixed = Build(Item(Part.Overload), Item(Part.Echo, 3), Item(Part.DewCore));
            Check(Close(Fire(mixed).Damage, plain * 1.7f * (1f + .35f * .7f)), "Strongest copy first");
            var fused = new ChainItem(Item(Part.DewCore), Item(Part.Overload, 3));
            Check(Close(Fire(Build(Item(Part.Overload, 3), fused)).Damage, plain * 1.7f * (1f + .35f * .7f)),
                "Inherited power participates in ranking");
            var separate = Build(Item(Part.Overload), Item(Part.DewCore), Item(Part.Overload), Item(Part.DewCore));
            Check(Close(Fire(separate).Damage, plain * 1.35f) && Close(Fire(separate).Damage, plain * 1.35f),
                "Separate cores do not share penalties");
            var lightning = Fire(Build(Item(Part.Lightning), Item(Part.Lightning, 3), Item(Part.DewCore)));
            Check(lightning.Effects.LightningHops == 3 && Close(lightning.Lightning, 1.1f), "Lightning stacking");

            var chain = Build(Item(Part.Scatter), Item(Part.Burst), Item(Part.DewCore),
                Item(Part.ImpactRelay), Item(Part.DewCore), Item(Part.KillRelay), Item(Part.DewCore));
            var first = Fire(chain);
            var link = first.Links.Single();
            Shot child = default;
            for (int i = 0; i < 4; i++)
            {
                var copy = first.ForPellet(i % 3);
                copy.StartFlight();
                Check(link.Available(copy), "Early impact exhaustion");
                child = link.Emit(copy);
                var next = child.Links.Single();
                Check(next.Available(child), "Early kill exhaustion");
                next.Emit(child);
            }
            Check(!link.Available(first) && !child.Links.Single().Available(child) &&
                link.Available(Fire(chain)), "Shared relay counts must reset on the next attack");
        }

        static void CheckRackLimits()
        {
            var db = GameDataCatalog.Current;
            foreach (var frame in db.EnabledFrames)
            {
                int slots = GunStats.For(frame).Slots;
                var run = new RunState(1, 4);
                var rack = new ChainItem[12];
                rack[slots - 1] = Item(Part.DewCore);
                run.EquipRack(rack, frame);
                var gun = new GunRuntime(rack, frame);
                Check(run.ActiveSlots == slots && gun.TryFire(out _) && gun.LastFiredSlot == slots - 1,
                    "Last usable slot " + frame);
                if (slots == rack.Length) continue;
                Check(!run.Move(slots - 1, slots), "Locked slot " + frame);
                rack[slots] = Item(Part.DewCore);
                gun.Refresh();
                Check(!gun.IsBulletSlot(slots), "Inactive core " + frame);
            }

            // A legacy full rack with its only core at the end must still fire.
            var legacy = Enumerable.Range(0, 12).Select(_ => Item(Part.FireRate)).ToArray();
            legacy[11] = Item(Part.SeedCore, 3);
            var full = new RunState(1, 1);
            full.StoreReward(Part.Burn);
            Check(full.TransferRack(legacy, Part.SeedCore) == null, "Full bag blocks normal transfer");
            var restored = full.RestoreRack(legacy, Part.SeedCore);
            full.EquipRack(restored, Part.SeedCore);
            Check(new GunRuntime(restored, Part.SeedCore).TryFire(out var shot) && shot.Level == 3 &&
                full.Discard(restored.Length) && full.Bag[0]?.Kind == Part.FireRate &&
                legacy.All(item => restored.Concat(full.Bag).Count(x => x == item) == 1), "Legacy rack overflow");
        }

        static void CheckShieldDecay()
        {
            var pool = new ShieldPool();
            pool.Add(12);
            pool.Tick(2);
            pool.Add(8);
            pool.Tick(3);
            Check(Close(pool.Total, 20), "Shield must hold for five seconds");
            pool.Tick(.5f);
            Check(Close(pool.Total, 14), "A later grant refreshed an earlier shield");
            Check(pool.Absorb(2) == 0, "Damage bypassed a fading shield");
            var saved = pool.Capture();
            pool.Tick(.25f);
            Check(Close(pool.Total, 10), "Partial absorption changed the wrong timer");
            pool.Tick(.25f);
            Check(Close(pool.Total, 8), "First shield must expire at six seconds");
            pool.Tick(1.5f);
            Check(Close(pool.Total, 4), "Second shield did not fade independently");
            pool.Tick(.5f);
            Check(pool.Total == 0, "Second shield did not expire");

            pool.Restore(saved);
            Check(Close(pool.Total, 12), "Saved shield was mutated");
            Check(Close(pool.Absorb(7), 0) && Close(pool.Total, 5), "Damage across two grants");
            pool.Tick(2);
            Check(Close(pool.Total, 2.5f) && Close(pool.Absorb(4), 1.5f) && pool.Total == 0, "Shield overflow");
            pool.Restore(null, 9);
            pool.Tick(6.5f);
            Check(pool.Total == 0, "Legacy shield or long frame");
            Debug.Log("SHIELD DECAY PASS");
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
                flute.Tick(.3f);
            }
            Check(flute.TryFire(out _) && Close(flute.Capture().cooldown, 1f / (db.GetWeapon(Part.DewCore).FireRate * 1.3f)), "Attack speed cap");
            flute.Trigger(false, false, 0f, out _);
            flute.Tick(.29f);
            Check(Close(flute.Capture().firingTime, 3f), "Early fire rate decay");
            flute.Tick(.01f);
            Check(Close(flute.Capture().firingTime, 2.5f), "One fire rate stack per 300 ms");
            flute.Tick(5f);
            Check(flute.TryFire(out _) && Close(flute.Capture().cooldown, 1f / db.GetWeapon(Part.DewCore).FireRate), "Attack speed reset");
            var jelly = Gun(Part.JellyfishFrame);
            jelly.Stow();
            Check(jelly.TryFire(out _), "Companion fire");
            float interval = jelly.Capture().cooldown;
            jelly.TickReserve(interval);
            Check(Close(jelly.Capture().cooldown, interval * .2f), "Companion fire rate");
            jelly.StartReload();
            jelly.TickReserve(jelly.ReloadDuration);
            Check(Close(jelly.ReloadLeft, jelly.ReloadDuration * .2f), "Companion reload");
            jelly.Draw();
            jelly.Tick(jelly.ReloadLeft);
            Check(jelly.Ammo == jelly.Capacity, "Main hand speed restored");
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
            Check(Close(seed.ShieldFromDamage(100), 5f) && seed.ShieldFromDamage(10) == 0f, "Shield interval");
            seed.Tick(.3f);
            Check(Close(seed.ShieldFromDamage(25), 1.25f), "Shield amount");
            Check(Close(Fire(Gun(Part.HornCore)).Life, 2.1f), "Duration independent of core");
            Check(Close(Fire(Gun(Part.LeafFluteFrame)).Area, 1.3f), "Caliber independent of core");
            var fruit = Gun(Part.GrenadeCore, Part.ChargeLaser);
            Check(fruit.TryFire(out _), "Fruit laser");
            for (int i = 0; i < 12; i++) { fruit.Tick(.2f); Check(fruit.PayBeamTick(), "Laser charge"); }
            fruit.EndChannel();
            fruit.Tick(.99f);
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
                Check(star.ExtraShots.Count == (i % 8 == 0 ? 1 : 0) && star.Ammo == star.Capacity - i * 2, "Twin free attack " + i);
                if (i == 8)
                    Check(Close(star.ExtraShots[0].ReplayDelay, star.Capture().cooldown * .5f), "Free shot delay");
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
            Check(Parts.Count == 61 && Parts.Available.Count(Parts.IsBullet) == 16 &&
                Parts.Available.Select(p => db.GetPart(p).DesignId).Distinct().Count() == 61, "Catalogue IDs");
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
            float baseDamage = db.GetWeapon(Part.DewCore).BaseDamage;
            var damage = new[] { 1.25f, 1.8f, 2.45f };
            var radius = new[] { 3.8f, 4.6f, 5.4f };
            var scale = new[] { .9f, .78f, .65f };
            for (int level = 1; level <= 3; level++)
            {
                Check(db.GetPart(Part.Split).IconKey == "com_icon_P46" &&
                    db.GetPartText(Part.Split).Description(level).Contains(new[] { "25%", "35%", "50%" }[level-1]),
                    "Split display " + level);
                var combo = Build(Item(Part.Scatter, level), Item(Part.Burst, level), Item(Part.Overload, level), Item(Part.DewCore));
                var volley = Fire(combo);
                float direct = (volley.Damage + 2 * volley.ForPellet(1).Damage) * volley.Burst;
                float factor = new[] { 2.5272f, 4.3848f, 7.14f }[level - 1];
                Check(Close(direct, baseDamage * 1.15f * factor) &&
                    combo.Capacity - combo.Ammo == new[] { 5, 6, 6 }[level - 1], "Volley damage and cost " + level);
                var split = Build(Item(Part.DewCore), Item(Part.Split, level), null, Item(Part.FocusCore), Item(Part.DewCore));
                Check(Fire(split).Effects.SplitCount == 0, "Split affected a left core");
                var hit = Fire(split);
                Check(hit.Kind == Part.FocusCore && hit.Pellets == 1 && hit.Effects.SplitCount == 3 &&
                    Close(hit.Effects.SplitRatio, new[] { .25f, .35f, .5f }[level - 1]) &&
                    Fire(split).Effects.SplitCount == 0, "Split scope or ratio " + level);
                var shot = Fire(Build(Item(Part.Meteor, level)));
                Check(shot.Pellets == 1 && shot.Burst == 1 && Close(shot.Damage, baseDamage * damage[level - 1]) &&
                    db.TryGetSpecialAmmo(shot.Kind, level, out var sp) && sp.MaxCount == 1 &&
                    Close(sp.EffectRadius, radius[level - 1]) && Close(sp.TickInterval, .6f) && Close(sp.Duration, .9f) &&
                    Close(sp.PrimaryRatio, 28.35f) && Close(sp.SecondaryRatio, 18f) &&
                    Close(sp.ExtraParam, 45f), "Meteor " + level);
                var leaf = Fire(Build(Item(Part.TwinLeaf, level)));
                Check(Close(leaf.Speed, 18f) && Close(leaf.Life, 51f / 18f) && Close(leaf.Range, 51f),
                    "Twin leaf flight " + level);
                Check(db.TryGetSpecialAmmo(Part.TwinLeaf, level, out var leaves) && leaves.MaxCount == 2 &&
                    Close(leaves.EffectRadius, .216f) && Close(leaves.SecondaryRatio, 1f / .7f) &&
                    Close(leaf.FromBase(leaves.PrimaryRatio), baseDamage * new[] { .4f, .6f, .9f }[level - 1]), "Leaf pair " + level);
                var twins = Build(Item(Part.TwinCast, level), Item(Part.Meteor), Item(Part.Meteor), Item(Part.HornCore));
                Check(Fire(twins).Kind == Part.Meteor && twins.ExtraShots.Count == 1 &&
                    twins.ExtraShots[0].Kind == Part.Meteor && twins.Capacity - twins.Ammo ==
                    GunRuntime.AmmoCost(10 * scale[level - 1]), "Twin pair fee " + level);
                Check(Fire(twins).Kind == Part.HornCore && twins.ExtraShots.Count == 0, "Paired cursor");
                var impact = Build(Item(Part.DewCore), Item(Part.ImpactRelay, level), Item(Part.Meteor));
                var main = Fire(impact);
                Check(main.Links.Length == 1 && main.Links[0].Right.Kind == Part.Meteor &&
                    main.Links[0].ImpactLimit == 4 && Close(main.Links[0].DamageScale, 1f) && impact.Capacity - impact.Ammo == 3 &&
                    Fire(impact).Kind == Part.DewCore, "Impact relay");
                var cost = Build(Item(Part.Meteor), Item(Part.ImpactRelay, level), Item(Part.DewCore));
                Fire(cost);
                Check(cost.Capacity - cost.Ammo == new[] { 8, 7, 7 }[level - 1], "Relay percent cost");
                Check(Close(Fire(Build(Item(Part.Pull, level), Item(Part.DewCore))).Effects.PullRadius, 1.8f), "Pull radius");
                Check(Close(Fire(Build(Item(Part.Orbit, level), Item(Part.DewCore))).Life,
                    2f * db.GetAmmo(Part.DewCore, 1).Lifetime), "Orbit duration");
                Check(db.TryGetSpecialAmmo(Part.Butterfly, level, out var butterfly) && Close(butterfly.Duration, 3.5f), "Butterfly lifetime");
                var kill = Fire(Build(Item(Part.DewCore), Item(Part.KillRelay, level), Item(Part.Gravity)));
                Check(kill.Links[0].BossThreshold == 4 && Close(kill.Links[0].DamageScale,
                    new[] { 1.35f, 1.7f, 2.1f }[level - 1]), "Kill relay");
                foreach (var beam in new[] { Part.FocusCore, Part.ChargeLaser })
                {
                    var bounce = Fire(Build(Item(Part.Bounce, level), Item(beam)));
                    Check(bounce.IsBeam && bounce.Effects.Bounces == level, "Beam bounce " + beam);
                }
                var storage = Build(Item(Part.Volley, level), Item(Part.DewCore));
                Check(!storage.Trigger(true, true, .05f, out _) &&
                    !storage.Trigger(false, true, 5f, out _) && storage.StoredCount == 3 + 3 * level &&
                    storage.Ammo == storage.Capacity, "Storage " + level);
                int count = storage.StoredCount;
                Check(storage.Trigger(false, false, .01f, out var stored) && stored.Prepaid &&
                    storage.ExtraShots.Count == count - 1 && storage.Ammo == storage.Capacity - count * 2 &&
                    stored.Damage > baseDamage * 1.15f, "Release " + level);
                var reload = Build(Item(Part.Overflow, level), Item(Part.Fireworks, level),
                    Item(Part.QuickReload, level), Item(Part.DewCore));
                Fire(reload);
                reload.StartReload();
                Check(reload.Effects.FireworkSpeed == 18f && reload.Effects.FireworkRadius == 55f &&
                    reload.Effects.FireworkLife == 15f, "Firework tracking " + level);
                Check(reload.ReloadDuration < 1.5f && reload.TakeFireworks() == 2 * level + 2 &&
                    reload.TakeFireworks() == 0, "Reload effects " + level);
                reload.Tick(2f);
                for (int i = 0; i < level + 2; i++)
                    Check(Fire(reload).Damage > baseDamage * 1.15f && reload.Ammo == reload.Capacity, "Free opening rounds");
                Fire(reload);
                Check(reload.Ammo == reload.Capacity - 2, "Free round limit");
            }

            for (int level = 1; level <= 3; level++)
            foreach (var kind in new[] { Part.RamCore, Part.PufferCore, Part.MushroomCore })
            {
                var gun = new GunRuntime(new[] { Item(Part.FireRate), Item(Part.Caliber), Item(Part.Duration),
                    Item(Part.Amplifier), Item(Part.Burn), Item(Part.Plague), Item(Part.Freeze),
                    Item(Part.Lightning), Item(Part.Overload), Item(kind, level), Item(Part.ImpactRelay), Item(Part.RamCore) },
                    Part.CrescentStaffFrame);
                var carrier = Fire(gun);
                carrier.StartFlight();
                Check(db.TryGetSpecialAmmo(kind, level, out var cfg) && carrier.Links.Length == 1 &&
                    carrier.SummonCore != null && Close(carrier.SummonRate, 1.15f), "Summon carrier " + kind);
                var single = Fire(Build(Item(kind, level)));
                var orbitCarrier = Fire(Build(Item(Part.Orbit, level), Item(kind, level)));
                var orbitAttack = orbitCarrier.SummonAttack(7, cfg);
                Check(Close(orbitCarrier.SummonOrbitSpeed, db.GetPartEffect(Part.Orbit, level).Value * .25f) &&
                    orbitCarrier.Trajectory == default && Close(orbitCarrier.Life, single.Life) &&
                    orbitAttack.Trajectory == default && orbitAttack.OrbitSpeed == 0f && orbitAttack.SummonOrbitSpeed == 0f,
                    "Orbit belongs only to the summon " + kind + level);
                var volley = Fire(Build(Item(Part.Scatter, level), Item(Part.Burst, level), Item(kind, level)));
                Check(volley.ForPellet(1).Damage < single.Damage &&
                    Close(volley.ForPellet(1).SummonAttack(1, cfg).Damage, single.SummonAttack(1, cfg).Damage) &&
                    Close(volley.SummonAttack(1, cfg).Damage, single.SummonAttack(1, cfg).Damage),
                    "Volley penalties must only affect the carrier " + kind + level);
                var attack = carrier.SummonAttack(7, cfg);
                float summonBase = 14f + db.GetWeapon(Part.CrescentStaffFrame).BaseDamage * .4f;
                float summonPower = summonBase * 1.15f * 1.35f;
                Check(attack.SummonerId == 7 && attack.SummonCore == null && attack.Links == null &&
                    attack.Progress == null && attack.Effects == carrier.Effects && Close(attack.BaseDamage, summonBase) &&
                    attack.Burn > 0 && attack.Plague > 0 && attack.Freeze > 0 && attack.Lightning > 0 &&
                    Close(attack.Damage, summonPower * cfg.PrimaryRatio) && Close(attack.FromBase(1f), summonPower),
                    "Summon snapshot " + kind + level);
                if (kind == Part.MushroomCore)
                {
                    var homing = Fire(Build(Item(Part.Orbit), Item(Part.Homing), Item(kind, level)));
                    Check(homing.SummonOrbitSpeed > 0f && homing.SummonAttack(7, cfg).Trajectory == Part.Homing,
                        "Orbit suppressed mushroom homing " + level);
                    ref readonly var horn = ref db.GetAmmo(Part.HornCore, level);
                    Check(attack.Kind == Part.HornCore && Close(attack.Radius, horn.BaseRadius * .3f * 1.25f) &&
                        Close(attack.Life, horn.Lifetime * 1.3f) && Close(attack.Range, horn.DefaultRange * 1.3f),
                        "Mushroom wave scaling " + level);
                }
                else
                {
                    var skill = carrier.SummonAttack(7, cfg, special: true);
                    Check(Close(skill.Damage, summonPower * cfg.SecondaryRatio) && Close(skill.FromBase(1f), summonPower),
                        "Summon skill damage " + kind + level);
                }
            }

            foreach (var core in Parts.Available.Where(Parts.IsBullet))
            {
                var parent = Fire(Build(Item(Part.Trail), Item(Part.ReturnShot), Item(Part.Pierce),
                    Item(Part.Split, 2), Item(core, 2), Item(Part.ImpactRelay), Item(Part.DewCore)));
                parent.StartFlight();
                var child = parent.ForSplit(10f, null);
                child.StartFlight();
                Check(parent.CanSplit && !child.CanSplit && !child.Fragment && child.Kind == core &&
                    child.Level == 2 && Close(child.Damage, 3.5f) && child.Pierce == parent.Pierce &&
                    child.Effects == parent.Effects && child.Links == parent.Links && child.RelayUses == parent.RelayUses &&
                    child.Progress != null && child.Progress != parent.Progress &&
                    child.TrailKey != null && child.TrailKey != parent.TrailKey, "Split inheritance " + core);
            }
            var stackedSplit = Fire(Build(Item(Part.Split, 3), Item(Part.Split), Item(Part.DewCore)));
            Check(stackedSplit.Effects.SplitCount == 3 && Close(stackedSplit.Effects.SplitRatio, .5f) &&
                Close(stackedSplit.Damage, baseDamage * 1.15f), "Split should keep the highest tier and original damage");
            var echo = Build(Item(Part.DewCore), Item(Part.Echo, 3));
            Check(Fire(echo).Level == 1 && Fire(echo).Level == 3 && echo.CopySource(1) == 0, "Copied tier");
            var gap = Build(Item(Part.DewCore), null, Item(Part.Echo, 2));
            Check(!gap.IsBulletSlot(2) && gap.CopySource(2) == -1, "Mirror crossed gap");
            Check(Close(Fire(Build(Item(Part.Rest), Item(Part.DewCore))).Damage, baseDamage * 1.15f * 1.6f) &&
                Close(Fire(Build(Item(Part.Rest), null, Item(Part.DewCore))).Damage, baseDamage * 1.15f), "Rest cap or gap");
            var promoted = Item(Part.DewCore, 2);
            Check(Fire(Build(promoted, Item(Part.Promote))).Level == 3 && promoted.Level == 2 &&
                Close(Fire(Build(Item(Part.DewCore, 3), Item(Part.Promote))).Damage, baseDamage * 2.25f * 1.25f), "Promote");
            Check(Fire(Build(Item(Part.Pull), null, Item(Part.DewCore))).Effects.PullRadius == 0f &&
                Fire(Build(Item(Part.Pull), Item(Part.DewCore))).Effects.PullRadius > 0f, "Pull adjacency");
            var orbit = Build(Item(Part.Orbit), Item(Part.Homing), Item(Part.DewCore), Item(Part.SeedCore), Item(Part.Lance));
            Check(Fire(orbit).Trajectory == Part.Orbit && Fire(orbit).Trajectory == Part.Orbit &&
                Fire(orbit).Trajectory == default, "Orbit applies to two cores");
            var mixed = Fire(Build(Item(Part.Scatter), Item(Part.Scatter, 3), Item(Part.Pierce), Item(Part.Pierce, 2),
                Item(Part.Burst, 2), Item(Part.DewCore)));
            Check(mixed.Pellets == 3 && mixed.Pierce == 3 && mixed.Burst == 3 &&
                Close(mixed.Damage, baseDamage * 1.15f * 1.3f * .56f), "Highest and additive stacking");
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
            laser.Trigger(true, true, 0f, out _);
            laser.Trigger(false, true, 1.2f, out _);
            Check(laser.Trigger(false, false, 0f, out var beamShot) && beamShot.BeamTicks == 12 &&
                Close(beamShot.Damage, baseDamage * .56f), "Full charge");
            for (int i = 0; i < beamShot.BeamTicks; ++i) Check(laser.PayBeamTick(), "Beam payment");
            Check(laser.Capacity - laser.Ammo == 24, "Beam fees");
            CheckShieldDecay();
            CheckPassives();
            CheckStacking();
            CheckRackLimits();
            CheckStartingDamage();
            CheckSustainedUpgrades();
            CheckFullRacks();
            Debug.Log("CORE LIBRARY PASS");
        }
    }
}
