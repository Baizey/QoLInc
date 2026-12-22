using System;
using System.Collections.Generic;

namespace QoLInc
{
    internal class BoardPlan
    {
        public readonly Executive Lead;
        public readonly bool Succession;
        public DistributionPlatform Rival;
        public int Until;
        public float CurrentCut;
        public float NextCut;
        public Investment Deal;
        public bool Reprice { get { return Math.Abs(NextCut - CurrentCut) > .0001f; } }

        public BoardPlan(Executive lead, bool succession)
        {
            Lead = lead;
            Succession = succession;
        }

        public void Price(IEnumerable<DistributionPlatform> stores, int month, uint rivalId, int until)
        {
            DistributionPlatform own = Lead.Company.Distribution;
            if (own == null || own.Owner != Lead.Company || !own.Open || own.Software == null) return;
            DistributionPlatform strongest = null;
            bool listed = false;
            foreach (DistributionPlatform store in stores)
            {
                if (store == own) { listed = true; continue; }
                if (store == null || !store.Open || store.Owner == null || store.Software == null ||
                    store.Owner.Distribution != store || store.Owner.Bankrupt) continue;
                if (!Succession && until > month && store.Owner.ID == rivalId)
                {
                    Rival = store;
                    Until = until;
                }
                if (strongest == null || store.MarketShare > strongest.MarketShare ||
                    (store.MarketShare == strongest.MarketShare && store.Owner.ID < strongest.Owner.ID))
                    strongest = store;
            }
            if (!listed) { Rival = null; return; }
            if (Rival == null && strongest != null && strongest.MarketShare >= own.MarketShare + .10f)
            {
                Rival = strongest;
                Until = month + Lead.Memory;
            }
            CurrentCut = own.GetCut();
            float desired = Lead.DesiredCut(Rival) / 100f;
            NextCut = CurrentCut + Math.Max(-.02f, Math.Min(.02f, desired - CurrentCut));
        }

        public string Pricing()
        {
            if (Rival == null && !Reprice) return "";
            string reason = Rival == null ? "" : " vs " + Rival.Software.Name;
            return "Cut " + CurrentCut.ToString("P1") + (Reprice ? " → " + NextCut.ToString("P1") : "") + reason;
        }

        public string Purchase()
        {
            return ((double)Deal.Shares / Deal.Issuer.Shares).ToString("P2") + " of " + Deal.Issuer.Name + " from " + Deal.Holder.Name +
                " · " + Deal.Cost.Currency();
        }
    }

    internal class RivalCouncil
    {
        public bool Enabled;
        public List<string> History = new List<string>();
        private int lastMonth = -1;
        private Dictionary<uint, string> leaders = new Dictionary<uint, string>();
        private Dictionary<uint, uint> rivals = new Dictionary<uint, uint>();
        private Dictionary<uint, int> until = new Dictionary<uint, int>();
        private Dictionary<uint, int> cooldown = new Dictionary<uint, int>();

        public void Save(WriteDictionary data)
        {
            if (!Enabled && lastMonth < 0) return;
            data["IntrigueEnabled"] = Enabled;
            data["IntrigueMonth"] = lastMonth;
            data["IntrigueLeaders"] = new Dictionary<uint, string>(leaders);
            data["IntrigueRivals"] = new Dictionary<uint, uint>(rivals);
            data["IntrigueUntil"] = new Dictionary<uint, int>(until);
            data["IntrigueCooldown"] = new Dictionary<uint, int>(cooldown);
            data["IntrigueHistory"] = new List<string>(History);
        }

        public void Load(WriteDictionary data)
        {
            Enabled = data.Get("IntrigueEnabled", false);
            lastMonth = data.Get("IntrigueMonth", -1);
            leaders = new Dictionary<uint, string>(data.Get("IntrigueLeaders", new Dictionary<uint, string>()));
            rivals = new Dictionary<uint, uint>(data.Get("IntrigueRivals", new Dictionary<uint, uint>()));
            until = new Dictionary<uint, int>(data.Get("IntrigueUntil", new Dictionary<uint, int>()));
            cooldown = new Dictionary<uint, int>(data.Get("IntrigueCooldown", new Dictionary<uint, int>()));
            History = new List<string>(data.Get("IntrigueHistory", new List<string>()));
        }

        public static bool Available(GameSettings game)
        {
            return !game.IsNetworkMode && !game.EditMode && !game.CampaignMode && !game.PreSimActive &&
                game.MyCompany != null && game.simulation != null && game.simulation.SimulateCompanies;
        }

        public List<BoardPlan> Preview(GameSettings game, int month)
        {
            List<BoardPlan> plans = new List<BoardPlan>();
            if (!Available(game)) return plans;
            Dictionary<Company, Executive> traders = new Dictionary<Company, Executive>();
            foreach (KeyValuePair<uint, SimulatedCompany> entry in game.simulation.Companies)
            {
                SimulatedCompany company = entry.Value;
                if (company == null || company.ID != entry.Key || company == game.MyCompany || company.Player ||
                    company.Bankrupt || company.IsSubsidiary() || !company.Autonomous || company.CampaignProtected ||
                    company.TakeOver.HasValue || company.LeadDesigner == null || company.GetCompanyShares(game.MyCompany) >= .5)
                    continue;
                uint id = company.ID;
                string previous;
                Executive lead = new Executive(company);
                BoardPlan plan = new BoardPlan(lead, leaders.TryGetValue(id, out previous) && previous != lead.Identity);
                uint rival;
                int expiry;
                rivals.TryGetValue(id, out rival);
                until.TryGetValue(id, out expiry);
                plan.Price(game.simulation.DistributionPlatforms, month, rival, expiry);
                plans.Add(plan);
                int ready;
                if (company.StockQuarantine <= 0 && (!cooldown.TryGetValue(id, out ready) || month >= ready))
                    traders.Add(company, lead);
            }
            Investment deal = Investment.Select(traders);
            if (deal != null)
                foreach (BoardPlan plan in plans)
                    if (plan.Lead.Company == deal.Buyer) plan.Deal = deal;
            return plans;
        }

        private void Record(SDateTime now, BoardPlan plan, string action)
        {
            SimulatedCompany company = plan.Lead.Company;
            History.Insert(0, (now.Month + 1).ToString("00") + "/" + now.RealYear + "    " + company.Name + " · " +
                company.LeadDesigner.FullName + " · " + plan.Lead.Style + "\n" + action);
            if (History.Count > 64) History.RemoveAt(64);
        }

        public void Meet(GameSettings game, SDateTime now)
        {
            int month = now.Year * 12 + now.Month;
            if (!Enabled || month <= lastMonth || !Available(game)) return;
            List<BoardPlan> plans = Preview(game, month);
            lastMonth = month;
            foreach (uint id in new List<uint>(cooldown.Keys))
                if (month >= cooldown[id] || !game.simulation.Companies.ContainsKey(id)) cooldown.Remove(id);
            // Commit only a freshly computed meeting, never a cached window preview.
            leaders.Clear();
            rivals.Clear();
            until.Clear();
            foreach (BoardPlan plan in plans)
            {
                SimulatedCompany company = plan.Lead.Company;
                leaders.Add(company.ID, plan.Lead.Identity);
                if (plan.Succession) Record(now, plan, "Took over as lead designer");
                if (plan.Rival != null)
                {
                    rivals.Add(company.ID, plan.Rival.Owner.ID);
                    until.Add(company.ID, plan.Until);
                }
                if (plan.Reprice)
                {
                    company.Distribution.SetCut(plan.NextCut, false);
                    Record(now, plan, plan.Pricing());
                }
                Investment deal = plan.Deal;
                if (deal != null && deal.Execute(now))
                {
                    cooldown[deal.Buyer.ID] = cooldown[deal.Issuer.ID] = cooldown[deal.Holder.ID] = month + 3;
                    Record(now, plan, "Bought " + plan.Purchase());
                }
            }
        }
    }
}
