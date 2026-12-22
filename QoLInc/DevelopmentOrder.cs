using System;
using System.Collections.Generic;

namespace QoLInc
{
    internal class DevelopmentOrder : ProductOrder
    {
        public DevelopmentOrder(SimulatedCompany company, SoftwareType type, SoftwareCategory category, SoftwareProduct predecessor)
            : base(company, type, category, predecessor) { }

        public override bool Accepts(string kind, uint amount)
        {
            return kind == "develop" && amount == 0;
        }

        public bool Available(MarketSimulation market, SDateTime now)
        {
            SoftwareType current;
            SoftwareCategory category;
            if (!market.SoftwareTypes.TryGetValue(Type.Name, out current) || current != Type || Type == market.DigitalDistSoft ||
                !Type.Categories.TryGetValue(Category.Name, out category) || category != Category || Category.Hidden ||
                Category.Hardware || !Type.IsUnlocked(now.Year) || !Category.IsUnlocked(now.Year) ||
                !Company.CompatibleSoftware(Type.Name, Category.Name) || Company.ProjectQueue.Count != 0 ||
                !(Company.Money > 0) || !Company.CanMakeTransaction(-Company.Money * .1)) return false;
            foreach (SimulatedCompany.ProductPrototype project in Company.Releases)
                if (project.Category == Category) return false;
            // The engine privately limits tech for a company's first launch.
            // Leave that launch to vanilla. Bought IP alone doesn't qualify.
            if (!Company.Products.Exists(p => p.DevCompany == Company && !p.Traded && !p.IsMock)) return false;
            return Product == null || (Owned(market) && Product.Submarkets != null &&
                (!Product.DesignerOwned || Product.LeadDesigner == Company.LeadDesigner) && Company.CanMakeSequel(Product));
        }

        // The executive picks the market and IP. Only after it commits do we
        // consume game RNG and use the same design helpers as Simulate().
        public override string Execute(MarketSimulation market, SDateTime now, uint amount)
        {
            if (amount != 0 || !Available(market, now)) return null;
            Dictionary<string, SoftwareProduct> needs = Company.ChooseNeeds(Type, Category.Name, now);
            if (needs == null) return null;
            SoftwareProduct[] systems = Company.ChooseOS(Type, now);
            if ((Type.OSSpecific && (systems == null || systems.Length == 0)) ||
                Type.ForceIssueBool(Category.Name, needs, systems)) return null;
            bool frameworks = Company.Type.Frameworks;
            SoftwareFramework framework = frameworks ? SimulatedCompany.FindFramework(Company, Category, now, Company.BusinessSavy) : null;
            bool createFramework = frameworks && framework == null && Category.Iterative > .5f;
            // Use currently available technology. Leave automatic research to vanilla.
            Dictionary<string, TechLevel> techs = SimulatedCompany.PickTechs(Category, now, needs, framework, Company);
            if (techs == null) return null;
            double[] audience = Product == null ? SimulatedCompany.PickMarketFocus(Category, .75f + Company.BusinessSavy * .2f, now)
                : (double[])Product.Submarkets.Clone();
            float tolerance = Utilities.RandomGaussClamped(1f, (1f - Company.BusinessSavy) * .1f, market.Random);
            FeatureBase[] features = Type.GenerateFeatures(tolerance, Category, needs, techs, Type.GetValidSpecs(systems),
                now, audience, market.Random, true);
            if (features == null || features.Length == 0) return null;
            Dictionary<string, SoftwareProduct> required = new Dictionary<string, SoftwareProduct>();
            foreach (string key in Type.GetNeeds(features, Category.Name))
            {
                SoftwareProduct tool;
                if (!needs.TryGetValue(key, out tool) || tool == null) return null;
                required[key] = tool;
            }
            TechLevel.CleanTechLevels(techs, features);
            float duration = Type.DevTime(features, Category, Company, techs, systems, framework, createFramework, Product);
            bool subscription = Product != null && Product.SubscriptionBased;
            float price = SimulatedCompany.PickPrice(Type, Category, subscription, features, techs, Company.BusinessSavy);
            if (!(duration > 0 && price > 0) || Single.IsInfinity(duration) || Single.IsInfinity(price)) return null;
            string name = Product == null ? market.GenerateProductName(Category, null, false) :
                market.GenerateProductSequalName(Product.Name, false);
            if (String.IsNullOrEmpty(name)) return null;

            // Match DesignDocumentWindow's queued-project path. Premarket bills
            // the company once. The simulation owns scheduling, focus, licensing,
            // ongoing expenses, progress and eventual release, even after uninstall.
            double code = Company.PickQuality(false, true), art = Company.PickQuality(true, true);
            double codeQuality = Company.PickQuality(false, false), artQuality = Company.PickQuality(true, false);
            string newFramework = createFramework ? market.GenerateFrameworkName(null) : null;
            KeyValuePair<double, double> launch = Company.Premarket(duration);
            try
            {
                SimulatedCompany.ProductPrototype prototype = new SimulatedCompany.ProductPrototype(name, Type, Category,
                    required, systems, code, art, codeQuality, artQuality, price, subscription, audience, Company,
                    false, (float)launch.Key, Product, features, techs, launch.Value, framework, newFramework);
                Company.ProjectQueue.Add(prototype);
            }
            catch (Exception)
            {
                // Premarket debits before it supplies the constructor's reception
                // and loss. Reverse the identical native ledger entry on failure.
                Company.MakeTransaction(launch.Value, global::Company.TransactionCategory.Marketing, true, null, false);
                return null;
            }
            return "Queued " + name + " · " + Category.GetPrettyName();
        }
    }
}
