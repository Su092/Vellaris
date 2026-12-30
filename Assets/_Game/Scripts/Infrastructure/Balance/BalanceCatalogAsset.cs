using S.Core.Balance;
using UnityEngine;

namespace S.Infrastructure.Balance
{
    public sealed class BalanceCatalogAsset : ScriptableObject
    {
        public string playerTsv;
        public string weaponsTsv;
        public string ammoTsv;
        public string specialAmmoTsv;
        public string partsTsv;
        public string partEffectsTsv;
        public string partsTextTsv;
        public string statusesTsv;
        public string enemiesTsv;
        public string spawnRulesTsv;
        public string economyAndWorldTsv;
        public string trialsTsv;
        public string adventureStagesTsv, threatPhasesTsv;

        public TsvBundle Bundle => new TsvBundle(
            playerTsv, weaponsTsv, ammoTsv, specialAmmoTsv,
            partsTsv, partEffectsTsv, partsTextTsv, statusesTsv,
            enemiesTsv, spawnRulesTsv, economyAndWorldTsv, trialsTsv, adventureStagesTsv, threatPhasesTsv);

        public BalanceDatabase BuildDatabase(bool validate = true) =>
            BalanceDatabase.FromBundle(Bundle, validate);

#if UNITY_EDITOR
        public void SetValidatedSource(in TsvBundle source)
        {
            playerTsv = source.Player;
            weaponsTsv = source.Weapons;
            ammoTsv = source.Ammo;
            specialAmmoTsv = source.SpecialAmmo;
            partsTsv = source.Parts;
            partEffectsTsv = source.PartEffects;
            partsTextTsv = source.PartsText;
            statusesTsv = source.Statuses;
            enemiesTsv = source.Enemies;
            spawnRulesTsv = source.SpawnRules;
            economyAndWorldTsv = source.EconomyAndWorld;
            trialsTsv = source.Trials;
            adventureStagesTsv = source.AdventureStages;
            threatPhasesTsv = source.ThreatPhases;
        }
#endif
    }
}
