using System;
using System.Collections.Generic;

namespace QoLInc
{
    // A rival can appear under more than one release. Keep both identities
    // when filtering, sorting or refreshing the market behind the selection.
    internal class ReleaseRow
    {
        public readonly SoftwareProduct Owner;
        public readonly SoftwareProduct Product;
        public readonly double Share;
        public readonly bool Expanded;
        public readonly bool CanExpand;

        public ReleaseRow(SoftwareProduct owner, SoftwareProduct product, double share,
            bool expanded, bool canExpand)
        {
            Owner = owner;
            Product = product;
            Share = share;
            Expanded = expanded;
            CanExpand = canExpand;
        }

        public bool Rival { get { return Owner != Product; } }

        public bool SameTarget(ReleaseRow other)
        {
            return other != null && Owner == other.Owner && Product == other.Product;
        }
    }

    internal class Portfolio
    {
        private class Market
        {
            public long Users;
            public readonly List<SoftwareProduct> Rivals = new List<SoftwareProduct>();
            public List<SoftwareProduct> Visible;
        }

        private readonly Dictionary<SoftwareCategory, Market> markets = new Dictionary<SoftwareCategory, Market>();
        private readonly List<SoftwareProduct> releases = new List<SoftwareProduct>();
        private readonly HashSet<SoftwareProduct> expanded = new HashSet<SoftwareProduct>();
        public readonly List<ReleaseRow> Rows = new List<ReleaseRow>();
        public ReleaseRow Selected;
        public int Count;
        public bool AllRivals;
        public string Query = "";
        public Comparison<SoftwareProduct> Order = ByUsers;

        public static bool Owned(SoftwareProduct product, Company player)
        {
            return product != null && product.DevCompany == player && !product.PlayerArchived &&
                !product.IsMock && !product.Archived && !product.InHouse;
        }

        public void Refresh(IEnumerable<SoftwareProduct> products, Company player)
        {
            markets.Clear();
            releases.Clear();
            foreach (SoftwareProduct product in products)
            {
                if (product == null || product.IsMock || product.Archived || product.InHouse ||
                    product.DevCompany == null || product.Category == null)
                    continue;
                Market market;
                if (!markets.TryGetValue(product.Category, out market))
                {
                    market = new Market();
                    markets.Add(product.Category, market);
                }
                // Hiding a release in My Releases doesn't remove its users from the market.
                market.Users += product.Userbase;
                if (product.DevCompany != player)
                    market.Rivals.Add(product);
                else if (Owned(product, player))
                    releases.Add(product);
            }
            expanded.IntersectWith(releases);
            Rebuild();
        }

        public double Share(SoftwareProduct product)
        {
            long total = markets[product.Category].Users;
            return total > 0 ? (double)product.Userbase / total : 0;
        }

        private static int ByUsers(SoftwareProduct left, SoftwareProduct right)
        {
            int users = right.Userbase.CompareTo(left.Userbase);
            return users != 0 ? users : left.ID.CompareTo(right.ID);
        }

        private int Compare(SoftwareProduct left, SoftwareProduct right)
        {
            int result = Order(left, right);
            return result == 0 ? left.ID.CompareTo(right.ID) : result;
        }

        private bool Matches(string name)
        {
            return name != null && name.IndexOf(Query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public void Rebuild()
        {
            Rows.Clear();
            Count = 0;
            releases.Sort(Compare);
            HashSet<Market> sorted = new HashSet<Market>();
            ReleaseRow previous = Selected;
            Selected = null;
            foreach (SoftwareProduct owner in releases)
            {
                Market market = markets[owner.Category];
                bool filterRivals = Query.Length > 0 && !Matches(owner.Name) && !Matches(owner.Category.GetPrettyName());
                bool show = filterRivals || expanded.Contains(owner);
                int first = Rows.Count;
                ReleaseRow parent = new ReleaseRow(owner, owner, Share(owner), show,
                    !filterRivals && market.Rivals.Count > 0);
                Rows.Add(parent);
                if (show)
                {
                    if (sorted.Add(market))
                    {
                        // Rank before applying the table sort. A rival search
                        // always sees the full market, even outside the top three.
                        market.Rivals.Sort(ByUsers);
                        int limit = AllRivals || Query.Length > 0 ? market.Rivals.Count : Math.Min(3, market.Rivals.Count);
                        market.Visible = market.Rivals.GetRange(0, limit);
                        market.Visible.Sort(Compare);
                    }
                    foreach (SoftwareProduct rival in market.Visible)
                        if (!filterRivals || Matches(rival.Name) || Matches(rival.DevCompany.Name))
                            Rows.Add(new ReleaseRow(owner, rival, Share(rival), false, false));
                }
                if (filterRivals && Rows.Count == first + 1)
                {
                    Rows.RemoveAt(first);
                    continue;
                }
                Count++;
                if (previous != null && previous.Owner == owner)
                {
                    Selected = parent;
                    for (int i = first + 1; i < Rows.Count; i++)
                        if (Rows[i].SameTarget(previous))
                            Selected = Rows[i];
                }
            }
            if (Selected == null && Rows.Count > 0)
                Selected = Rows[0];
        }

        public bool AllExpanded()
        {
            return releases.Count > 0 && expanded.Count == releases.Count;
        }

        public void ToggleAll()
        {
            if (AllExpanded())
                expanded.Clear();
            else
                expanded.UnionWith(releases);
            Rebuild();
        }

        public void Toggle(SoftwareProduct owner)
        {
            if (!expanded.Remove(owner))
                expanded.Add(owner);
            Rebuild();
        }

        // The game records unit sales, not historical user counts. Align the
        // two channels at the latest sample and leave missing months empty.
        public static void Sales(SoftwareProduct product, long[] samples)
        {
            List<int> digital = product.GetUnitSales(true);
            List<int> physical = product.GetUnitSales(false);
            for (int i = 0; i < samples.Length; i++)
            {
                int offset = samples.Length - i;
                samples[i] = digital.Count >= offset ? digital[digital.Count - offset] : 0;
                if (physical.Count >= offset)
                    samples[i] += physical[physical.Count - offset];
            }
        }
    }
}
