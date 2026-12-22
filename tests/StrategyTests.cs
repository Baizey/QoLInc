using System;
using System.Text;
using QoLInc;

partial class IntrigueTests
{
    SoftwareProduct Catalog(SimulatedCompany owner)
    {
        SoftwareCategory category = new SoftwareCategory { Name = "Default" };
        SoftwareType type = new SoftwareType { Name = "Audio Tool" };
        type.Categories.Add(category.Name, category);
        game.simulation.SoftwareTypes.Add(type.Name, type);
        SoftwareProduct owned = new SoftwareProduct { ID = 7, Name = "Echo", DevCompany = owner, Type = type,
            Category = category, Price = 100, OriginalPrice = 100, Userbase = 30000, UnitSum = 92000 };
        owner.Products.Add(owned);
        game.simulation.Products.Add(owned);
        game.simulation.Products.Add(new SoftwareProduct { ID = 9, Name = "Sonic", DevCompany = game.MyCompany,
            Type = type, Category = category, Userbase = 80000, Price = 80, OriginalPrice = 80 });
        return owned;
    }

    string Report()
    {
        return Encoding.UTF8.GetString(Convert.FromBase64String(council.Pending.Request.Split(':')[2]));
    }

    bool Accepts(string order) { return council.Pending.Parse(Meeting.Encode(Order(order))) != null; }

    void ProductStrategy()
    {
        SimulatedCompany owner = Rival(2, 80);
        SoftwareProduct p = Catalog(owner);
        Start(owner);
        string report = Report();
        Check(report.Contains("financial\t2\t0\t0") && report.Contains("\t110000\t" + Meeting.Encode("Inc Inc")) &&
            report.Contains("\t30000\t92000\t100\t8000\t12000"), "Incomplete market briefing");
        Check(p.Type.Designs == 0 && owner.Money == 80000000 && owner.ProjectQueue.Count == 0, "Preview changed the market");
        Check(!Accepts("2 develop 2 0") && !Accepts("2 reprice 1 8000") && !Accepts("2 develop 3 1") &&
            !Accepts("2 reprice 2 7999") && !Accepts("2 reprice 2 12001") && !Accepts("2 reprice 2 10000"),
            "Mismatched command or out of range price");
        council.Receive(game, Date(0), Reply(Order("2 reprice 2 8000")));
        Check(p.Price == 80 && p.PriceChanges == 1, "Did not use native price change");
        owner.Money -= 1500000;
        council.Begin(game, Date(1));
        Check(Report().Contains("financial\t2\t-1500000\t1"), "Missing cash burn");
        string sequel = Reply(Order("2 develop 3 0"));
        council.Receive(game, Date(1), sequel);
        council.Receive(game, Date(1), sequel);
        Check(owner.ProjectQueue.Count == 1 && owner.ProjectQueue[0].SequelTo == p && owner.ProjectQueue[0].Name == "Echo II" &&
            owner.ProjectQueue[0].NewFramework == "Test framework" &&
            owner.Money == 78490000 && p.Type.Designs == 1 && owner.Releases.Count == 0, "Bad or duplicate sequel, cost or timing");
        WriteDictionary data = new WriteDictionary();
        council.Save(data);
        council.Load(data);
        council.Selected.Add(owner, owner.LeadDesigner);
        council.Start(game, Date(3), Greeting);
        Check(!Report().Contains("opportunity\t") && Report().Contains("project\t2\t") &&
            Report().Contains("financial\t2\t-10000\t2"), "Queue or interval not retained");
        owner.Releases.Add(owner.ProjectQueue[0]);
        owner.ProjectQueue.Clear();
        council.Stop("Test");
        council.Start(game, Date(3), Greeting);
        Check(!Report().Contains("opportunity\t"), "Offered parallel duplicate category");
        owner.Releases.Clear();
        council.Stop("Test");
        council.Start(game, Date(3), Greeting);
        council.Receive(game, Date(3), Reply(Order("2 develop 1 0")));
        Check(owner.ProjectQueue.Count == 1 && owner.ProjectQueue[0].Name == "Fresh" && owner.ProjectQueue[0].SequelTo == null,
            "New market entry was not a new IP");
    }

    void ProductProtections()
    {
        SimulatedCompany owner = Rival(2, 80);
        SimulatedCompany other = Rival(3, 10);
        other.Compatible = false;
        SoftwareProduct p = Catalog(owner);
        Start(owner, other);
        Check(council.Pending.Parse(Meeting.Encode(Order("2 hold 0 0") + "\n" + Order("3 develop 1 0"))) == null &&
            council.Pending.Parse(Meeting.Encode(Order("2 hold 0 0") + "\n" + Order("3 reprice 2 9000"))) == null,
            "Cross-executive order");
        council.Stop("Test");
        council.Selected.Clear();
        Start(owner);
        p.Price = 90;
        council.Receive(game, Date(0), Reply(Order("2 reprice 2 8500")));
        Check(p.PriceChanges == 0, "Changed a stale price");
        council.Begin(game, Date(1));
        p.DevCompany = game.MyCompany;
        council.Receive(game, Date(1), Reply(Order("2 reprice 2 8500")));
        Check(p.PriceChanges == 0, "Repriced newly transferred IP");
        p.DevCompany = owner;
        council.Begin(game, Date(2));
        p.HasSequel = true;
        council.Receive(game, Date(2), Reply(Order("2 develop 3 0")));
        Check(owner.ProjectQueue.Count == 0, "Duplicated sequel");
        p.HasSequel = false;
        p.Type.OSSpecific = true;
        council.Begin(game, Date(3));
        council.Receive(game, Date(3), Reply(Order("2 develop 1 0")));
        p.Type.OSSpecific = false;
        p.Type.Required = new string[] { "Unavailable tool" };
        council.Begin(game, Date(4));
        council.Receive(game, Date(4), Reply(Order("2 develop 3 0")));
        Check(owner.ProjectQueue.Count == 0 && owner.Money == 80000000, "Missing prerequisites still charged premarketing");
        p.Category.UnlockYear = 100;
        council.Begin(game, Date(5));
        Check(!Report().Contains("market\t"), "Offered locked category");
        council.Stop("Test");
        p.Category.UnlockYear = 0;
        p.Category.Hidden = true;
        council.Start(game, Date(5), Greeting);
        Check(!Report().Contains("market\t"), "Offered hidden market");
        council.Stop("Test");
        p.Category.Hidden = false;
        p.Category.Hardware = true;
        council.Start(game, Date(5), Greeting);
        Check(!Report().Contains("opportunity\t") && Report().Contains("release\t2\t0\t"), "Hardware was editable");
        p.Category.Hardware = false;
        p.Publishing = new object();
        council.Stop("Test");
        council.Start(game, Date(5), Greeting);
        Check(Report().Contains("release\t2\t0\t") && !Accepts("2 develop 2 0"), "Publisher restrictions");
        p.Publishing = null;
        p.DesignerOwned = true;
        p.LeadDesigner = owner.LeadDesigner;
        council.Stop("Test");
        council.Start(game, Date(5), Greeting);
        Check(Accepts("2 develop 3 0"), "Blocked designer's own sequel");
        p.LeadDesigner = other.LeadDesigner;
        p.Type.Required = new string[0];
        council.Receive(game, Date(5), Reply(Order("2 develop 3 0")));
        Check(owner.ProjectQueue.Count == 0 && owner.Money == 80000000, "Designer-owned IP bypass");
        council.Begin(game, Date(6));
        Check(!Accepts("2 develop 3 0"), "Offered another designer's IP");
        owner.RejectConstructor = true;
        council.Receive(game, Date(6), Reply(Order("2 develop 1 0")));
        Check(owner.ProjectQueue.Count == 0 && owner.Money == 80000000, "Failed project retained marketing spend");
        p.Traded = true;
        council.Stop("Test");
        council.Start(game, Date(7), Greeting);
        Check(Report().Contains("release\t2\t0\t") && !Report().Contains("opportunity\t"), "Traded IP or first launch bypass");
    }
}
