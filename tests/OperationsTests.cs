using System;
using System.Collections.Generic;
using QoLInc;
using Map = System.Collections.Generic.Dictionary<string, object>;

partial class IntrigueTests
{
    uint Target(string tag)
    {
        foreach (string row in Report().Split('\n'))
        {
            string[] fields = row.Split('\t');
            if (fields[0] == tag && fields[2] != "0") return UInt32.Parse(fields[2]);
        }
        return 0;
    }

    void EconomicContext()
    {
        SimulatedCompany owner = Rival(2, 1);
        SoftwareProduct p = Catalog(owner);
        p.Release = Date(11);
        Check(!ExecutiveEconomics.ChangesPrice(100000.03125, 10000003) &&
            !ExecutiveEconomics.ChangesPrice(900000, 90000001), "Accepted unchanged or unrepresentable game cents");
        p.Price = 81.62386f;
        p.Sum = 30000;
        p.Loss = 34000;
        p.Digital.AddRange(new int[] { 70, 55, 1000 });
        p.Physical.AddRange(new int[] { 9, 0, 900 });
        owner.Cashflow["Balance"] = new List<float> { 1250000, 1000000 };
        council.Start(game, Date(13));
        Briefing b = Briefing.Build(Report())[owner.ID];
        Map view = (Map)ExecutiveEconomics.ForModel(b.Opening);
        Map financial = (Map)view["financial"], summary = (Map)view["overview"];
        Map release = (Map)((List<object>)summary["releases"])[0];
        Check((double)release["price"] == 81.62 && (double)release["minPrice"] == 65.3 && (double)release["maxPrice"] == 97.94 &&
            !release.ContainsKey("minimum") && !release.ContainsKey("maximum"), "Prices mix dollars and cents");
        Check((double)release["lastMonthUnits"] == 55 && (double)release["priorMonthUnits"] == 79 &&
            (double)release["lifetimeProfit"] == -4000, "Included a partial month, lost December or confused profit with sales");
        Check((double)financial["lastMonthCashChange"] == -250000 && (double)financial["monthsAtLastCashBurn"] == 4,
            "Bad runway or balance change");
        List<object> projects = (List<object>)summary["opportunities"];
        Check(projects.Count == 2 && (string)((Map)projects[0])["projectType"] == "new IP" &&
            (string)((Map)projects[1])["projectType"] == "sequel", "Unknown project type");
        Check(!Accepts(owner.ID, Order("reprice", 2, 8162)), "Accepted a fractional-cent adjustment");
        Decision repriced = Finish(13, owner.ID, Order("reprice", 2, 8512));
        Check(repriced.Result.Contains("$81.62 → $85.12"), "Receipt lost cents or direction");
        p.SubscriptionBased = true;
        Check(ExecutiveEconomics.Units(p, Date(12), 1) == 70 && ExecutiveEconomics.Units(p, Date(12), 2) == null &&
            ExecutiveEconomics.Units(p, Date(15), 1) == null, "Subscribers counted as sales or missing month invented");
        SimulatedCompany.ProductPrototype active = ActiveProject(owner, p);
        owner.Cashflow["Balance"].Add(2000000);
        council.Begin(game, Date(14));
        b = Briefing.Build(Report())[owner.ID];
        Map project = (Map)((List<object>)b.Opening["projects"])[0];
        Check((double)project["estimatedMonthlyCost"] == 16000 && !((Map)b.Opening["financial"]).ContainsKey("monthsAtLastCashBurn"),
            "Wrong monthly run-rate or gain shown as burn");
        active.Deal = true;
        Check(ExecutiveEconomics.MonthlyCost(owner, active) == null, "External deal presented as ordinary payroll");
    }

    void AccountsAndCampaigns()
    {
        SimulatedCompany owner = Rival(2, 1);
        SoftwareProduct p = Catalog(owner);
        p.Awareness = 10;
        p.Marketing = 5;
        owner.Cashflow["Sales"] = new List<float> { 300, 200, 0 };
        owner.Cashflow["Salaries"] = new List<float> { -55, -66 };
        owner.Cashflow["Intercompany"] = new List<float> { 5000000 };
        owner.Cashflow["Bills"] = new List<float>();
        Start();
        string report = Report();
        Check(report.Contains("ledger\t2\t" + Meeting.Encode("Sales") + "\t0\t200\t2") &&
            report.Contains("ledger\t2\t" + Meeting.Encode("Salaries") + "\t-66\t-55\t2") &&
            report.Contains("ledger\t2\t" + Meeting.Encode("Intercompany") + "\t5000000\t0\t1") &&
            !report.Contains(Meeting.Encode("Bills")), "Missing, unsigned or fabricated accounts");
        uint target = Target("campaign");
        Map promote = Order("promote", target, 7000);
        Check(Accepts(owner.ID, Order("promote", target, 59500)) && !Accepts(owner.ID, Order("promote", target, 59501)) &&
            !Accepts(owner.ID, Order("promote", target, 0)) && !Accepts(owner.ID, Order("delay", target, 1)),
            "Campaign ignored pending effort, bounds or target type");
        Check(p.Marketing == 5 && p.Expense == 0 && owner.Money == 1000000, "Campaign preview spent cash");
        owner.Money = 60000;
        Finish(0, owner.ID, promote);
        owner.Money = 1000000;
        council.Begin(game, Date(1));
        p.Marketing = 6;
        Finish(1, owner.ID, promote);
        Check(p.Expense == 0 && p.Marketing == 6, "Overspent or used stale awareness");
        council.Begin(game, Date(2));
        Meeting meeting = council.Pending;
        Finish(2, owner.ID, promote);
        Check(council.Finish(game, Date(2), meeting, owner.ID, promote, null) == null, "Replayed promotion");
        Check(p.Expense == 7000 && p.Marketing == 16 && p.Awareness == 10 && owner.Money == 993000,
            "Promotion must pay once, post loss and queue effort");
        council.Begin(game, Date(3));
        HUD.Instance.dealWindow.Active.Add(new WorkDeal { WorkItem = new MarketingPlan { TargetProduct = p } });
        Finish(3, owner.ID, promote);
        HUD.Instance.dealWindow.Active.Clear();
        Check(p.Expense == 7000, "Double-funded an outsourced campaign");
        p.Publishing = new object();
        council.Begin(game, Date(4));
        Check(Target("campaign") == 0, "Promoted publisher deal");
    }

    SimulatedCompany.ProductPrototype ActiveProject(SimulatedCompany company, SoftwareProduct product)
    {
        SimulatedCompany.ProductPrototype project = new SimulatedCompany.ProductPrototype("Echo II", product.Type,
            product.Category, null, null, 1, 1, 1, 1, 60, false, new double[] { 1 }, company, false, 1, product,
            new FeatureBase[] { new FeatureBase() }, null, 10000, null, null);
        project.DevStarted = true;
        project.DevStart = Date(0);
        project.ReleaseDate = Date(11);
        project.DevTimeLeft = 4;
        company.Releases.Add(project);
        return project;
    }

    void ReleaseControl()
    {
        SimulatedCompany owner = Rival(2, 80);
        SimulatedCompany.ProductPrototype project = ActiveProject(owner, Catalog(owner));
        Start();
        uint target = Target("launch");
        Map delay = Order("delay", target, 3);
        Map release = Order("release", target, 0);
        Check(!Accepts(owner.ID, release) && !Accepts(owner.ID, Order("delay", target, 4)) &&
            !Accepts(owner.ID, Order("delay", target, 0)) && Accepts(owner.ID, delay), "Launch bounds");
        Finish(0, owner.ID, delay);
        Check(project.ReleaseDate.ToInt() == Date(14).ToInt() && project.DevTimeLeft == 4, "Delay reset work or missed year boundary");
        council.Begin(game, Date(1));
        Check(Accepts(owner.ID, release), "No release option");
        project.Deal = true;
        Finish(1, owner.ID, release);
        project.Deal = false;
        project.PrintDeal = true;
        council.Begin(game, Date(2));
        Check(Target("launch") == 0 && project.ReleaseDate.ToInt() == Date(14).ToInt(), "Broke deal commitment");
        Finish(2, owner.ID, Order("hold", 0, 0));
        project.PrintDeal = false;
        council.Begin(game, Date(3));
        project.ReleaseDate = Date(12);
        Finish(3, owner.ID, release);
        Check(project.ReleaseDate.ToInt() == Date(12).ToInt(), "Overwrote newer launch date");
        council.Begin(game, Date(4));
        Finish(4, owner.ID, release);
        Check(project.ReleaseDate.ToInt() == Date(4).ToInt() && project.DevTimeLeft == 4 && owner.Releases.Contains(project) &&
            !project.Released && owner.Products.Count == 1, "Release bypassed vanilla execution");
    }

    void Unlock(SimulatedCompany company, SoftwareType type)
    {
        company.Type.Supported = new SoftwareType[] { type };
        game.Unlocked = new string[] { "Audio", "System" };
        foreach (string spec in game.Unlocked)
        {
            type.Features[spec] = new FeatureBase { Spec = spec };
            game.simulation.TechLevels[spec] = new List<TechLevel> { new TechLevel { Year = 89 } };
            game.simulation.TechComplexity[spec] = 12;
        }
    }

    void Research()
    {
        SimulatedCompany owner = Rival(2, 5);
        Unlock(owner, Catalog(owner).Type);
        game.simulation.Researchers = 4;
        Start();
        Check(Target("research") == 0, "Exceeded research competition cap");
        council.Stop("Test");
        game.simulation.Researchers = 3;
        game.Unlocked = new string[] { "Audio" };
        Start();
        Map research = Order("research", Target("research"), 0);
        Check(Accepts(owner.ID, research) && owner.SpecResearch == null && !Report().Contains(Meeting.Encode("System")), "Research preview");
        game.simulation.TechLevels["Audio"][0].Year = 90;
        Finish(0, owner.ID, research);
        Check(owner.SpecResearch == null, "Duplicate research year");
        game.simulation.TechLevels["Audio"][0].Year = 89;
        council.Begin(game, Date(1));
        Finish(1, owner.ID, research);
        SimulatedCompany.TechResearch current = owner.SpecResearch;
        Check(current.Spec == "Audio" && current.Year == 90 && current.ETA.ToInt() == Date(10).ToInt() &&
            owner.Money == 5000000 && game.simulation.TechLevels["Audio"].Count == 1, "Research granted instantly or wrong duration");
        game.Unlocked = new string[] { "Audio", "System" };
        council.Begin(game, Date(2));
        Check(Report().Contains("research\t2\t0\t" + Meeting.Encode("Audio")) && Accepts(owner.ID, research), "No progress or alternative");
        current.Patent = new TechLevel();
        Finish(2, owner.ID, research);
        council.Begin(game, Date(3));
        Check(owner.SpecResearch == current && Target("research") == 0, "Replaced patent");
        current.Patent = null;
        Finish(3, owner.ID, Order("hold", 0, 0));
        council.Begin(game, Date(4));
        Finish(4, owner.ID, research);
        Check(owner.SpecResearch.Spec == "System" && owner.SpecResearch.ETA.ToInt() == Date(13).ToInt(), "Research redirect kept progress");
    }

    Employee FreeAgent(SimulatedCompany company, SoftwareType type)
    {
        MarketSimulation.Active = game.simulation;
        company.LeadDesigner.MyEmployer = company;
        company.Type.Supported = new SoftwareType[] { type };
        Employee free = new Employee { Name = "Successor", Market = game.simulation, PreviousEmployment = true, Creativity = .95f };
        free.LeadSpecializationFix[type.Name] = 1;
        game.simulation.FreeLeads.Add(free);
        return free;
    }

    void HiringPoolChanges()
    {
        SimulatedCompany owner = Rival(2, 5);
        SoftwareType type = Catalog(owner).Type;
        Employee first = FreeAgent(owner, type);
        Employee second = FreeAgent(owner, type);
        first.LeadSpecializationFix.Clear();
        Start();
        Map order = Order("appoint", Target("candidate"), 0);
        Check(Accepts(owner.ID, order), "No qualified second candidate");
        first.LeadSpecializationFix[type.Name] = 1;
        Finish(0, owner.ID, order);
        Check(!owner.Searched, "Substituted newly qualified first candidate");
        council.Begin(game, Date(1));
        owner.Money = 50000;
        Finish(1, owner.ID, order);
        Check(!owner.Searched && first.MyEmployer == null && second.MyEmployer == null, "Fell through native hiring budget");
        owner.Money = 5000000;
        first.CreativityKnown = 0;
        council.Begin(game, Date(2));
        Finish(2, owner.ID, order);
        Check(owner.LeadDesigner == second && first.MyEmployer == null, "Wrong free agent hired");
    }

    void Succession()
    {
        SimulatedCompany owner = Rival(2, 5);
        Employee incumbent = owner.LeadDesigner;
        Employee free = FreeAgent(owner, Catalog(owner).Type);
        incumbent.Handshake = true;
        Start();
        Check(Target("candidate") == 0, "Ignored protected incumbent");
        council.Stop("Test");
        incumbent.Handshake = false;
        Start();
        Map order = Order("appoint", Target("candidate"), 0);
        Check(Accepts(owner.ID, order) && free.UpfrontDemand == 0 && free.MyEmployer == null && owner.Money == 5000000, "Hiring preview");
        free.MyEmployer = game.MyCompany;
        Finish(0, owner.ID, order);
        Check(owner.LeadDesigner == incumbent && !incumbent.Dismissed, "Poached player employee");
        free.MyEmployer = null;
        council.Begin(game, Date(1));
        free.Salary = 6000;
        Finish(1, owner.ID, order);
        Check(owner.LeadDesigner == incumbent && owner.Money == 5000000, "Paid changed salary");
        council.Begin(game, Date(2));
        game.MyCompany.LeadBidHappening = true;
        Finish(2, owner.ID, order);
        council.Begin(game, Date(3));
        Check(!owner.Searched && Target("candidate") == 0, "Overlapped an active bid for player staff");
        Finish(3, owner.ID, Order("hold", 0, 0));
        game.MyCompany.LeadBidHappening = false;
        council.Begin(game, Date(4));
        game.simulation.FreeLeads.Clear();
        Finish(4, owner.ID, order);
        Check(!owner.Searched, "Fell through to poaching after a candidate left");
        game.simulation.FreeLeads.Add(free);
        council.Begin(game, Date(5));
        Finish(5, owner.ID, order);
        Check(owner.Searched && owner.LeadDesigner == free && free.MyEmployer == owner && incumbent.Dismissed && incumbent.Cleaned &&
            incumbent.MyEmployer == null && !game.simulation.FreeLeads.Contains(free) && owner.Money == 4918000,
            "Bad succession or hiring cost");
        Check(council.Enabled() && council.Pending == null,
            "Appointment dropped the company or issued a second turn");
        council.Begin(game, Date(6));
        Executive successor = council.Pending.Actor(owner.ID);
        Check(successor.Lead == free && council.RecordFor(successor).Minute == "" && !Report().Contains("continuity\t"),
            "Appointed lead inherited personal memory");
        Check(Finish(6, owner.ID, Order("hold", 0, 0)).Status == "held", "Appointed executive could not act");
    }
}
