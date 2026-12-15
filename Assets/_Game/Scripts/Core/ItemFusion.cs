using S.Core.Balance;

namespace S.Core
{
    public static class ItemFusion
    {
        public static int MaxLevel => GameDataCatalog.Current.Economy.MaxPartLevel;
        public static bool CanMerge(ChainItem a, ChainItem b) =>
            a != null && b != null && a != b && !a.InheritedKind.HasValue && !b.InheritedKind.HasValue &&
            a.Kind == b.Kind && a.Level == b.Level && a.Level < MaxLevel;
    }
}
