using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace QoLInc
{
    internal class DevelopmentOrder : ProductOrder
    {
        private delegate void LimitTechs(SimulatedCompany company, Dictionary<string, TechLevel> techs,
            SoftwareCategory category, SDateTime cutoff);
        private static readonly FieldInfo FirstLaunch;
        private static readonly LimitTechs LimitInitialTechs;

        static DevelopmentOrder()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            try
            {
                FirstLaunch = typeof(SimulatedCompany).GetField("_firstLaunch", flags);
                if (FirstLaunch == null || !FirstLaunch.IsPrivate || FirstLaunch.FieldType != typeof(bool)) return;
                MethodInfo limit = typeof(SimulatedCompany).GetMethod("LimitInitialTechs", flags | BindingFlags.ExactBinding,
                    null, new System.Type[] { typeof(Dictionary<string, TechLevel>), typeof(SoftwareCategory), typeof(SDateTime) }, null);
                if (limit != null && limit.IsPrivate && limit.ReturnType == typeof(void) && !limit.IsGenericMethod)
                    LimitInitialTechs = (LimitTechs)Delegate.CreateDelegate(typeof(LimitTechs), limit);
            }
            catch (Exception) { } // Incompatible game build: do not offer development or start executive control.
        }

        public static bool FirstLaunchAvailable { get { return LimitInitialTechs != null; } }

        public SimulatedCompany.ProductPrototype Queued { get; private set; }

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
            if (!FirstLaunchAvailable || !market.SoftwareTypes.TryGetValue(Type.Name, out current) ||
                current != Type || Type == market.DigitalDistSoft ||
                !Type.Categories.TryGetValue(Category.Name, out category) || category != Category || Category.Hidden ||
                Category.Hardware || !Type.IsUnlocked(now.Year) || !Category.IsUnlocked(now.Year) ||
                !Company.CompatibleSoftware(Type.Name, Category.Name) || Company.ProjectQueue.Count != 0 ||
                !(Company.Money > 0) || !Company.CanMakeTransaction(-Company.Money * .1)) return false;
            foreach (SimulatedCompany.ProductPrototype project in Company.Releases)
                if (project.Category == Category) return false;
            return Product == null || (Owned(market) && Product.Submarkets != null &&
                (!Product.DesignerOwned || Product.LeadDesigner == Company.LeadDesigner) && Company.CanMakeSequel(Product));
        }

        // FairPrice and PerceivedValue(now, true) populate a product cache. Use
        // the underlying read-only calculation instead when building offers.
        private static double Value(SoftwareProduct p)
        {
            return p.Category.PerceivedValue(p.Features, p.TechLevels);
        }

        // Incomplete catalog data cannot establish impossibility. Defer to the
        // native design rather than trying to value an incomplete feature list.
        private static bool Incomplete(SoftwareProduct p)
        {
            return p.Features == null || p.TechLevels == null || Array.Exists(p.Features, f => f == null || f.Spec == null);
        }

        private static bool Preferred(MarketSimulation market, SoftwareProduct p, SDateTime now)
        {
            return (now - p.Release).Year < 5 &&
                p.Price / market.GetIdealMarketPrice(p.Category, p.SubscriptionBased) * Value(p) < 2;
        }

        private bool UsableTool(MarketSimulation market, SDateTime now, SoftwareProduct p, string requiredSpec)
        {
            if (p.InHouse && p.DevCompany != Company) return false;
            if (Incomplete(p)) return true;
            return Preferred(market, p, now) && (requiredSpec == null || p.TechLevels.ContainsKey(requiredSpec));
        }

        public bool Feasible(MarketSimulation market, SDateTime now, Dictionary<string, List<SoftwareProduct>> catalog)
        {
            if (Type.Features == null) return true;
            List<SoftwareProduct> products;
            List<string> required = new List<string>();
            foreach (FeatureBase feature in Type.Features.Values)
            {
                SpecFeature spec = feature as SpecFeature;
                if (spec == null || spec.Spec == null || !spec.IsCompatible(Category.Name) || !spec.IsForced(Category.Name)) continue;
                // GenerateFeatures skips tech-gated specs before checking OS support.
                // Leave those uncertain cases to the actual design.
                bool unconditional = !spec.Unlock.HasValue && spec.SoftwareCategories == null;
                // ForceIssueBool checks globally forced features even before tech is picked.
                // A category-only override can still be skipped by a technology gate.
                if ((spec.Forced || unconditional) && spec.Dependencies != null)
                    foreach (string key in spec.Dependencies)
                    {
                        if (String.IsNullOrEmpty(key)) continue;
                        if (!catalog.TryGetValue(key, out products) ||
                            !products.Exists(p => UsableTool(market, now, p, unconditional ? spec.Spec : null))) return false;
                    }
                if (unconditional) required.Add(spec.Spec);
            }
            return !Type.OSSpecific || PossibleOS(market, now, catalog, required);
        }

        private bool PossibleOS(MarketSimulation market, SDateTime now, Dictionary<string, List<SoftwareProduct>> catalog,
            List<string> required)
        {
            SoftwareType os;
            List<SoftwareProduct> products;
            if (!market.SoftwareTypes.TryGetValue("Operating System", out os) || !catalog.TryGetValue("Operating System", out products))
                return false;
            // ChooseOS prefers recent fair-priced products across ALL supported
            // categories and falls back to the full pool only if none qualify.
            List<SoftwareProduct> candidates = products.FindAll(p => p.Sequel == null && Type.SupportsOS(p.Category.Name));
            if (candidates.Count == 0) return false;
            if (os == null || os.Features == null || os.Features.Values.Any(f => f == null || f.Spec == null) ||
                candidates.Exists(Incomplete)) return true;
            List<SoftwareProduct> preferred = candidates.FindAll(p => Preferred(market, p, now));
            if (preferred.Count != 0) candidates = preferred;
            // GetValidSpecs mutates shared counters. It checks SpecFeatures,
            // not tech levels, and grants specs the OS type does not define.
            required.RemoveAll(spec => !os.HasSpec(spec));
            bool possible = false;
            foreach (IGrouping<SoftwareCategory, SoftwareProduct> group in candidates.GroupBy(p => p.Category))
            {
                // The first system in every selected category is deterministic.
                // Extra systems and optional categories depend on game RNG.
                SoftwareProduct first = group.OrderByDescending(p => Value(p) * p.RealQuality).First();
                if (required.TrueForAll(spec => first.Features.Any(f => f is SpecFeature && f.Spec == spec)))
                    possible = true;
                else if (group.Key.IsUnlocked(now.Year) && group.Key.TimeScale >= 1f) return false;
            }
            return possible;
        }

        private string Reject(string reason)
        {
            Rejection = reason;
            return null;
        }

        // The executive picks the market and IP. Only after it commits do we
        // consume game RNG and use the same design helpers as Simulate().
        public override string Execute(MarketSimulation market, SDateTime now, uint amount)
        {
            if (amount != 0 || !Available(market, now)) return Reject("project no longer eligible");
            Dictionary<string, SoftwareProduct> needs = Company.ChooseNeeds(Type, Category.Name, now);
            if (needs == null) return Reject("tool selection failed");
            SoftwareProduct[] systems = Company.ChooseOS(Type, now);
            if (Type.OSSpecific && (systems == null || systems.Length == 0)) return Reject("no operating system selected");
            if (Type.ForceIssueBool(Category.Name, needs, systems))
            {
                string key = Type.ForceIssue(Category.Name, needs, systems);
                return Reject("required development tool unavailable" + (BoardRecord.ValidLine(key, 48) ? ": " + key : ""));
            }
            bool frameworks = Company.Type.Frameworks;
            SoftwareFramework framework = frameworks ? SimulatedCompany.FindFramework(Company, Category, now, Company.BusinessSavy) : null;
            bool createFramework = frameworks && framework == null && Category.Iterative > .5f;
            // Use currently available technology. Research starts are separate executive orders.
            Dictionary<string, TechLevel> techs = SimulatedCompany.PickTechs(Category, now, needs, framework, Company);
            if (techs == null) return Reject("required technology or tool unavailable");
            double[] audience = Product == null ? SimulatedCompany.PickMarketFocus(Category, .75f + Company.BusinessSavy * .2f, now)
                : (double[])Product.Submarkets.Clone();
            float tolerance = Utilities.RandomGaussClamped(1f, (1f - Company.BusinessSavy) * .1f, market.Random);
            HashSet<string> valid = Type.GetValidSpecs(systems);
            FeatureBase[] features = Type.GenerateFeatures(tolerance, Category, needs, techs, valid, now, audience, market.Random, true);
            if (features == null || features.Length == 0)
            {
                if (valid != null)
                    foreach (FeatureBase feature in Type.Features.Values)
                        if (feature is SpecFeature && feature.IsCompatible(Category.Name) && feature.IsForced(Category.Name) &&
                            feature.IsUnlocked(techs, Category) && !valid.Contains(feature.Spec) && BoardRecord.ValidLine(feature.Spec, 48))
                            return Reject("selected operating systems lack shared " + feature.Spec + " support");
                return Reject("no viable feature set");
            }
            Dictionary<string, SoftwareProduct> required = new Dictionary<string, SoftwareProduct>();
            foreach (string key in Type.GetNeeds(features, Category.Name))
            {
                SoftwareProduct tool;
                if (!needs.TryGetValue(key, out tool) || tool == null) return Reject("design requires an unavailable tool");
                required[key] = tool;
            }
            TechLevel.CleanTechLevels(techs, features);
            float duration = Type.DevTime(features, Category, Company, techs, systems, framework, createFramework, Product);
            if (!(duration > 0) || Single.IsInfinity(duration)) return Reject("invalid development time");
            // Simulate dates the first design using its original tech, then prices and
            // schedules with the limited tech. PickReleaseDate clears the flag at queue pickup.
            try
            {
                if ((bool)FirstLaunch.GetValue(Company))
                {
                    int months = UnityEngine.Mathf.RoundToInt(GameData.ProjectDevTimeGeneric(UnityEngine.Mathf.RoundToInt(duration)));
                    LimitInitialTechs(Company, techs, Category, now - months);
                }
            }
            catch (Exception) { return Reject("first launch technology check failed"); }
            // Vanilla excludes framework work when budgeting premarketing.
            float campaignTime = Type.DevTime(features, Category, Company, techs, systems, null, false, Product);
            bool subscription = Product != null && Product.SubscriptionBased;
            float price = SimulatedCompany.PickPrice(Type, Category, subscription, features, techs, Company.BusinessSavy);
            if (!(campaignTime > 0 && price > 0) || Single.IsInfinity(campaignTime) || Single.IsInfinity(price))
                return Reject("invalid development time or price");
            string name = Product == null ? market.GenerateProductName(Category, null, false) :
                market.GenerateProductSequalName(Product.Name, false);
            if (String.IsNullOrEmpty(name)) return Reject("product name unavailable");

            // Match DesignDocumentWindow's queued-project path. Premarket bills
            // the company once. The simulation owns scheduling, focus, licensing,
            // ongoing expenses, progress and eventual release, even after uninstall.
            double code = Company.PickQuality(false, true), art = Company.PickQuality(true, true);
            double codeQuality = Company.PickQuality(false, false), artQuality = Company.PickQuality(true, false);
            string newFramework = createFramework ? market.GenerateFrameworkName(null) : null;
            KeyValuePair<double, double> launch = Company.Premarket(campaignTime);
            try
            {
                SimulatedCompany.ProductPrototype prototype = new SimulatedCompany.ProductPrototype(name, Type, Category,
                    required, systems, code, art, codeQuality, artQuality, price, subscription, audience, Company,
                    false, (float)launch.Key, Product, features, techs, launch.Value, framework, newFramework);
                Company.ProjectQueue.Add(prototype);
                Queued = prototype;
            }
            catch (Exception)
            {
                // Premarket debits before it supplies the constructor's reception
                // and loss. Reverse the identical native ledger entry on failure.
                Company.MakeTransaction(launch.Value, global::Company.TransactionCategory.Marketing, true, null, false);
                return Reject("project could not be queued");
            }
            return "Queued " + name + " · " + Category.GetPrettyName() + (Product == null ? " · new IP" : " · sequel to " + Product.Name);
        }
    }
}
