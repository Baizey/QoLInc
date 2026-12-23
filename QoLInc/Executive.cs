using System;
using System.Collections.Generic;

namespace QoLInc
{
    // The model sets policy. This captures who it is allowed to act for, and
    // pins the exact objects seen before the asynchronous decision.
    internal class Executive
    {
        public readonly SimulatedCompany Company;
        public readonly Employee Lead;
        private readonly int hired;
        public readonly string Identity;
        public readonly DistributionPlatform Store;
        private readonly SoftwareProduct software;
        public readonly int Cut;
        public readonly double Cash;

        public Executive(SimulatedCompany company, MarketSimulation market)
        {
            Company = company;
            Cash = company.Money;
            Lead = company.LeadDesigner;
            hired = Lead.Hired.ToInt();
            Identity = Lead.Name + ":" + Lead.BirthDate.ToInt();
            Store = company.Distribution;
            if (!LiveStore(Store) || Store.Owner != company || !market.DistributionPlatforms.Contains(Store))
                Store = null;
            if (Store != null)
            {
                software = Store.Software;
                Cut = BasisPoints(Store);
            }
        }

        // Selection is company-wide, but each turn belongs to exactly one tenure.
        public bool CurrentLead()
        {
            return Object.ReferenceEquals(Company.LeadDesigner, Lead) && Lead.Hired.ToInt() == hired;
        }

        public static bool LiveStore(DistributionPlatform store)
        {
            return store != null && store.Open && store.Owner != null && store.Software != null &&
                store.Owner.Distribution == store && !store.Owner.Bankrupt;
        }

        public static int BasisPoints(DistributionPlatform store)
        {
            return (int)Math.Round(store.GetCut() * 10000);
        }

        public bool SetCut(GameSettings game, uint amount)
        {
            if (amount < 500 || amount > 3000 || Math.Abs((int)amount - Cut) > 200 ||
                !LiveStore(Store) || Store.Owner != Company || Store.Software != software ||
                !game.simulation.DistributionPlatforms.Contains(Store) || BasisPoints(Store) != Cut || amount == Cut)
                return false;
            Store.SetCut(amount / 10000f, false);
            return true;
        }
    }

    // NewStock.Seller is the issuer; Buyer is the shareholder receiving cash.
    internal class ShareQuote
    {
        public readonly SimulatedCompany Buyer, Issuer, Holder;
        private readonly NewStock block;
        private readonly uint total;
        public readonly double Price;
        public readonly uint MaxShares;

        public ShareQuote(SimulatedCompany buyer, SimulatedCompany issuer, SimulatedCompany holder, NewStock stock)
        {
            Buyer = buyer;
            Issuer = issuer;
            Holder = holder;
            block = stock;
            total = issuer.Shares;
            Price = issuer.GetShareWorth(true);
            MaxShares = Limit();
        }

        private uint Limit()
        {
            // Avoid native reverse splits, controlling blocks and cross-holdings.
            if (!(Price >= 25) || Double.IsInfinity(Price) || total == 0 || total != Issuer.Shares ||
                block.Seller != Issuer || block.Buyer != Holder || block.Shares == 0 || block.Shares >= total * .25 ||
                Buyer == Holder || Buyer == Issuer || Holder == Issuer || !Holder.CanTakeStockFrom() ||
                !Issuer.CanOwnStock(Buyer)) return 0;
            double budget = Buyer.GetStockBudget(Buyer.Money * .06);
            double room = (.24 - Issuer.GetCompanyShares(Buyer)) * total;
            double quantity = Math.Min(Math.Min(room, block.Shares), Math.Min(total * .05, budget / Price));
            return quantity >= 1 ? (uint)quantity : 0;
        }

        public bool Execute(RivalCouncil council, GameSettings game, Executive actor, uint shares, SDateTime now)
        {
            // A lower current price is fine. Never spend more than the model authorized.
            int month = RivalCouncil.Month(now);
            if (Buyer != actor.Company || shares == 0 || shares > MaxShares ||
                !council.Tradable(game, Buyer, month) || !council.Tradable(game, Issuer, month) ||
                !council.Tradable(game, Holder, month) || !Issuer.NewStock.Contains(block)) return false;
            double price = Issuer.GetShareWorth(true);
            if (!(price >= 25 && price <= Price) || shares > Limit() || !Buyer.CanMakeTransaction(-price * shares))
                return false;
            return Issuer.TradeStock(Buyer, shares, now, null, block);
        }
    }
}
