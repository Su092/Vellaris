using System;
using System.Linq;
using S.Core;
using S.Core.Progression;
using UnityEngine;

public static class PreparationCheck
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public static void Run()
    {
        var setup = new Preparation();
        Check(!setup.TryToggle(MagicItem.Purse) && !setup.TryToggle(MagicItem.Bell), "Minimum and lock");
        Check(setup.RecordKill(1, true, false) && setup.RecordKill(60, false, true), "Unlock events");
        Check(setup.TryToggle(MagicItem.Sprout) && !setup.TryToggle(MagicItem.Prism) &&
            setup.TryToggle(MagicItem.Purse) && setup.TryToggle(MagicItem.Bell), "Two magic slots");
        var restored = new Preparation(setup.Unlocked, setup.Equipped);
        Check(restored.Equipped == setup.Equipped && restored.Unlocked == setup.Unlocked, "Restore magic slots");

        foreach (var p in Parts.Available.Where(Parts.IsBullet)) setup.TryBlock(p, true);
        Check(Parts.Available.Count(p => Parts.IsBullet(p) && !setup.IsBlocked(p)) == 1, "Last bullet");
        foreach (var p in Parts.Available) setup.TryBlock(p, true);
        Check(Parts.Count - setup.BlockedCount == Preparation.MinimumPool, "Minimum reward pool");
        var run = new RunState(4, setup: setup);
        var rejected = Parts.Available.Where(setup.IsBlocked).ToArray();
        Check(!run.StoreReward(rejected[0]) && !run.StoreBossPair(rejected[0], rejected[1], Array.Empty<BagReplacement>()),
            "Blocked grants");
        Check(!setup.IsBlocked(run.Equipment[0].Kind) && !run.Allows(Part.DewCore), "Starting bullet");
        foreach (var trial in TrialLoadout.All)
        {
            trial.Equip(run);
            Check(run.Equipment.Take(run.ActiveSlots).Any(p => p != null && Parts.IsBullet(p.Kind)) &&
                run.Equipment.All(p => p == null || run.Allows(p.Kind)), "Trial fallback");
        }
        var shop = new RunState.ShopStock(run);
        run.AwardWater(10000);
        for (int i = 0; i < 100; i++)
        {
            var boss = run.Roll(5);
            Check(boss.Distinct().Count() == 5 && boss.All(run.Allows) && run.RollChest(rejected).All(run.Allows) &&
                run.Roll(3, rejected).All(run.Allows), "Filtered rolls");
            Check(shop.Refresh() && Enumerable.Range(0, shop.Count).All(j => run.Allows(shop.Item(j))), "Filtered shop");
        }
        setup.TryBlock(rejected[0], false);
        Check(!run.Allows(rejected[0]) && new RunState(4, setup: setup).Allows(rejected[0]), "Run snapshot");

        run = new RunState(1);
        int bag = run.Equipment.Length;
        run.StoreReward(Part.Amplifier);
        Check(!run.TryFuse(0, bag), "No charge");
        run.GrantFusion();
        Check(!run.TryFuse(bag, 0) && !run.TryFuse(0, 0) && !run.TryFuse(-1, bag) &&
            run.FusionCharges == 1 && run.At(0) != null && run.At(bag) != null, "Atomic rejection");
        Check(run.TryFuse(0, bag) && run.FusionCharges == 0 && run.At(bag) == null &&
            run.At(0).InheritedKind == Part.Amplifier, "Fusion commit");
        var gun = new GunRuntime(run.Equipment);
        var db = S.Core.Balance.GameDataCatalog.Current;
        float baseHit = GunStats.For(Part.DewCore).Damage * db.GetAmmo(Part.DewCore, 1).DamageMultiplier;
        float halfBonus = db.GetPartEffect(Part.Amplifier, 1).Bonus * .5f;
        Check(gun.TryFire(out var shot) && Mathf.Approximately(shot.Damage, baseHit * (1f + halfBonus)),
            "Half inherited stat");
        foreach (var donor in Parts.Available)
        {
            var trial = new RunState(2);
            trial.GrantFusion();
            Check(trial.StoreReward(donor) && trial.TryFuse(0, bag), "Fusion " + donor);
            Check(new GunRuntime(trial.Equipment).TryFire(out var hit) && hit.Damage > 0, "Compile " + donor);
        }

        int encounters = 0;
        for (int seed = 0; seed < 1000; seed++)
        {
            Check(ExchangeContract.Roll(seed, 1) == null, "First map");
            var choices = ExchangeContract.Roll(seed, 2);
            if (choices == null) continue;
            encounters++;
            Check(choices.Select(c => c.Kind).Distinct().Count() == 3 &&
                choices.Select(c => c.Kind).SequenceEqual(ExchangeContract.Roll(seed, 2).Select(c => c.Kind)), "Stable choices");
            foreach (var c in choices)
            {
                Check(c.Restricts(c.Kind), "Initial restriction");
                if (c.Kind == ContractKind.Fasting)
                    Check(!c.OnKill(true) && !c.Tick(74) && c.Tick(1), "Survival");
                else
                {
                    if (c.Kind == ContractKind.Pursuit) Check(!c.OnKill(false), "Elite target");
                    for (int i = 1; i < c.Target; i++) Check(!c.OnKill(false), "Early payout");
                    Check(c.OnKill(true), "Kill payout");
                }
                Check(!c.Restricts(c.Kind) && !c.OnKill(true) && !c.Tick(100), "Single payout");
            }
        }
        Check(encounters > 350 && encounters < 450, "Encounter frequency");
        Debug.Log("PREPARATION AND CONTRACTS PASS");
    }
}
