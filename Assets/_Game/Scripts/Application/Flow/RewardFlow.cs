using System;
using S.Core;

namespace S.Battle
{
    public enum RewardSource { Level, EliteChest }

    public sealed class RewardFlow
    {
        readonly RunState run;
        readonly Func<int, bool> fits;
        readonly int maxQuota;
        bool resolved;
        public Part[] Offers { get; private set; }
        public RewardSource Source { get; private set; }
        public bool[] Selected { get; private set; } = Array.Empty<bool>();
        public int Picks { get; private set; }
        public int SelectedParts => Picks - (Selected[Offers.Length] ? 1 : 0);
        public int Quota => run.FreeBagSlots >= maxQuota || fits(1) ? maxQuota : 1;

        public RewardFlow(RunState run, Func<int, bool> fits, int maxQuota)
        {
            this.run = run;
            this.fits = fits;
            this.maxQuota = maxQuota;
        }

        public void Begin(RewardSource source, Part[] preferred)
        {
            Source = source;
            resolved = false;
            Offers = source == RewardSource.EliteChest ? run.RollChest(preferred) : run.Roll();
            Picks = 0;
            if (source != RewardSource.EliteChest) return;
            if (Selected.Length != Offers.Length + 1) Selected = new bool[Offers.Length + 1];
            else Array.Clear(Selected, 0, Selected.Length);
        }

        public bool CanSelect(int index)
        {
            if (resolved || Source != RewardSource.EliteChest || Offers == null || (uint)index >= Selected.Length) return false;
            if (Selected[index]) return true;
            if (Picks >= Quota) return false;
            bool extra = index == Offers.Length;
            int parts = SelectedParts + (extra ? 0 : 1);
            return parts <= run.FreeBagSlots && (!(extra || Selected[Offers.Length]) || fits(parts));
        }

        // True means the session can advance. A chest toggle keeps the same screen open.
        public bool Choose(int index)
        {
            if (resolved || Offers == null) return false;
            if (index < 0)
            {
                if (Source == RewardSource.Level) run.SkipReward();
                resolved = true;
                return true;
            }
            if (Source == RewardSource.Level)
            {
                resolved = index < Offers.Length && run.TakeReward(Offers[index]);
                return resolved;
            }
            if (CanSelect(index))
            {
                Selected[index] = !Selected[index];
                Picks += Selected[index] ? 1 : -1;
            }
            return false;
        }

        public void CommitParts()
        {
            if (resolved || Offers == null || Source != RewardSource.EliteChest) return;
            resolved = true;
            for (int i = 0; i < Offers.Length; i++)
                if (Selected[i]) run.StoreReward(Offers[i]);
        }

        public bool Finish()
        {
            Offers = null;
            return run.Pending > 0;
        }
    }
}
