using QoLInc;
using Map = System.Collections.Generic.Dictionary<string, object>;

partial class IntrigueTests
{
    SoftwareProduct Catalog(SimulatedCompany owner) { return Catalog(owner, "Audio Tool"); }

    SoftwareProduct Catalog(SimulatedCompany owner, string name)
    {
        SoftwareCategory category = new SoftwareCategory { Name = "Default" };
        SoftwareType type = new SoftwareType { Name = name };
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

    void FirstProduct()
    {
        SimulatedCompany owner = Rival(2, 80);
        SoftwareProduct example = Catalog(owner);
        owner.Products.Clear();
        game.simulation.Products.Remove(example);
        Start();
        Map develop = Order("develop", 1, 0);
        Check(DevelopmentOrder.FirstLaunchAvailable && Accepts(owner.ID, develop) && owner.Limits == 0 &&
            owner.NeedChoices == 0 && owner.OSChoices == 0 && example.Type.Designs == 0 &&
            game.simulation.Random.Next() == new System.Random(0).Next(), "Startup preview designed or blocked a first product");
        owner.RejectLimit = true;
        Check(Finish(0, owner.ID, develop).Status == "rejected" && owner.FirstLaunch && owner.ProjectQueue.Count == 0 &&
            owner.Money == 80000000, "Failed first launch check still committed");
        owner.RejectLimit = false;
        council.Begin(game, Date(1));
        Check(Finish(1, owner.ID, develop).Status == "applied" && owner.ProjectQueue.Count == 1 && owner.FirstLaunch &&
            owner.Limits == 2 && owner.Cutoff.Year == 89 && owner.Cutoff.Month == 1 && owner.LimitedCategory == example.Category &&
            owner.ProjectQueue[0].Historical && owner.ProjectQueue[0].Price == 45 && owner.MarketingDuration == 10 &&
            owner.Money == 79990000, "First launch lost historical tech, timing, price or native flag ownership");
        SimulatedCompany.ProductPrototype start = owner.ProjectQueue[0];
        Check(!council.ClaimStart(owner, null) && council.ClaimStart(owner, start) && !council.ClaimStart(owner, start),
            "Lost or duplicated a commissioned start");
    }

    void ProductStrategy()
    {
        SimulatedCompany owner = Rival(2, 80);
        owner.FirstLaunch = false;
        SoftwareProduct p = Catalog(owner);
        Start();
        string report = Report();
        Check(report.Contains("financial\t2\t0\t0") && report.Contains("\t110000\t" + Meeting.Encode("Inc Inc")) &&
            report.Contains("\t30000\t92000\t100\t8000\t12000"), "Incomplete market briefing");
        Check(p.Type.Designs == 0 && owner.Money == 80000000 && owner.ProjectQueue.Count == 0, "Preview changed the market");
        foreach (Map invalid in new Map[] { Order("develop", 2, 0), Order("reprice", 1, 8000), Order("develop", 3, 1),
            Order("reprice", 2, 7999), Order("reprice", 2, 12001), Order("reprice", 2, 10000) })
            Check(!Accepts(owner.ID, invalid), "Mismatched command or out of range price");
        Finish(0, owner.ID, Order("reprice", 2, 8000));
        Check(p.Price == 80 && p.PriceChanges == 1, "Did not use native price change");
        owner.Money -= 1500000;
        council.Begin(game, Date(1));
        Check(Report().Contains("financial\t2\t-1500000\t1"), "Missing cash burn");
        Meeting meeting = council.Pending;
        Map sequel = Order("develop", 3, 0);
        Finish(1, owner.ID, sequel);
        Check(council.Finish(game, Date(1), meeting, owner.ID, sequel, null) == null, "Replayed sequel");
        owner.ProjectQueue[0].Deal = true;
        Check(!council.ClaimStart(owner, owner.ProjectQueue[0]), "Offered already contracted work");
        owner.ProjectQueue[0].Deal = false;
        Check(owner.ProjectQueue.Count == 1 && owner.ProjectQueue[0].SequelTo == p && owner.ProjectQueue[0].Name == "Echo II" &&
            owner.ProjectQueue[0].NewFramework == "Test framework" && owner.Limits == 0 && owner.ProjectQueue[0].Price == 60 &&
            owner.Money == 78490000 && p.Type.Designs == 1 && owner.Releases.Count == 0, "Bad or duplicate sequel, cost or timing");
        WriteDictionary data = new WriteDictionary();
        council.Save(data);
        council.Load(data);
        council.Start(game, Date(3));
        Check(!Report().Contains("opportunity\t") && Report().Contains("project\t2\t") &&
            Report().Contains("financial\t2\t-10000\t2"), "Queue or interval not retained");
        owner.Releases.Add(owner.ProjectQueue[0]);
        owner.ProjectQueue.Clear();
        council.Stop("Test");
        council.Start(game, Date(3));
        Check(!Report().Contains("opportunity\t"), "Offered parallel duplicate category");
        owner.Releases.Clear();
        council.Stop("Test");
        council.Start(game, Date(3));
        Finish(3, owner.ID, Order("develop", 1, 0));
        Check(owner.ProjectQueue.Count == 1 && owner.ProjectQueue[0].Name == "Fresh" && owner.ProjectQueue[0].SequelTo == null,
            "New market entry was not a new IP");
    }

    void DevelopmentEligibility()
    {
        SimulatedCompany owner = Rival(2, 80);
        SoftwareType editor = Catalog(owner, "3D Editor").Type;
        editor.OSSpecific = true;
        SpecFeature graphics = new SpecFeature { Spec = "3D" };
        SpecFeature system = new SpecFeature { Spec = "System", Dependencies = null };
        editor.Features.Add("3D graphics", graphics);
        editor.Features.Add("System", system);
        SoftwareType os = new SoftwareType { Name = "Operating System" };
        os.Features.Add("3D rendering", new SpecFeature { Spec = "3D", Optional = true });
        os.Features.Add("System", system);
        SoftwareCategory computer = new SoftwareCategory { Name = "Computer", Hidden = true };
        os.Categories.Add(computer.Name, computer);
        game.simulation.SoftwareTypes.Add(os.Name, os);
        SoftwareProduct basic = new SoftwareProduct { Type = os, Category = computer, DevCompany = game.MyCompany,
            Release = Date(0), Features = new FeatureBase[] { system, new FeatureBase { Spec = "3D" } } };
        basic.TechLevels.Add("3D", new TechLevel());
        SoftwareProduct capable = new SoftwareProduct { Type = os, DevCompany = game.MyCompany,
            Category = new SoftwareCategory { Name = "Console" }, Release = Date(0), Features = new FeatureBase[] { system, graphics } };
        game.simulation.Products.Add(basic);
        game.simulation.Products.Add(capable);
        Start();
        Check(!Report().Contains("opportunity\t") && Report().Contains("market\t") && Report().Contains("release\t"),
            "Console, tech level or ordinary feature counted as Computer 3D support");
        capable.Category = computer;
        capable.RealQuality = 2;
        capable.Sequel = basic;
        council.Begin(game, Date(1));
        Check(!Report().Contains("opportunity\t"), "Offered superseded OS");
        capable.Sequel = null;
        capable.Release.Year -= 5;
        council.Begin(game, Date(2));
        Check(!Report().Contains("opportunity\t"), "Old capable OS bypassed recent OS pool");
        basic.Price = 200;
        council.Begin(game, Date(3));
        Check(Accepts(owner.ID, Order("develop", 1, 0)) && Accepts(owner.ID, Order("develop", 3, 0)),
            "Missing fallback pool or valid sequel");
        basic.Price = 100;
        capable.Release = Date(0);
        capable.RealQuality = .5;
        council.Begin(game, Date(4));
        Check(!Report().Contains("opportunity\t"), "Ignored higher-ranked incompatible system");
        FeatureBase[] original = basic.Features;
        basic.Features = null;
        council.Stop("Test");
        council.Start(game, Date(4));
        Check(Report().Contains("opportunity\t"), "Treated incomplete OS data as proof of incompatibility");
        basic.Features = original;
        graphics.Optional = true;
        council.Begin(game, Date(5));
        Check(Report().Contains("opportunity\t"), "Required optional OS support");
        graphics.Optional = false;
        capable.RealQuality = 2;
        graphics.Dependencies = new string[] { "Tool" };
        graphics.Unlock = 95;
        graphics.CategoryOnly = true;
        council.Stop("Test");
        council.Start(game, Date(5));
        Check(Report().Contains("opportunity\t"), "Blocked a tech-gated category override on a missing tool");
        graphics.CategoryOnly = false;
        graphics.Unlock = null;
        SoftwareProduct tool = new SoftwareProduct { Type = new SoftwareType { Name = "Tool" }, Category = computer,
            InHouse = true, DevCompany = game.MyCompany, Release = Date(0) };
        tool.TechLevels.Add("3D", new TechLevel());
        game.simulation.Products.Add(tool);
        council.Begin(game, Date(6));
        Check(!Report().Contains("opportunity\t"), "Offered another company's in-house tool");
        tool.DevCompany = owner;
        council.Begin(game, Date(7));
        Check(Report().Contains("opportunity\t"), "Ignored owner's in-house tool");
        Check(owner.NeedChoices == 0 && owner.OSChoices == 0 && editor.Designs == 0 && editor.ValidSpecChecks == 0 &&
            game.simulation.Random.Next() == new System.Random(0).Next(), "Preview ran mutable or random design helpers");
        tool.DevCompany = game.MyCompany;
        owner.SelectedOS = new SoftwareProduct[] { capable };
        Decision missing = Finish(7, owner.ID, Order("develop", 1, 0));
        Check(missing.Status == "rejected" && missing.Result.Contains("tool unavailable: Tool") && editor.Designs == 0,
            "Lost the game's missing-tool reason");
        graphics.Dependencies = new string[0];
        council.Begin(game, Date(8));
        owner.SelectedOS = new SoftwareProduct[] { capable, basic };
        Decision failed = Finish(8, owner.ID, Order("develop", 1, 0));
        Check(failed.Status == "rejected" && failed.Result.Contains("lack shared 3D support") &&
            council.History[0].Contains(failed.Result) && owner.ProjectQueue.Count == 0 && owner.Money == 80000000 &&
            owner.OSChoices == 2 && editor.Designs == 1, "Missing native mixed-OS rejection or charged for failure");
        council.Begin(game, Date(9));
        Check(ReadField(Continuity()[6]).Contains("lack shared 3D support"), "Executive lost rejection reason next month");
        owner.SelectedOS = new SoftwareProduct[] { capable };
        Check(Finish(9, owner.ID, Order("develop", 1, 0)).Status == "applied" && owner.ProjectQueue.Count == 1 &&
            owner.Money == 79990000 && owner.OSChoices == 3, "Viable 3D Editor blocked or retried");
    }

    void ProductProtections()
    {
        SimulatedCompany owner = Rival(2, 80);
        SimulatedCompany other = Rival(3, 10);
        other.Compatible = false;
        SoftwareProduct p = Catalog(owner);
        Start();
        Check(!Accepts(other.ID, Order("develop", 1, 0)) && !Accepts(other.ID, Order("reprice", 2, 9000)),
            "Cross-executive order");
        council.Stop("Test");
        Start();
        p.Price = 90;
        Finish(0, owner.ID, Order("reprice", 2, 8500));
        Check(p.PriceChanges == 0, "Changed a stale price");
        council.Begin(game, Date(1));
        p.DevCompany = game.MyCompany;
        Finish(1, owner.ID, Order("reprice", 2, 8500));
        Check(p.PriceChanges == 0, "Repriced newly transferred IP");
        p.DevCompany = owner;
        council.Begin(game, Date(2));
        p.HasSequel = true;
        Finish(2, owner.ID, Order("develop", 3, 0));
        Check(owner.ProjectQueue.Count == 0, "Duplicated sequel");
        p.HasSequel = false;
        p.Type.OSSpecific = true;
        council.Begin(game, Date(3));
        Check(!Report().Contains("opportunity\t"), "Offered OS-specific project with no OS");
        council.Stop("Test");
        p.Type.OSSpecific = false;
        council.Start(game, Date(3));
        p.Type.OSSpecific = true;
        Check(Finish(3, owner.ID, Order("develop", 1, 0)).Result.Contains("no operating system selected"),
            "Missing native OS check");
        p.Type.OSSpecific = false;
        p.Type.Required = new string[] { "Unavailable tool" };
        council.Begin(game, Date(4));
        Check(Finish(4, owner.ID, Order("develop", 3, 0)).Result.Contains("unavailable tool"), "Missing tool rejection");
        Check(owner.ProjectQueue.Count == 0 && owner.Money == 80000000, "Missing prerequisites still charged premarketing");
        p.Category.UnlockYear = 100;
        council.Begin(game, Date(5));
        Check(!Report().Contains("market\t"), "Offered locked category");
        council.Stop("Test");
        p.Category.UnlockYear = 0;
        p.Category.Hidden = true;
        council.Start(game, Date(5));
        Check(!Report().Contains("market\t"), "Offered hidden market");
        council.Stop("Test");
        p.Category.Hidden = false;
        p.Category.Hardware = true;
        council.Start(game, Date(5));
        Check(!Report().Contains("opportunity\t") && Report().Contains("release\t2\t0\t"), "Hardware was editable");
        p.Category.Hardware = false;
        p.Publishing = new object();
        council.Stop("Test");
        council.Start(game, Date(5));
        Check(Report().Contains("release\t2\t0\t") && !Accepts(owner.ID, Order("develop", 2, 0)), "Publisher restrictions");
        p.Publishing = null;
        p.DesignerOwned = true;
        p.LeadDesigner = owner.LeadDesigner;
        council.Stop("Test");
        council.Start(game, Date(5));
        Check(Accepts(owner.ID, Order("develop", 3, 0)), "Blocked designer's own sequel");
        p.LeadDesigner = other.LeadDesigner;
        p.Type.Required = new string[0];
        Finish(5, owner.ID, Order("develop", 3, 0));
        Check(owner.ProjectQueue.Count == 0 && owner.Money == 80000000, "Designer-owned IP bypass");
        council.Begin(game, Date(6));
        Check(!Accepts(owner.ID, Order("develop", 3, 0)), "Offered another designer's IP");
        owner.RejectConstructor = true;
        Check(Finish(6, owner.ID, Order("develop", 1, 0)).Result.Contains("could not be queued"), "Missing queue rejection");
        Check(owner.ProjectQueue.Count == 0 && owner.Money == 80000000, "Failed project retained marketing spend");
        p.DesignerOwned = false;
        p.Traded = true;
        council.Stop("Test");
        council.Start(game, Date(7));
        Check(Report().Contains("release\t2\t0\t") && !Accepts(owner.ID, Order("develop", 2, 0)), "Offered traded IP");
        owner.RejectConstructor = false;
        Check(Finish(7, owner.ID, Order("develop", 1, 0)).Status == "applied" && owner.ProjectQueue[0].Historical &&
            owner.ProjectQueue[0].SequelTo == null && owner.FirstLaunch, "Bought IP blocked or bypassed first launch");
    }
}
