using S.AppServices;
using S.Battle.UI;
using S.Core.Progression;
using UnityEngine;

namespace S.Battle
{
    public sealed partial class BattleSession
    {
        bool bellReady;
        GameObject contractView;
        internal ExchangeContract[] ContractOffers { get; private set; }
        internal ExchangeContract Contract { get; private set; }
        internal bool CanHeal => !Restricted(ContractKind.Fasting);
        bool Restricted(ContractKind kind) => Contract?.Restricts(kind) == true;
        bool Carries(MagicItem item) => context?.Setup.Carries(item) == true;

        static bool ContractsEnabled => false;

        void BeginMapBonuses()
        {
            bellReady = Carries(MagicItem.Bell);
            if (!ContractsEnabled) return;
            ContractOffers = ExchangeContract.Roll(context.Route.Seed, Stage);
            if (ContractOffers == null) return;
            Show(ScreenState.Contract);
            contractView = ExchangeView.Open(this);
        }

        internal void SelectContract(int index)
        {
            if (Screen != ScreenState.Contract || ContractOffers == null ||
                index < -1 || index >= ContractOffers.Length) return;
            Contract = index < 0 ? null : ContractOffers[index];
            ContractOffers = null;
            contractView.SetActive(false);
            Destroy(contractView);
            Show(ScreenState.Playing);
        }

        void OnProgressKill(bool elite, bool boss)
        {
            var setup = context.Setup;
            var before = setup.Unlocked;
            if (!testBattle && !IsChallenge && setup.RecordKill(Kills, elite, boss))
            {
                PreparationStore.Save(setup);
                foreach (var item in Preparation.Items)
                    if (setup.Has(item) && (before & item) == 0)
                        Hud.NotifyProgress("battle.unlock", item);
            }
            if (Carries(MagicItem.Sprout) && Kills % 20 == 0) Heal(.08f);
            if (Contract?.OnKill(elite || boss) == true) CompleteContract();
        }

        void CompleteContract()
        {
            Run.AwardWater(Contract.Water);
            Heal(1f);
            Hud.NotifyProgress("battle.contractDone", water: Contract.Water);
        }
    }
}
