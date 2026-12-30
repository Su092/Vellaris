using System.Collections.Generic;

namespace S.Core.Balance
{
    public interface IGameDataCatalog
    {
        ref readonly PlayerRow Player { get; }
        ref readonly EconomyWorldRow Economy { get; }
        IReadOnlyList<Part> EnabledFrames { get; }
        IReadOnlyList<Part> AvailableParts { get; }
        AdventureRules Adventure { get; }
        IReadOnlyList<string> MapPool { get; }
        IReadOnlyList<TrialRow> Trials { get; }

        bool HasPart(Part part);
        ref readonly PartRow GetPart(Part part);
        string GetPartName(Part part);
        PartTextRow GetPartText(Part part);
        ref readonly WeaponRow GetWeapon(Part nativeCore);
        bool TryGetWeapon(string id, out WeaponRow row);
        ref readonly AmmoRow GetAmmo(Part bullet, int level);
        bool TryGetSpecialAmmo(Part bullet, int level, out SpecialAmmoRow row);
        bool TryGetSpecialAmmoById(string id, out SpecialAmmoRow row);
        ref readonly PartEffectRow GetPartEffect(Part modifier, int level);
        ref readonly StatusRow GetStatus(string id);
        ref readonly StatusRow BurnStatus { get; }
        ref readonly StatusRow PlagueStatus { get; }
        ref readonly StatusRow FreezeStatus { get; }
        ref readonly StatusRow BellSlowStatus { get; }
        ref readonly SpawnRuleRow GetSpawnRule(string mapId);
        ref readonly EnemyRow GetEnemyStats(string modelName, EnemyArchetypeRole role, bool elite, bool asBoss);
        int GetShopPrice(PartRarity rarity);
    }
}
