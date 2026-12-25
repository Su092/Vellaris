using S.Battle.UI;
using UnityEngine;

namespace S.Battle
{
    public sealed class BattleMenus : MonoBehaviour
    {
        BattleSession game;
        [SerializeField] Font textFont;
        [SerializeField] Font headingFont;
        [SerializeField] Font localizedFont;
        [SerializeField] BattleItemChoiceView itemChoice;
        [SerializeField] BattlePauseView pausePrefab;
        [SerializeField] RectTransform settlementPrefab;
        BattlePauseView pause;
        [SerializeField] ExchangeView exchangePrefab;
        [SerializeField] EliteChestView chestPrefab;
        internal ExchangeView ExchangePrefab => exchangePrefab;
        EliteChestView chest, bossReward;
        [SerializeField] UpgradeStationView stationPrefab;
        UpgradeStationView station;
        [SerializeField] ShopView shopPrefab;
        [SerializeField] PartDetailView shopDetail;
        ShopView shop;

        internal IPartVisualProvider PartVisuals => itemChoice;
        internal Font TextFont => textFont;
        internal Font HeadingFont => headingFont;
        internal Font LocalizedFont => localizedFont;
        internal BattleHeldWeapon[] WeaponChoices => stationPrefab.weaponChoices;

        internal void SetShopOpen(bool open)
        {
            if (!open)
            {
                if (shop) shop.gameObject.SetActive(false);
                return;
            }
            if (!shop)
            {
                shop = Instantiate(shopPrefab, transform, false);
                shop.Bind(game, itemChoice);
            }
            shop.Open();
        }

        internal void SetStationOpen(bool open)
        {
            if (open)
            {
                if (!station) station = Instantiate(stationPrefab, transform, false);
                station.Open(game, itemChoice, game.GetComponent<BattlePlayerView>().WeaponPrefab);
            }
            else if (station)
            {
                station.gameObject.SetActive(false);
            }
        }

        internal void OpenSettlement()
        {
            var settlement = Instantiate(settlementPrefab, transform, false).GetComponent<BattleSettlementView>();
            settlement.Open(game, WeaponChoices, itemChoice, shopDetail);
        }

        internal void OpenPause()
        {
            if (!pause) pause = Instantiate(pausePrefab, transform, false);
            pause.Open(game, itemChoice);
        }

        internal void HidePause()
        {
            if (pause) pause.gameObject.SetActive(false);
        }

        internal void PauseEscape() => pause.Escape();

        bool ShouldShowItemChoice => game && !game.Playing && game.Screen == ScreenState.Upgrade
            && game.Offers != null && itemChoice != null;

        public void Bind(BattleSession session)
        {
            game = session;
            SyncItemChoice();
        }

        void OnEnable() => SyncItemChoice();

        void OnDisable()
        {
            if (chest) chest.gameObject.SetActive(false);
            if (bossReward) bossReward.gameObject.SetActive(false);
            if (itemChoice) itemChoice.Hide();
        }

        void LateUpdate() => SyncItemChoice();

        internal void ToggleIconStyle()
        {
            PartVisualLibrary.ToggleIconStyle();
            itemChoice.RefreshIcons(transform);
            if (station) station.ShowIconStyle();
        }

        void SyncItemChoice()
        {
            if (!itemChoice) return;
            if (ShouldShowItemChoice && game.Reward == RewardSource.MapBoss)
            {
                itemChoice.Hide();
                if (chest) chest.gameObject.SetActive(false);
                if (!bossReward)
                {
                    bossReward = chestPrefab.Create(transform, localizedFont, itemChoice);
                    bossReward.name = "Boss reward";
                }
                bossReward.Show(game, WeaponChoices);
                return;
            }
            if (bossReward) bossReward.gameObject.SetActive(false);
            if (ShouldShowItemChoice && game.Reward == RewardSource.EliteChest)
            {
                itemChoice.Hide();
                if (!chest) chest = chestPrefab.Create(transform, localizedFont, itemChoice);
                chest.Show(game, WeaponChoices);
                return;
            }
            if (chest) chest.gameObject.SetActive(false);
            if (ShouldShowItemChoice)
                itemChoice.Show(game.Offers, game.Run.FreeBagSlots > 0, game.Choose);
            else
                itemChoice.Hide();
        }
    }
}
