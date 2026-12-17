using System;
using S.Core;

namespace S.Battle
{
    public enum RewardSource { Level, EliteChest, MapBoss }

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
        public int SelectedParts => Source == RewardSource.MapBoss ? Picks : Picks - (Selected[Offers.Length] ? 1 : 0);
        public int Quota => Source == RewardSource.MapBoss ? 2 : run.FreeBagSlots >= maxQuota || fits(1) ? maxQuota : 1;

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
            Offers = source switch
            {
                RewardSource.MapBoss => run.Roll(5),
                RewardSource.EliteChest => run.RollChest(preferred),
                _ => run.Roll()
            };
            Picks = 0;
            if (source == RewardSource.Level) return;
            int length = Offers.Length + (source == RewardSource.EliteChest ? 1 : 0);
            if (Selected.Length != length) Selected = new bool[length];
            else Array.Clear(Selected, 0, Selected.Length);
        }

        public void Restore(RewardSource source, Part[] offers, bool[] selected)
        {
            Source = source;
            Offers = offers;
            Selected = selected;
            Picks = source == RewardSource.Level ? 0 : Array.FindAll(selected, x => x).Length;
            resolved = false;
        }

        public bool CanSelect(int index)
        {
            if (resolved || Source == RewardSource.Level || Offers == null || (uint)index >= Selected.Length) return false;
            if (Selected[index]) return true;
            if (Picks >= Quota) return false;
            if (Source == RewardSource.MapBoss) return true;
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
                if (Source == RewardSource.MapBoss) return false;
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

        public bool CommitBoss(BagReplacement[] replace)
        {
            if (Source != RewardSource.MapBoss || resolved || Offers == null || Picks != 2) return false;
            int first = Array.IndexOf(Selected, true);
            int second = Array.LastIndexOf(Selected, true);
            return resolved = first >= 0 && first != second && run.StoreBossPair(Offers[first], Offers[second], replace);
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
