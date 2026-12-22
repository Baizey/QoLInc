using System;
using System.Collections.Generic;
using QoLInc;

partial class IntrigueTests
{
    int Target(string tag)
    {
        foreach (string row in Report().Split('\n'))
        {
            string[] fields = row.Split('\t');
            if (fields[0] == tag && fields[2] != "0") return Int32.Parse(fields[2]);
        }
        return 0;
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
        Start(owner);
        string report = Report();
        Check(report.Contains("ledger\t2\t" + Meeting.Encode("Sales") + "\t0\t200\t2") &&
            report.Contains("ledger\t2\t" + Meeting.Encode("Salaries") + "\t-66\t-55\t2") &&
            report.Contains("ledger\t2\t" + Meeting.Encode("Intercompany") + "\t5000000\t0\t1") &&
            !report.Contains(Meeting.Encode("Bills")), "Missing, unsigned or fabricated accounts");
        int target = Target("campaign");
        string promote = "2 promote " + target + " ";
        Check(Accepts(promote + 59500) && !Accepts(promote + 59501) && !Accepts(promote + 0) &&
            !Accepts("2 delay " + target + " 1"), "Campaign ignored pending effort, bounds or target type");
        Check(p.Marketing == 5 && p.Expense == 0 && owner.Money == 1000000, "Campaign preview spent cash");
        owner.Money = 60000;
        council.Receive(game, Date(0), Reply(Order(promote + 7000)));
        owner.Money = 1000000;
        council.Begin(game, Date(1));
        p.Marketing = 6;
        council.Receive(game, Date(1), Reply(Order(promote + 7000)));
        Check(p.Expense == 0 && p.Marketing == 6, "Overspent or used stale awareness");
        council.Begin(game, Date(2));
        string reply = Reply(Order(promote + 7000));
        council.Receive(game, Date(2), reply);
        council.Receive(game, Date(2), reply);
        Check(p.Expense == 7000 && p.Marketing == 16 && p.Awareness == 10 && owner.Money == 993000,
            "Promotion must pay once, post loss and queue effort");
        council.Begin(game, Date(3));
        HUD.Instance.dealWindow.Active.Add(new WorkDeal { WorkItem = new MarketingPlan { TargetProduct = p } });
        council.Receive(game, Date(3), Reply(Order(promote + 7000)));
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
        Start(owner);
        int target = Target("launch");
        string delay = "2 delay " + target + " ";
        string release = "2 release " + target + " 0";
        Check(!Accepts(release) && !Accepts(delay + 4) && !Accepts(delay + 0) && Accepts(delay + 3), "Launch bounds");
        council.Receive(game, Date(0), Reply(Order(delay + 3)));
        Check(project.ReleaseDate.ToInt() == Date(14).ToInt() && project.DevTimeLeft == 4, "Delay reset work or missed year boundary");
        council.Begin(game, Date(1));
        Check(Accepts(release), "No release option");
        project.Deal = true;
        council.Receive(game, Date(1), Reply(Order(release)));
        project.Deal = false;
        project.PrintDeal = true;
        council.Begin(game, Date(2));
        Check(Target("launch") == 0 && project.ReleaseDate.ToInt() == Date(14).ToInt(), "Broke deal commitment");
        council.Receive(game, Date(2), Reply(Order("2 hold 0 0")));
        project.PrintDeal = false;
        council.Begin(game, Date(3));
        project.ReleaseDate = Date(12);
        council.Receive(game, Date(3), Reply(Order(release)));
        Check(project.ReleaseDate.ToInt() == Date(12).ToInt(), "Overwrote newer launch date");
        council.Begin(game, Date(4));
        council.Receive(game, Date(4), Reply(Order(release)));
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
        Start(owner);
        Check(Target("research") == 0, "Exceeded research competition cap");
        council.Stop("Test");
        game.simulation.Researchers = 3;
        game.Unlocked = new string[] { "Audio" };
        Start(owner);
        string research = "2 research " + Target("research") + " 0";
        Check(Accepts(research) && owner.SpecResearch == null && !Report().Contains(Meeting.Encode("System")), "Research preview");
        game.simulation.TechLevels["Audio"][0].Year = 90;
        council.Receive(game, Date(0), Reply(Order(research)));
        Check(owner.SpecResearch == null, "Duplicate research year");
        game.simulation.TechLevels["Audio"][0].Year = 89;
        council.Begin(game, Date(1));
        council.Receive(game, Date(1), Reply(Order(research)));
        SimulatedCompany.TechResearch current = owner.SpecResearch;
        Check(current.Spec == "Audio" && current.Year == 90 && current.ETA.ToInt() == Date(10).ToInt() &&
            owner.Money == 5000000 && game.simulation.TechLevels["Audio"].Count == 1, "Research granted instantly or wrong duration");
        game.Unlocked = new string[] { "Audio", "System" };
        council.Begin(game, Date(2));
        Check(Report().Contains("research\t2\t0\t" + Meeting.Encode("Audio")) && Accepts(research), "No progress or alternative");
        current.Patent = new TechLevel();
        council.Receive(game, Date(2), Reply(Order(research)));
        council.Begin(game, Date(3));
        Check(owner.SpecResearch == current && Target("research") == 0, "Replaced patent");
        current.Patent = null;
        council.Receive(game, Date(3), Reply(Order("2 hold 0 0")));
        council.Begin(game, Date(4));
        council.Receive(game, Date(4), Reply(Order(research)));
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
        Start(owner);
        string order = "2 appoint " + Target("candidate") + " 0";
        Check(Accepts(order), "No qualified second candidate");
        first.LeadSpecializationFix[type.Name] = 1;
        council.Receive(game, Date(0), Reply(Order(order)));
        Check(!owner.Searched, "Substituted newly qualified first candidate");
        council.Begin(game, Date(1));
        owner.Money = 50000;
        council.Receive(game, Date(1), Reply(Order(order)));
        Check(!owner.Searched && first.MyEmployer == null && second.MyEmployer == null, "Fell through native hiring budget");
        owner.Money = 5000000;
        first.CreativityKnown = 0;
        council.Begin(game, Date(2));
        council.Receive(game, Date(2), Reply(Order(order)));
        Check(owner.LeadDesigner == second && first.MyEmployer == null, "Wrong free agent hired");
    }

    void Succession()
    {
        SimulatedCompany owner = Rival(2, 5);
        Employee incumbent = owner.LeadDesigner;
        Employee free = FreeAgent(owner, Catalog(owner).Type);
        incumbent.Handshake = true;
        Start(owner);
        Check(Target("candidate") == 0, "Ignored protected incumbent");
        council.Stop("Test");
        incumbent.Handshake = false;
        Start(owner);
        string order = "2 appoint " + Target("candidate") + " 0";
        Check(Accepts(order) && free.UpfrontDemand == 0 && free.MyEmployer == null && owner.Money == 5000000, "Hiring preview");
        free.MyEmployer = game.MyCompany;
        council.Receive(game, Date(0), Reply(Order(order)));
        Check(owner.LeadDesigner == incumbent && !incumbent.Dismissed, "Poached player employee");
        free.MyEmployer = null;
        council.Begin(game, Date(1));
        free.Salary = 6000;
        council.Receive(game, Date(1), Reply(Order(order)));
        Check(owner.LeadDesigner == incumbent && owner.Money == 5000000, "Paid changed salary");
        council.Begin(game, Date(2));
        game.MyCompany.LeadBidHappening = true;
        council.Receive(game, Date(2), Reply(Order(order)));
        council.Begin(game, Date(3));
        Check(!owner.Searched && Target("candidate") == 0, "Overlapped an active bid for player staff");
        council.Receive(game, Date(3), Reply(Order("2 hold 0 0")));
        game.MyCompany.LeadBidHappening = false;
        council.Begin(game, Date(4));
        game.simulation.FreeLeads.Clear();
        council.Receive(game, Date(4), Reply(Order(order)));
        Check(!owner.Searched, "Fell through to poaching after a candidate left");
        game.simulation.FreeLeads.Add(free);
        council.Begin(game, Date(5));
        council.Receive(game, Date(5), Reply(Order(order)));
        Check(owner.Searched && owner.LeadDesigner == free && free.MyEmployer == owner && incumbent.Dismissed && incumbent.Cleaned &&
            incumbent.MyEmployer == null && !game.simulation.FreeLeads.Contains(free) && owner.Money == 4918000,
            "Bad succession or hiring cost");
        Check(!council.Enabled() && council.Selected.Count == 0 && council.RecordFor(RivalCouncil.Executives(game)[0]).Minute == "",
            "Inherited Codex consent or memory");
    }
}
