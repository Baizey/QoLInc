using System;
using System.Collections.Generic;
using System.Text;

namespace QoLInc
{
    internal static class Operations
    {
        public static string Date(SDateTime date)
        {
            return (date.Month + 1).ToString("00") + "/" + date.RealYear;
        }

        public static void Report(StringBuilder output, List<ExecutiveOrder> orders, GameSettings game,
            SimulatedCompany company, SDateTime now)
        {
            // Cashflow holds closed months. Keep the native signs and categories,
            // including Balance (a stock), financing, transfers and mixed deals.
            foreach (KeyValuePair<string, List<float>> row in company.Cashflow)
            {
                List<float> values = row.Value;
                if (values == null || values.Count == 0 || row.Key == "NA") continue;
                int last = values.Count - 1;
                Meeting.Row(output, "ledger", company.ID, Meeting.Encode(row.Key), values[last],
                    last > 0 ? values[last - 1] : 0, last > 0 ? 2 : 1);
            }
            foreach (SimulatedCompany.ProductPrototype project in company.Releases)
            {
                LaunchOrder launch = new LaunchOrder(company, project, now);
                if (!launch.Available(game.simulation, now)) continue;
                orders.Add(launch);
                Meeting.Row(output, "launch", company.ID, orders.Count, Meeting.Encode(project.Name),
                    Meeting.Encode(Date(project.ReleaseDate)), project.DevTimeLeft,
                    SDateTime.GetMonthsFlat(now, project.ReleaseDate), launch.CanRelease ? 1 : 0, LaunchOrder.MaxDelay);
            }
            foreach (SoftwareProduct product in company.Products)
            {
                if (!Portfolio.Owned(product, company) || product.Type == null || product.Category == null) continue;
                CampaignOrder campaign = new CampaignOrder(game.simulation, product);
                if (campaign.Maximum == 0) continue;
                orders.Add(campaign);
                Meeting.Row(output, "campaign", company.ID, orders.Count, Meeting.Encode(product.Name),
                    product.GetRealAwareness(), campaign.Maximum);
            }
            ResearchOrder.Report(output, orders, game, company, now);
            Appointment.Report(output, orders, game, company, now);
        }
    }

    internal class LaunchOrder : ExecutiveOrder
    {
        public const int MaxDelay = 3;
        public readonly bool CanRelease;
        private readonly SimulatedCompany.ProductPrototype project;
        private readonly SDateTime due, start;
        private readonly float remaining;

        public LaunchOrder(SimulatedCompany company, SimulatedCompany.ProductPrototype project, SDateTime now)
            : base(company)
        {
            this.project = project;
            due = project.ReleaseDate;
            start = project.DevStart;
            remaining = project.DevTimeLeft;
            CanRelease = SDateTime.GetMonthsFlat(start, now) > 0;
        }

        public bool Available(MarketSimulation market, SDateTime now)
        {
            // Print offers copy the old date. There is no public list of pending offers.
            return project.DevCompany == Company && project.DevStarted && !project.Released && !project.InHouse &&
                project.Type != market.DigitalDistSoft && !project.Category.Hardware && !project.PrintDeal &&
                project.PhysicalCopies == 0 && !project.IsInDeal() && project.DevTimeLeft == remaining &&
                project.DevStart.ToInt() == start.ToInt() && project.ReleaseDate.ToInt() == due.ToInt() &&
                due > now && Company.Releases.Contains(project) && !Company.ProjectQueue.Contains(project);
        }

        public override bool Accepts(string kind, uint amount)
        {
            return kind == "release" && CanRelease && amount == 0 || kind == "delay" && amount > 0 && amount <= MaxDelay;
        }

        public override string Execute(MarketSimulation market, SDateTime now, uint amount)
        {
            if (!Available(market, now) || amount > MaxDelay || (amount == 0 && !CanRelease)) return null;
            // UpdateReleases owns the launch, including costs, incomplete-work
            // penalties, freeing capacity and registration in the market.
            project.ReleaseDate = amount == 0 ? now : due + (int)amount;
            return amount == 0 ? "Release requested · " + project.Name : project.Name + " delayed to " + Operations.Date(project.ReleaseDate);
        }
    }

    internal class CampaignOrder : ProductOrder
    {
        public readonly uint Maximum;
        private readonly double rate;
        private readonly float awareness, pending;

        public CampaignOrder(MarketSimulation market, SoftwareProduct product)
            : base((SimulatedCompany)product.DevCompany, product.Type, product.Category, product)
        {
            awareness = product.GetRealAwareness();
            pending = product.Marketing;
            rate = Rate();
            Maximum = Budget(market);
        }

        // For independent rivals OwnedSavvy() is half BusinessSavy. Follow
        // SimulatedCompany.Marketing's post-launch price and effort target.
        private double Rate()
        {
            return MarketingPlan.PostMarketingPrice * .8 * (1f - Company.BusinessSavy / 4f);
        }

        private bool Outsourced()
        {
            if (HUD.Instance == null || HUD.Instance.dealWindow == null) return true;
            foreach (object item in HUD.Instance.dealWindow.GetActiveDealsPerformance())
            {
                WorkDeal work = item as WorkDeal;
                if (work == null || work.workType != WorkDeal.WorkType.Marketing) continue;
                MarketingPlan plan = work.WorkItem as MarketingPlan;
                if (plan != null && plan.TargetProduct == Product) return true;
            }
            return false;
        }

        private uint Budget(MarketSimulation market)
        {
            if (!Owned(market) || Product.OpenSource || Product.HasSequel || Category.Hidden || !(rate > 0) ||
                !Company.Products.Contains(Product) || Product.GetRealAwareness() != awareness || Product.Marketing != pending ||
                Rate() != rate || Outsourced()) return 0;
            double goal = Math.Max(Utilities.GetMarketingEffort(Category.Retention), market.GetMaxAwareness(Product));
            double limit = Math.Min(Company.Money * .1, (goal - awareness - pending) * rate);
            return limit >= 1 ? (uint)Math.Min(1000000, limit) : 0;
        }

        public override bool Accepts(string kind, uint amount)
        {
            return kind == "promote" && amount > 0 && amount <= Maximum;
        }

        public override string Execute(MarketSimulation market, SDateTime now, uint amount)
        {
            if (!Accepts("promote", amount) || amount > Budget(market) || !Company.CanMakeTransaction(-(double)amount)) return null;
            Company.MakeTransaction(-(double)amount, global::Company.TransactionCategory.Marketing, true, null, false);
            Product.AddLoss(amount, SoftwareProduct.LossType.Marketing, true, false);
            Product.AddToMarketing((float)(amount / rate));
            return "Promoted " + Product.Name + " · " + ((double)amount).Currency();
        }
    }
}
