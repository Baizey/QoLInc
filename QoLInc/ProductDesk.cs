using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace QoLInc
{
    internal abstract class ProductOrder : ExecutiveOrder
    {
        protected readonly SoftwareType Type;
        protected readonly SoftwareCategory Category;
        protected readonly SoftwareProduct Product;

        protected ProductOrder(SimulatedCompany company, SoftwareType type, SoftwareCategory category, SoftwareProduct product)
            : base(company)
        {
            Type = type;
            Category = category;
            Product = product;
        }

        protected bool Owned(MarketSimulation market)
        {
            return Portfolio.Owned(Product, Company) && Product.Type == Type && Product.Category == Category &&
                !Product.Traded && Product.Publishing == null && !Category.Hardware && Type != market.DigitalDistSoft &&
                market.GetProduct(Product.ID, false, false, false) == Product;
        }
    }

    internal class PriceOrder : ProductOrder
    {
        private readonly float price, original;
        public readonly int Minimum, Maximum;

        public PriceOrder(SoftwareProduct product) : base((SimulatedCompany)product.DevCompany, product.Type, product.Category, product)
        {
            price = product.Price;
            original = product.OriginalPrice;
            // Integer cents on the wire. The original-price envelope prevents
            // monthly changes from compounding without a bound.
            if (!(price >= 1 && price <= 1000000 && original >= 1 && original <= 1000000)) return;
            Minimum = (int)Math.Ceiling(Math.Max(100, Math.Max(price * 80.0, original * 50.0)));
            Maximum = (int)Math.Floor(Math.Min(price * 120.0, original * 150.0));
        }

        public bool Available(MarketSimulation market)
        {
            return Maximum > Minimum && Owned(market) && !Product.SubscriptionBased &&
                Product.Price == price && Product.OriginalPrice == original;
        }

        public override bool Accepts(string kind, uint amount)
        {
            return kind == "reprice" && amount >= Minimum && amount <= Maximum &&
                ExecutiveEconomics.ChangesPrice(price, amount);
        }

        public override string Execute(MarketSimulation market, SDateTime now, uint amount)
        {
            if (!Available(market) || !Accepts("reprice", amount) || !Product.ChangePrice(amount / 100f)) return null;
            return Product.Name + " · $" + ExecutiveEconomics.DisplayPrice(price).ToString("F2", CultureInfo.InvariantCulture) +
                " → $" + ExecutiveEconomics.DisplayPrice(Product.Price).ToString("F2", CultureInfo.InvariantCulture);
        }
    }

    internal class ProductDesk
    {
        private readonly List<ExecutiveOrder> orders = new List<ExecutiveOrder>();
        // A meeting reads one catalog. Count public users once, preserving
        // the game's first-on-tie leader and each owner's release order.
        private sealed class Market
        {
            public long Users;
            public SoftwareProduct Leader;
            public readonly Dictionary<Company, List<SoftwareProduct>> ByOwner = new Dictionary<Company, List<SoftwareProduct>>();

            public void Add(SoftwareProduct product)
            {
                Users += product.Userbase;
                if (Leader == null || product.Userbase > Leader.Userbase) Leader = product;
                if (!Portfolio.Owned(product, product.DevCompany)) return;
                List<SoftwareProduct> owned;
                if (!ByOwner.TryGetValue(product.DevCompany, out owned))
                    ByOwner.Add(product.DevCompany, owned = new List<SoftwareProduct>());
                owned.Add(product);
            }
        }

        private readonly Dictionary<SoftwareCategory, Market> markets = new Dictionary<SoftwareCategory, Market>();

        // ChooseOS and ChooseNeeds use the full active catalog, not just public
        // releases in the sales report. In-house tools can serve their owner.
        private readonly Dictionary<string, List<SoftwareProduct>> catalog = new Dictionary<string, List<SoftwareProduct>>();

        public ProductDesk(MarketSimulation market)
        {
            foreach (SoftwareProduct product in market.GetAllProducts(false))
            {
                if (product == null || product.Type == null || product.Type.Name == null || product.Category == null || product.Archived) continue;
                List<SoftwareProduct> releases;
                if (!catalog.TryGetValue(product.Type.Name, out releases))
                    catalog.Add(product.Type.Name, releases = new List<SoftwareProduct>());
                releases.Add(product);
                if (product.Type == market.DigitalDistSoft || product.IsMock || product.InHouse || product.DevCompany == null) continue;
                Market category;
                if (!markets.TryGetValue(product.Category, out category))
                    markets.Add(product.Category, category = new Market());
                category.Add(product);
            }
        }

        public ExecutiveOrder Resolve(Decision decision, uint target)
        {
            if (target == 0 || target > orders.Count) return null;
            ExecutiveOrder order = orders[(int)target - 1];
            return order.Company == decision.Actor.Company && order.Accepts(decision.Kind, decision.Amount) ? order : null;
        }

        private static string Label(SoftwareType type, SoftwareCategory category)
        {
            return Meeting.Encode(type.Name + " / " + category.Name);
        }

        private static void Project(StringBuilder output, SimulatedCompany company, SimulatedCompany.ProductPrototype project, bool queued)
        {
            string date = queued ? "queued" : (project.ReleaseDate.Month + 1).ToString("00") + "/" + project.ReleaseDate.RealYear;
            Meeting.Row(output, "project", company.ID, Label(project.Type, project.Category), Meeting.Encode(project.Name),
                Meeting.Encode(date), queued ? null : ExecutiveEconomics.MonthlyCost(company, project));
        }

        private void Offer(StringBuilder output, DevelopmentOrder order, string label, string predecessor)
        {
            orders.Add(order);
            Meeting.Row(output, "opportunity", order.Company.ID, orders.Count, label, Meeting.Encode(predecessor));
        }

        public void Report(StringBuilder output, GameSettings game, SimulatedCompany company, SDateTime now)
        {
            MarketSimulation market = game.simulation;
            foreach (SimulatedCompany.ProductPrototype project in company.Releases) Project(output, company, project, false);
            foreach (SimulatedCompany.ProductPrototype project in company.ProjectQueue) Project(output, company, project, true);
            foreach (SoftwareType type in market.SoftwareTypes.Values)
            {
                if (type == market.DigitalDistSoft || !type.IsUnlocked(now.Year)) continue;
                foreach (SoftwareCategory category in type.Categories.Values)
                {
                    if (category.Hidden || !category.IsUnlocked(now.Year)) continue;
                    string label = Label(type, category);
                    bool relevant = company.CompatibleSoftware(type.Name, category.Name);
                    DevelopmentOrder entry = new DevelopmentOrder(company, type, category, null);
                    bool canDevelop = relevant && entry.Available(market, now) && entry.Feasible(market, now, catalog);
                    if (canDevelop) Offer(output, entry, label, "");
                    Market summary;
                    List<SoftwareProduct> products;
                    markets.TryGetValue(category, out summary);
                    SoftwareProduct leader = summary == null ? null : summary.Leader;
                    if (summary != null && summary.ByOwner.TryGetValue(company, out products))
                    {
                        relevant = true;
                        foreach (SoftwareProduct product in products)
                        {
                            PriceOrder price = new PriceOrder(product);
                            bool editable = price.Available(market);
                            if (editable) orders.Add(price);
                            Meeting.Row(output, "release", company.ID, editable ? orders.Count : 0, label,
                                Meeting.Encode(product.Name), product.Userbase, Portfolio.Units(product), product.Price.ToString("R", CultureInfo.InvariantCulture),
                                editable ? price.Minimum : 0, editable ? price.Maximum : 0, product.SubscriptionBased ? 1 : 0,
                                ExecutiveEconomics.Units(product, now, 1), ExecutiveEconomics.Units(product, now, 2),
                                Math.Round(product.Sum - product.Loss));
                            if (!canDevelop) continue;
                            DevelopmentOrder sequel = new DevelopmentOrder(company, type, category, product);
                            if (sequel.Available(market, now)) Offer(output, sequel, label, product.Name);
                        }
                    }
                    if (relevant)
                        Meeting.Row(output, "market", company.ID, label, company.GetReputation(category), summary == null ? 0 : summary.Users,
                            Meeting.Encode(leader == null ? "" : leader.DevCompany.Name), Meeting.Encode(leader == null ? "" : leader.Name),
                            leader == null ? 0 : leader.Userbase, leader == null ? "0" : leader.Price.ToString("R", CultureInfo.InvariantCulture));
                }
            }
            Operations.Report(output, orders, game, company, now);
        }
    }
}
