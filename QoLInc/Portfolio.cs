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
        public readonly DistributionPlatform Platform;
        public readonly double Share;
        public readonly bool Expanded;
        public readonly bool CanExpand;

        public ReleaseRow(SoftwareProduct owner, SoftwareProduct product, DistributionPlatform platform, double share,
            bool expanded, bool canExpand)
        {
            Owner = owner;
            Product = product;
            Platform = platform;
            Share = share;
            Expanded = expanded;
            CanExpand = canExpand;
        }

        public bool Rival { get { return Owner != Product; } }

        public bool CanManage(Company player)
        {
            if (Rival) return false;
            if (Platform == null) return Portfolio.Owned(Product, player);
            return player.Distribution == Platform && Platform.Owner == player && Platform.Software == Product;
        }

        public bool SameTarget(ReleaseRow other)
        {
            return other != null && Owner == other.Owner && Product == other.Product && Platform == other.Platform;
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
        private readonly Dictionary<SoftwareProduct, DistributionPlatform> platforms =
            new Dictionary<SoftwareProduct, DistributionPlatform>();
        private Market stores;
        private DistributionPlatform playerStore;
        private double? storeNet;
        private uint population;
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

        public void Refresh(IEnumerable<SoftwareProduct> products, Company player, IEnumerable<DistributionPlatform> distribution,
            uint population, double? storeNet)
        {
            playerStore = player.Distribution;
            this.population = population;
            this.storeNet = storeNet;
            markets.Clear();
            releases.Clear();
            platforms.Clear();
            // Stores have their own registry, including the player's store before opening.
            stores = new Market();
            foreach (DistributionPlatform platform in distribution)
            {
                if (platform == null || platform.Software == null || platform.Owner == null ||
                    platforms.ContainsKey(platform.Software))
                    continue;
                platforms.Add(platform.Software, platform);
                if (platform.Owner != player)
                    stores.Rivals.Add(platform.Software);
                else if (platform == player.Distribution)
                    releases.Add(platform.Software);
            }
            foreach (SoftwareProduct product in products)
            {
                if (product == null || product.IsMock || product.Archived || product.InHouse ||
                    product.DevCompany == null || product.Category == null || platforms.ContainsKey(product))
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
            DistributionPlatform platform;
            if (platforms.TryGetValue(product, out platform))
                return platform.MarketShare;
            long total = markets[product.Category].Users;
            return total > 0 ? (double)product.Userbase / total : 0;
        }

        public double? ReviewOrReach(SoftwareProduct product)
        {
            DistributionPlatform platform;
            if (platforms.TryGetValue(product, out platform))
                return population == 0 ? (double?)null : Math.Min(1, (double)platform.ActualUsers / population);
            return product.PositiveReviews != 0 || product.NegativeReviews != 0 ? product.ReviewScore : (double?)null;
        }

        public double? PastDay(SoftwareProduct product)
        {
            DistributionPlatform platform;
            if (platforms.TryGetValue(product, out platform))
                return platform == playerStore ? storeNet : null;
            return product.GetLastDayIncome(false);
        }

        public bool IsPlatform(SoftwareProduct product)
        {
            return platforms.ContainsKey(product);
        }

        private ReleaseRow Row(SoftwareProduct owner, SoftwareProduct product, bool show, bool canExpand)
        {
            DistributionPlatform platform;
            platforms.TryGetValue(product, out platform);
            return new ReleaseRow(owner, product, platform, Share(product), show, canExpand);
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
                Market market = IsPlatform(owner) ? stores : markets[owner.Category];
                bool filterRivals = Query.Length > 0 && !Matches(owner.Name) &&
                    !Matches(market == stores ? "Digital distribution" : owner.Category.GetPrettyName());
                bool show = filterRivals || expanded.Contains(owner);
                int first = Rows.Count;
                ReleaseRow parent = Row(owner, owner, show,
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
                        if (!filterRivals || Matches(rival.Name) ||
                            Matches((market == stores ? platforms[rival].Owner : rival.DevCompany).Name))
                            Rows.Add(Row(owner, rival, false, false));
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

        public static uint Units(SoftwareProduct product)
        {
            return product.SubscriptionBased ? product.SubscriptionSum : product.UnitSum;
        }

        public static long DigitalUnits(SoftwareProduct product)
        {
            return Math.Max(0L, (long)Units(product) - product.GetTotalPhysicalSales());
        }

        // For subscriptions, the game records all new sales in the online series
        // and subscriber counts in the other series. Don't count those as sales.
        public static void Sales(SoftwareProduct product, long[] samples)
        {
            List<int> digital = product.GetUnitSales(true);
            List<int> physical = product.GetUnitSales(false);
            for (int i = 0; i < samples.Length; i++)
            {
                int offset = samples.Length - i;
                samples[i] = digital.Count >= offset ? digital[digital.Count - offset] : 0;
                if (!product.SubscriptionBased && physical.Count >= offset)
                    samples[i] += physical[physical.Count - offset];
            }
        }
    }
}
