using System.Collections.Generic;

namespace QoLInc
{
    // These are the game's bill keys, not localized captions. "Digital store cut"
    // is paid to other stores and isn't an expense of operating this one.
    internal class StoreStatement
    {
        public readonly double Commissions;
        public readonly double Exclusives;
        public double Net { get { return Commissions + Exclusives; } }

        public StoreStatement(Dictionary<Company.TransactionCategory, Dictionary<string, float>> bills)
        {
            Commissions = Amount(bills, Company.TransactionCategory.Distribution, "Digital store");
            Exclusives = Amount(bills, Company.TransactionCategory.Deals, "ExclusivityDeal");
        }

        private static double Amount(Dictionary<Company.TransactionCategory, Dictionary<string, float>> bills,
            Company.TransactionCategory category, string key)
        {
            Dictionary<string, float> entries;
            float amount;
            return bills != null && bills.TryGetValue(category, out entries) && entries.TryGetValue(key, out amount)
                ? amount : 0;
        }
    }

    internal class StoreAccounts
    {
        private DistributionPlatform store;
        private int lastDay = -1;
        private double previousNet;
        private double? dailyNet;

        // OnDayPassed fires after sales but before the monthly bill swap. The
        // first completed day of each month always has a known zero baseline.
        public void CloseDay(GameSettings game)
        {
            int today = SDateTime.Now().ToInt() / 1440;
            DistributionPlatform current = game.MyCompany.Distribution;
            dailyNet = null;
            if (current == null)
            {
                store = null;
                return;
            }
            double net = new StoreStatement(game.BillsNext).Net;
            if ((today - 1) % GameSettings.DaysPerMonth == 0)
                dailyNet = net;
            else if (current == store && today == lastDay + 1)
                dailyNet = net - previousNet;
            store = current;
            previousNet = net;
            lastDay = today;
        }

        public double? PastDay(GameSettings game)
        {
            DistributionPlatform current = game.MyCompany.Distribution;
            if (current == null) return null;
            int today = SDateTime.Now().ToInt() / 1440;
            if (current.Founded.ToInt() / 1440 >= today) return null;
            if (lastDay == today && current != store) return null;
            if (GameSettings.DaysPerMonth == 1) return new StoreStatement(game.BillsCurrent).Net;
            return lastDay == today ? dailyNet : null;
        }
    }
}
