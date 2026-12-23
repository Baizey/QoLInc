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

        // Each turn belongs to exactly one tenure.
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
}
