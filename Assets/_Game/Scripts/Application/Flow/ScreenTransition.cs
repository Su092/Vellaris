namespace S.Battle
{
    public enum ScreenState { Playing, Bag, Upgrade, Pause, Victory, Defeat, Shop, Loading, Contract }

    public readonly struct ScreenTransition
    {
        public readonly ScreenState Next;
        public readonly bool Changed;
        public bool Playing => Next == ScreenState.Playing;
        public bool EnteringResult => Changed && (Next == ScreenState.Victory || Next == ScreenState.Defeat);
        public bool ClearShop => Next != ScreenState.Shop;

        public ScreenTransition(ScreenState current, ScreenState next)
        {
            Next = next;
            Changed = current != next;
        }
    }
}
