using System;
using QoLInc;
using Map = System.Collections.Generic.Dictionary<string, object>;

partial class IntrigueTests
{
    readonly GameSettings game = new GameSettings { MyCompany = new Company { ID = 1, Name = "Inc Inc", Player = true } };
    readonly RivalCouncil council = new RivalCouncil();
    const int January = 90 * 12;

    static void Check(bool success, string failure)
    {
        if (!success) throw new Exception(failure);
    }

    static SDateTime Date(int month) { return new SDateTime(0, 0, 0, month % 12, 90 + month / 12); }

    SimulatedCompany Rival(uint id, double millions, params string[] traits)
    {
        SimulatedCompany firm = new SimulatedCompany { ID = id, Name = "Firm " + id, Money = millions * 1000000, Fans = id * 10000,
            LeadDesigner = new Employee { Name = "Lead " + id, PersonalityTraits = traits } };
        game.simulation.Companies.Add(id, firm);
        return firm;
    }

    DistributionPlatform Store(Company owner, float cut, float share)
    {
        owner.Distribution = new DistributionPlatform { Owner = owner, Cut = cut, MarketShare = share,
            Software = new SoftwareProduct { Name = "Shop " + owner.ID } };
        game.simulation.DistributionPlatforms.Add(owner.Distribution);
        return owner.Distribution;
    }

    static NewStock Stake(Company issuer, Company owner, uint shares)
    {
        NewStock block = new NewStock { Seller = issuer, Buyer = owner, Shares = shares };
        issuer.NewStock.Add(block);
        return block;
    }

    void Start(params SimulatedCompany[] people)
    {
        foreach (SimulatedCompany person in people) council.Selected[person] = person.LeadDesigner;
        council.Start(game, Date(0));
    }

    void Consent()
    {
        SimulatedCompany firm = Rival(2, 400, "Cocky", "Stubborn");
        DistributionPlatform shop = Store(firm, .15f, .16f);
        WriteDictionary data = new WriteDictionary();
        council.Save(data);
        Check(data.Count == 0, "Wrote unused mod state");
        data["IntrigueEnabled"] = true;
        council.Load(data);
        council.Begin(game, Date(0));
        Check(!council.Enabled() && council.Pending == null, "Legacy toggle granted consent");
        Start();
        Check(council.Pending == null, "Started with nobody selected");
        Start(firm);
        Meeting stopped = council.Pending;
        Map cut = Order("cut", 0, 1300);
        council.Stop("Off");
        Check(!council.Enabled() && council.Pending == null && council.Selected.ContainsKey(firm), "Stop changed the draft");
        Check(council.Finish(game, Date(0), stopped, firm.ID, cut, null) == null &&
            shop.Changes == 0 && council.History.Count == 0, "Applied after stopping");
        council.Start(game, Date(0));
        Meeting current = council.Pending;
        Check(current != stopped && current.Id != stopped.Id && current.Month == January &&
            council.Finish(game, Date(0), stopped, firm.ID, cut, null) == null && shop.Changes == 0,
            "Accepted a replay from a previous meeting");
        Check(Finish(0, firm.ID, cut).Status == "applied", "Did not apply cut");
        Check(council.Finish(game, Date(0), current, firm.ID, cut, null) == null, "Replayed completed meeting");
        council.Begin(game, Date(0));
        Check(shop.Changes == 1 && shop.Cut == .13f && council.Pending == null, "Wrong market effect or replay");
        council.Save(data);
        RivalCouncil loaded = new RivalCouncil();
        loaded.Load(data);
        Check(loaded.Selected.Count == 0 && !loaded.Enabled() && loaded.History.Count == 1, "Resumed automatically");
        Check(loaded.RecordFor(RivalCouncil.Executives(game)[0]).Minute.Contains("grow"), "No board memory");
        firm.LeadDesigner = new Employee { Name = "Successor" };
        Check(loaded.RecordFor(RivalCouncil.Executives(game)[0]).Minute == "", "Successor inherited personal notes");
        loaded.Selected.Add(firm, firm.LeadDesigner);
        loaded.Start(game, Date(0));
        Check(loaded.Pending == null, "Replayed after reload");
        loaded.Begin(game, Date(1));
        Check(loaded.Pending != null, "Next meeting blocked");
    }

    void Reject()
    {
        SimulatedCompany firm = Rival(2, 200);
        DistributionPlatform shop = Store(firm, .15f, .25f);
        Start(firm);
        Map valid = Order("cut", 0, 1400);
        Check(!Accepts(game.MyCompany.ID, valid) &&
            council.Finish(game, Date(0), council.Pending, game.MyCompany.ID, valid, null) == null &&
            council.Pending.Completed.Count == 0, "Accepted order for nonparticipant");
        Map malformed = Order("cut", 0, 1400);
        malformed["amount"] = -1;
        Check(!Accepts(firm.ID, malformed), "Accepted signed amount");
        malformed["amount"] = 1400u;
        malformed["actor"] = game.MyCompany.ID;
        Check(!Accepts(firm.ID, malformed), "Accepted extra actor field");
        foreach (Map order in new Map[] { Order("cut", 0, 1299), Order("cut", 0, 1701), Order("sell", 0, 1400),
            Order("buy", 1, 1), Order("cut", 0, UInt32.MaxValue), Order("hold", 1, 0), Order("hold", 0, 1) })
            Check(!Accepts(firm.ID, order), "Accepted invalid order");
        Check(council.Finish(game, Date(1), council.Pending, firm.ID, valid, null) == null && shop.Changes == 0,
            "Applied in a later month");
        council.Stop("Test");
        Start(firm);
        game.IsNetworkMode = true;
        Check(council.Finish(game, Date(0), council.Pending, firm.ID, valid, null) == null && shop.Changes == 0,
            "Applied in network mode");
        game.IsNetworkMode = false;
        council.Stop("Test");
        Start(firm);
        firm.LeadDesigner = new Employee { Name = "New lead" };
        Finish(0, firm.ID, valid);
        council.Begin(game, Date(1));
        Check(council.Pending == null && council.Selected.Count == 0, "Sent a successor without consent");
        council.Selected.Add(firm, firm.LeadDesigner);
        council.Start(game, Date(1));
        shop.Software = new SoftwareProduct();
        Finish(1, firm.ID, valid);
        council.Begin(game, Date(2));
        shop.Cut = .17f;
        Finish(2, firm.ID, valid);
        Check(shop.Changes == 0, "Stale leader, software or price");
    }

    bool Quoted(SimulatedCompany company)
    {
        council.Stop("Test");
        council.Selected.Clear();
        Start(company);
        return council.Pending != null && Accepts(company.ID, Order("buy", 1, 1));
    }

    void Stocks()
    {
        SimulatedCompany buyer = Rival(2, 200);
        SimulatedCompany holder = Rival(3, 10);
        SimulatedCompany issuer = Rival(4, 30);
        NewStock block = Stake(issuer, holder, 1800);
        Start(buyer);
        Map buy = Order("buy", 1, 500);
        Check(!Accepts(buyer.ID, Order("buy", 1, 501)), "More than 5%");
        holder.Subsidiary = true;
        Finish(0, buyer.ID, buy);
        holder.Subsidiary = false;
        council.Begin(game, Date(1));
        issuer.Money += 1;
        Finish(1, buyer.ID, buy);
        Check(block.Shares == 1800, "Stale holder or increased price");
        issuer.Money -= 1;
        council.Begin(game, Date(2));
        Finish(2, buyer.ID, buy);
        Check(block.Shares == 1300 && buyer.Money == 198500000 && holder.Money == 11500000, "Bad purchase");
        council.Begin(game, Date(3));
        Check(!Accepts(buyer.ID, buy), "Cooldown ignored");
        for (int i = 3; i <= 120; i++)
        {
            if (i > 3) council.Begin(game, Date(i));
            if (i == 5) Check(Accepts(buyer.ID, buy), "Cooldown never expired");
            Finish(i, buyer.ID, Order("hold", 0, 0));
        }
        Check(council.History.Count == 64 && council.History[0].StartsWith("01/2000"), "Activity limit");
        council.Begin(game, Date(121));
        Check(Finish(121, buyer.ID, null).Status == "error" && council.Enabled() && council.Pending == null &&
            block.Shares == 1300, "Failed turn made a trade or stopped the session");
    }

    void Protections()
    {
        SimulatedCompany buyer = Rival(2, 200);
        SimulatedCompany holder = Rival(3, 10);
        SimulatedCompany issuer = Rival(4, 30);
        NewStock shares = Stake(issuer, holder, 1800);
        Check(Quoted(buyer), "No eligible trade");
        shares.Shares = 2500;
        Check(!Quoted(buyer), "Took a strategic block");
        shares.Shares = 1800;
        issuer.StockQuarantine = 1;
        Check(!Quoted(buyer), "Ignored quarantine");
        issuer.StockQuarantine = 0;
        Stake(buyer, issuer, 500);
        Check(!Quoted(buyer), "Created cross-holdings");
        buyer.NewStock.Clear();
        Stake(issuer, buyer, 2400);
        Check(!Quoted(buyer), "Exceeded stake limit");
        issuer.NewStock.RemoveAt(1);
        shares.Buyer = game.MyCompany;
        Check(!Quoted(buyer), "Sold player shares");
        shares.Buyer = holder;
        Stake(issuer, game.MyCompany, 5180);
        Check(!Quoted(buyer) && !Quoted(issuer) && council.Pending == null, "Managed a player-controlled rival");
        issuer.NewStock.RemoveAt(1);
        holder.Subsidiary = true;
        Check(!Quoted(buyer), "Sold a subsidiary's stake");
        holder.Subsidiary = false;
        holder.TakeOver = Date(1);
        Check(!Quoted(buyer), "Interfered with takeover");
        holder.TakeOver = null;
        issuer.Money = 249999;
        Check(!Quoted(buyer), "Allowed reverse split");
        issuer.Money = 250000;
        Check(Quoted(buyer), "Blocked $25 share price");
        buyer.BudgetUsed = 60000000;
        Check(!Quoted(buyer), "Ignored previously spent stock budget");
        buyer.BudgetUsed = 0;
        buyer.Money = 20000000;
        Check(!Quoted(buyer), "Exceeded budget");
        buyer.Bankrupt = true;
        holder.LeadDesigner = null;
        issuer.CampaignProtected = true;
        Check(RivalCouncil.Executives(game).Count == 0, "Unmanaged rivals participated");
        buyer.Bankrupt = false;
        game.IsNetworkMode = true;
        Check(!Quoted(buyer) && council.Pending == null, "Network meeting");
        game.IsNetworkMode = false;
        game.EditMode = true;
        Check(!Quoted(buyer) && council.Pending == null, "Editor meeting");
        game.EditMode = false;
        game.PreSimActive = true;
        Check(!Quoted(buyer) && council.Pending == null, "Pre-simulation meeting");
        game.PreSimActive = false;
        game.CampaignMode = true;
        Check(!Quoted(buyer) && council.Pending == null, "Campaign meeting");
    }

    public static void Bridge()
    {
        IntrigueTests test = new IntrigueTests();
        SimulatedCompany investor = test.Rival(2, 400, "Stubborn", "Cocky");
        SimulatedCompany seller = test.Rival(3, 10);
        SimulatedCompany issuer = test.Rival(4, 30);
        SimulatedCompany owner = test.Rival(5, 50);
        owner.Name = "Ä\n[Active]\towner";
        DistributionPlatform store = test.Store(owner, .15f, .16f);
        Stake(issuer, seller, 1000);
        SimulatedCompany studio = test.Rival(6, 50);
        SimulatedCompany competitor = test.Rival(7, 40);
        SoftwareProduct echo = test.Catalog(studio);
        SoftwareProduct mix = new SoftwareProduct { ID = 11, Name = "Mix", Price = 100, OriginalPrice = 100,
            DevCompany = competitor, Category = echo.Category, Type = echo.Type };
        test.game.simulation.Products.Add(mix);
        SimulatedCompany lab = test.Rival(8, 15);
        SimulatedCompany sellerStudio = test.Rival(9, 20);
        test.Unlock(lab, echo.Type);
        test.FreeAgent(lab, echo.Type);
        lab.Cashflow["Salaries"] = new System.Collections.Generic.List<float> { -85000, -91000 };
        SoftwareProduct sound = new SoftwareProduct { ID = 12, Name = "Sound", Price = 100, OriginalPrice = 100,
            DevCompany = sellerStudio, Category = echo.Category, Type = echo.Type };
        test.game.simulation.Products.Add(sound);
        sellerStudio.Products.Add(sound);
        test.ActiveProject(sellerStudio, sound);
        test.Start(investor, owner, studio, competitor, lab, sellerStudio);
        string session = Guid.NewGuid().ToString("N");
        Console.WriteLine(RequestLine(session, test.council.Pending));
        test.ApplyReply(test.council, Date(0), session, Console.ReadLine());
        Check(investor.Money == 399700000 && store.Cut == .14f &&
            test.council.History.Count == 6 && lab.SpecResearch.Spec == "Audio" && sound.Expense == 35000 &&
            sellerStudio.Money == 19965000 && mix.Price == 85 && echo.Price == 100 &&
            studio.ProjectQueue.Count == 1 && studio.ProjectQueue[0].SequelTo == echo &&
            studio.Money == 49990000, "Synthetic round trip failed");
        WriteDictionary saved = new WriteDictionary();
        test.council.Save(saved);
        RivalCouncil resumed = new RivalCouncil();
        resumed.Load(saved);
        Check(!resumed.Enabled() && resumed.Selected.Count == 0, "Restored consent with strategy");
        foreach (SimulatedCompany company in test.council.Selected.Keys) resumed.Selected.Add(company, company.LeadDesigner);
        issuer.Money = 35000000; // Price changed while all trade participants are cooling down.
        resumed.Start(test.game, Date(1));
        Console.WriteLine(RequestLine(session, resumed.Pending));
        test.ApplyReply(resumed, Date(1), session, Console.ReadLine());
        BoardRecord plan = resumed.RecordFor(new Executive(studio, test.game.simulation));
        Check(plan.Strategy == "Plan for 6" && plan.Checkpoint == "Check progress in April" && plan.Lessons == "Observation 6" &&
            resumed.History.Count == 12, "Did not preserve independent plans after reload");
    }

    void IndependentTurns()
    {
        SimulatedCompany buyer = Rival(2, 200);
        SimulatedCompany seller = Rival(3, 10);
        SimulatedCompany issuer = Rival(4, 30);
        SimulatedCompany owner = Rival(5, 40);
        SimulatedCompany successor = Rival(6, 50);
        DistributionPlatform shop = Store(owner, .15f, .25f);
        Stake(issuer, seller, 1000);
        Start(buyer, seller, issuer, owner, successor);
        Meeting meeting = council.Pending;
        Map hold = Order("hold", 0, 0);
        Decision held = Finish(0, seller.ID, hold);
        Check(held.Status == "held" && held.Result == "Held" && meeting.Completed[seller.ID] == held,
            "Did not retain completed turn");
        Check(Finish(0, issuer.ID, null).Status == "error" && council.Enabled() && council.Pending == meeting,
            "One failed turn ended the meeting");
        Check(council.Finish(game, Date(0), meeting, issuer.ID, hold, null) == null && meeting.Completed.Count == 2,
            "Replaced a failed turn");
        shop.Cut = .17f;
        Check(Finish(0, owner.ID, Order("cut", 0, 1400)).Status == "rejected" && shop.Changes == 0, "Stale price");
        successor.LeadDesigner = new Employee { Name = "Replacement" };
        Check(Finish(0, successor.ID, hold).Status == "skipped" && council.Pending == meeting,
            "Successor participated or blocked another executive");
        Check(Finish(0, buyer.ID, Order("buy", 1, 100)).Status == "applied" && buyer.Money == 199700000 &&
            seller.Money == 10300000 && meeting.Completed.Count == 5 && !council.Selected.ContainsKey(successor) &&
            council.Pending == null && council.Enabled(),
            "Missing last turn or incorrect balances");
        council.Begin(game, Date(1));
        Meeting next = council.Pending;
        Check(next.Count == 4 && !Accepts(successor.ID, hold), "Changed leader rejoined the session");
        Finish(1, seller.ID, hold);
        council.Begin(game, Date(2));
        Check(council.Pending != next && council.Finish(game, Date(2), next, buyer.ID, hold, null) == null &&
            council.Pending.Completed.Count == 0, "Unfinished turn crossed a month boundary");
    }

    void WholeRoster()
    {
        SimulatedCompany first = Rival(2, 20);
        council.Selected.Add(first, first.LeadDesigner);
        const int size = 73;
        for (uint id = 3; id < size + 2; id++) Rival(id, 20);
        Rival(80, 20).Bankrupt = true;
        Rival(81, 20).Subsidiary = true;
        Rival(82, 20).LeadDesigner = null;
        Rival(83, 20).Player = true;
        Rival(84, 20).TakeOver = Date(2);
        council.AddAll(game);
        Check(council.Selected.Count == size && !council.Enabled() && council.Pending == null,
            "Bulk selection missed a page, included a protected rival or started inference");
        council.ClearSelection();
        Check(council.Selected.Count == 0, "Could not clear a full roster");
        council.AddAll(game);
        first.LeadDesigner = new Employee { Name = "Replacement" };
        SimulatedCompany departed = Rival(85, 20);
        council.AddAll(game);
        first.LeadDesigner = new Employee { Name = "Successor" };
        game.simulation.Companies.Remove(departed.ID);
        council.RefreshDraft(game);
        Check(!council.Selected.ContainsKey(first) && council.Selected.Count == size - 1,
            "Draft selected successor or counted departed firm");
        council.AddAll(game);
        SimulatedCompany late = Rival(86, 20);
        council.Start(game, Date(0));
        council.ClearSelection();
        council.AddAll(game);
        Meeting meeting = council.Pending;
        Check(!council.Selected.ContainsKey(late) && council.Selected.Count == size && meeting.Count == size,
            "Roster changed after selection");
        for (uint id = 2; id < size + 2; id++)
        {
            Check(council.Pending == meeting, "Closed before every executive finished");
            Finish(0, id, Order("hold", 0, 0));
        }
        Check(council.Pending == null && meeting.Completed.Count == size && council.History.Count == size,
            "Incomplete full-roster meeting");
        first.LeadDesigner = new Employee { Name = "Another successor" };
        council.RefreshDraft(game);
        council.Begin(game, Date(1));
        Check(council.Enabled() && council.Pending.Count == size - 1 && !council.Selected.ContainsKey(first) &&
            council.Selected.Count == size - 1, "Bulk selection followed a successor or dropped unrelated actors");
    }

    public static void Run()
    {
        new IntrigueTests().WholeRoster();
        new IntrigueTests().IndependentTurns();
        new IntrigueTests().ResumeRecords();
        new IntrigueTests().LongTermPlans();
        new IntrigueTests().MemorySafety();
        new IntrigueTests().RecordIsolation();
        new IntrigueTests().LegacyMinute();
        new IntrigueTests().AccountsAndCampaigns();
        new IntrigueTests().ReleaseControl();
        new IntrigueTests().Research();
        new IntrigueTests().Succession();
        new IntrigueTests().HiringPoolChanges();
        new IntrigueTests().ProductStrategy();
        new IntrigueTests().ProductProtections();
        new IntrigueTests().Consent();
        new IntrigueTests().Reject();
        new IntrigueTests().Stocks();
        new IntrigueTests().Protections();
        Console.WriteLine("Passed: executive consent, accounts, launches, campaigns, research, succession, development, pricing, investments, stale orders and reloads.");
    }
}
