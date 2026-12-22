using System;
using System.Collections.Generic;

namespace QoLInc
{
    // Beta 1 has lead designers, but no CEO object. Read the actual employee
    // each meeting: poaching and succession can change a company's policy.
    internal class Executive
    {
        public readonly SimulatedCompany Company;
        public readonly string Identity;
        public readonly string Style;
        public readonly int Memory;
        public readonly int Margin;
        public readonly double Spending;
        public readonly bool Scout;
        public readonly bool Stubborn;
        public readonly double Reserve;

        public Executive(SimulatedCompany company)
        {
            Company = company;
            Employee lead = company.LeadDesigner;
            Identity = lead.Name + ":" + lead.BirthDate.ToInt();
            HashSet<string> traits = new HashSet<string>(lead.PersonalityTraits ?? new string[0],
                StringComparer.OrdinalIgnoreCase);
            bool aggressive = traits.Contains("Mean") || traits.Contains("Cocky") || traits.Contains("Short-tempered");
            bool cautious = traits.Contains("Pessimistic") || traits.Contains("Misanthropist");
            bool outgoing = traits.Contains("Generous") || traits.Contains("Extrovert") || traits.Contains("Optimistic");
            Scout = lead.Creativity >= .8f || traits.Contains("Naive") || traits.Contains("Goofy");
            Stubborn = traits.Contains("Stubborn");
            Memory = Stubborn ? 6 : aggressive ? 4 : 2;
            Reserve = cautious && !aggressive ? 40000000 : 20000000;
            if (aggressive)
            {
                Style = "Aggressive";
                Margin = -3;
                Spending = .06;
            }
            else if (cautious)
            {
                Style = "Cautious";
                Margin = 2;
                Spending = .01;
            }
            else if (outgoing)
            {
                Style = "Expansionist";
                Margin = -2;
                Spending = .04;
            }
            else
            {
                Style = "Pragmatic";
                Margin = 0;
                Spending = .025;
            }
        }

        // A cash-poor holder sells to replenish reserves. Otherwise only trim
        // stakes outside its strategy, and respect a stubborn lead's refusal.
        public bool WillSell(SimulatedCompany issuer)
        {
            if (Company.Money < Reserve) return true;
            if (Stubborn) return false;
            return Scout ? issuer.LeadDesigner.Creativity < .6f : issuer.Fans < 1000000;
        }

        // Reduce the appetite for a price war when the company lacks cash.
        public int DesiredCut(DistributionPlatform rival)
        {
            int standard = (int)Math.Round(DistributionPlatform.AcceptableCut(Company.Distribution.MarketShare) * 100);
            if (Company.Money < Reserve) return Math.Max(12, standard);
            int target = standard + Margin;
            if (rival != null)
            {
                int challenge = (int)Math.Round(rival.GetCut() * 100) + Margin;
                target = Margin > 0 ? Math.Max(standard, challenge) : Math.Min(target, challenge);
            }
            return Math.Max(5, Math.Min(30, target));
        }
    }

    // Trade existing minority positions only. NewStock.Seller is the issuer;
    // NewStock.Buyer is the current holder who will receive the cash.
    internal class Investment
    {
        public readonly SimulatedCompany Buyer;
        public readonly SimulatedCompany Issuer;
        public readonly SimulatedCompany Holder;
        public readonly uint Shares;
        public readonly double Cost;
        public readonly double Score;
        private readonly NewStock stock;

        private Investment(Executive buyer, SimulatedCompany issuer, SimulatedCompany holder,
            NewStock stock, uint shares, double cost)
        {
            Buyer = buyer.Company;
            Issuer = issuer;
            Holder = holder;
            this.stock = stock;
            Shares = shares;
            Cost = cost;
            // Talent scouts back creative leads. Others seek an existing audience.
            double appeal = buyer.Scout ? issuer.LeadDesigner.Creativity : issuer.Fans / (issuer.Fans + 1000000.0);
            Score = appeal + buyer.Company.BusinessSavy * .2 + buyer.Spending * 3 + cost / 100000000;
        }

        public bool Execute(SDateTime now)
        {
            return Issuer.TradeStock(Buyer, Shares, now, null, stock);
        }

        private static bool Better(Investment a, Investment b)
        {
            if (b == null || a.Score != b.Score) return b == null || a.Score > b.Score;
            if (a.Buyer.ID != b.Buyer.ID) return a.Buyer.ID < b.Buyer.ID;
            if (a.Issuer.ID != b.Issuer.ID) return a.Issuer.ID < b.Issuer.ID;
            return a.Holder.ID < b.Holder.ID;
        }

        public static Investment Select(Dictionary<Company, Executive> eligible)
        {
            Investment best = null;
            foreach (Executive target in eligible.Values)
            {
                SimulatedCompany issuer = target.Company;
                if (issuer.Shares == 0 || issuer.NewStock.Count == 0) continue;
                double price = issuer.GetShareWorth(true);
                // Below this native split threshold TradeStock can renumber every holder.
                if (!(price >= 25) || Double.IsInfinity(price)) continue;
                foreach (NewStock block in issuer.NewStock)
                {
                    Executive owner;
                    if (block.Seller != issuer || block.Buyer == null || !eligible.TryGetValue(block.Buyer, out owner) ||
                        owner == target || block.Shares == 0 || block.Shares >= issuer.Shares * .25 ||
                        !owner.Company.CanTakeStockFrom() || !owner.WillSell(issuer))
                        continue;
                    foreach (Executive bidder in eligible.Values)
                    {
                        SimulatedCompany buyer = bidder.Company;
                        if (buyer == issuer || buyer == owner.Company || !(buyer.Money > bidder.Reserve) ||
                            owner.Company.Money * 2 >= buyer.Money || !issuer.CanOwnStock(buyer)) continue;
                        double budget = buyer.GetStockBudget(Math.Min(buyer.Money - bidder.Reserve, buyer.Money * bidder.Spending));
                        double room = (.24 - issuer.GetCompanyShares(buyer)) * issuer.Shares;
                        double quantity = Math.Min(Math.Min(room, block.Shares), Math.Min(issuer.Shares * .05, budget / price));
                        if (!(quantity >= 1)) continue;
                        uint shares = (uint)quantity;
                        double cost = price * shares;
                        if (cost < 10000 || cost > budget || !buyer.CanMakeTransaction(-cost)) continue;
                        Investment offer = new Investment(bidder, issuer, owner.Company, block, shares, cost);
                        if (Better(offer, best)) best = offer;
                    }
                }
            }
            return best;
        }
    }
}
