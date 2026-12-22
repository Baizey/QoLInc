using System;
using QoLInc;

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

    const string Session = "1234567890abcdef1234567890abcdef";
    const string Greeting = Session + ":ready";

    void Start(params SimulatedCompany[] people)
    {
        foreach (SimulatedCompany person in people) council.Selected[person] = person.LeadDesigner;
        council.Start(game, Date(0), Greeting);
    }

    static string Order(string action)
    {
        return action.Contains(" error ") ? Plan(action, "", "", "") :
            Plan(action, "Grow our audio business over two years.", "Check unit sales by June.", "");
    }

    static string Plan(string action, string strategy, string checkpoint, string lessons)
    {
        return action.Replace(' ', '\t') + "\t" + Meeting.Encode("Invest in R&D → grow.") + "\t" +
            Meeting.Encode(strategy) + "\t" + Meeting.Encode(checkpoint) + "\t" + Meeting.Encode(lessons);
    }

    string Reply(string orders)
    {
        return Session + ":" + council.Pending.Id + ":more:" + Meeting.Encode(orders);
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
        council.Selected.Add(firm, firm.LeadDesigner);
        council.Start(game, Date(0), null);
        Check(council.Pending == null, "Started without companion");
        Start(firm);
        string cut = Reply(Order("2 cut 0 1300"));
        council.Receive(game, Date(0), cut.Replace(Session, "another"));
        Check(shop.Changes == 0 && council.Pending != null, "Wrong companion");
        council.Stop("Off");
        council.Receive(game, Date(0), cut);
        Check(shop.Changes == 0 && council.History.Count == 0, "Applied after stopping");
        Start(firm);
        council.Receive(game, Date(0), cut);
        Check(shop.Changes == 0, "Accepted a replay from a previous meeting");
        cut = Reply(Order("2 cut 0 1300"));
        council.Receive(game, Date(0), cut);
        council.Receive(game, Date(0), cut);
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
        loaded.Start(game, Date(0), Greeting);
        Check(loaded.Pending == null, "Replayed after reload");
        loaded.Begin(game, Date(1));
        Check(loaded.Pending != null, "Next meeting blocked");
    }

    void Reject()
    {
        SimulatedCompany firm = Rival(2, 200);
        DistributionPlatform shop = Store(firm, .15f, .25f);
        foreach (string order in new string[] { "1 cut 0 1400", "2 cut 0 1299", "2 cut 0 1701", "2 sell 0 1400",
            "2 buy 1 1", "2 cut 0 -1", "2 hold 1 0", "2 hold 0 0 extra" })
        {
            Start(firm);
            council.Receive(game, Date(0), Reply(Order(order)));
            Check(!council.Enabled() && shop.Changes == 0, "Accepted invalid order " + order);
        }
        Start(firm);
        string valid = Order("2 cut 0 1400");
        council.Receive(game, Date(0), Reply(valid + "\n" + valid));
        Check(shop.Changes == 0, "Duplicate orders partially executed");
        Start(firm);
        council.Receive(game, Date(1), Reply(valid));
        Check(shop.Changes == 0, "Applied in a later month");
        Start(firm);
        game.IsNetworkMode = true;
        council.Receive(game, Date(0), Reply(valid));
        game.IsNetworkMode = false;
        Start(firm);
        firm.LeadDesigner = new Employee { Name = "New lead" };
        council.Receive(game, Date(0), Reply(valid));
        council.Begin(game, Date(1));
        Check(!council.Enabled() && council.Pending == null && council.Selected.Count == 0, "Sent a successor without consent");
        council.Selected.Add(firm, firm.LeadDesigner);
        council.Start(game, Date(1), Greeting);
        shop.Software = new SoftwareProduct();
        council.Receive(game, Date(1), Reply(valid));
        council.Begin(game, Date(2));
        shop.Cut = .17f;
        council.Receive(game, Date(2), Reply(valid));
        Check(shop.Changes == 0, "Stale leader, software or price");
    }

    bool Quoted(SimulatedCompany company)
    {
        council.Stop("Test");
        council.Selected.Clear();
        Start(company);
        return council.Pending != null && council.Pending.Parse(Meeting.Encode(Order("2 buy 1 1"))) != null;
    }

    void Stocks()
    {
        SimulatedCompany buyer = Rival(2, 200);
        SimulatedCompany holder = Rival(3, 10);
        SimulatedCompany issuer = Rival(4, 30);
        NewStock block = Stake(issuer, holder, 1800);
        Start(buyer);
        string buy = Order("2 buy 1 500");
        Check(council.Pending.Parse(Meeting.Encode(Order("2 buy 1 501"))) == null, "More than 5%");
        holder.Subsidiary = true;
        council.Receive(game, Date(0), Reply(buy));
        holder.Subsidiary = false;
        council.Begin(game, Date(1));
        issuer.Money += 1;
        council.Receive(game, Date(1), Reply(buy));
        Check(block.Shares == 1800, "Stale holder or increased price");
        issuer.Money -= 1;
        council.Begin(game, Date(2));
        council.Receive(game, Date(2), Reply(buy));
        Check(block.Shares == 1300 && buyer.Money == 198500000 && holder.Money == 11500000, "Bad purchase");
        council.Begin(game, Date(3));
        Check(council.Pending.Parse(Meeting.Encode(buy)) == null, "Cooldown ignored");
        for (int i = 3; i <= 120; i++)
        {
            if (i > 3) council.Begin(game, Date(i));
            if (i == 5) Check(council.Pending.Parse(Meeting.Encode(buy)) != null, "Cooldown never expired");
            council.Receive(game, Date(i), Reply(Order("2 hold 0 0")));
        }
        Check(council.History.Count == 64 && council.History[0].StartsWith("01/2000"), "Activity limit");
        council.Begin(game, Date(121));
        council.Receive(game, Date(121), Reply(Order("2 error 0 0")));
        Check(!council.Enabled() && block.Shares == 1300, "Provider failure should stop without a fallback");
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
        Console.WriteLine(test.council.Pending.Request);
        test.council.Receive(test.game, Date(0), Console.ReadLine());
        Check(!test.council.Enabled() && investor.Money == 399700000 && store.Cut == .14f &&
            test.council.History.Count == 6 && lab.SpecResearch.Spec == "Audio" && sound.Expense == 35000 &&
            sellerStudio.Money == 19965000 && mix.Price == 85 && echo.Price == 100 &&
            studio.ProjectQueue.Count == 1 && studio.ProjectQueue[0].SequelTo == echo &&
            studio.Money == 49990000, "Companion round trip failed");
        WriteDictionary saved = new WriteDictionary();
        test.council.Save(saved);
        RivalCouncil resumed = new RivalCouncil();
        resumed.Load(saved);
        Check(!resumed.Enabled() && resumed.Selected.Count == 0, "Restored consent with strategy");
        foreach (SimulatedCompany company in test.council.Selected.Keys) resumed.Selected.Add(company, company.LeadDesigner);
        issuer.Money = 35000000; // Price changed while all trade participants are cooling down.
        resumed.Start(test.game, Date(1), Greeting);
        Console.WriteLine(resumed.Pending.Request);
        resumed.Receive(test.game, Date(1), Console.ReadLine());
        BoardRecord plan = resumed.RecordFor(new Executive(studio, test.game.simulation));
        Check(plan.Strategy == "Plan for 6" && plan.Checkpoint == "Check progress in April" && plan.Lessons == "Observation 6" &&
            resumed.History.Count == 12 && !resumed.Enabled(), "Did not preserve independent plans after reload");
    }

    void Receipts()
    {
        SimulatedCompany buyer = Rival(2, 200);
        SimulatedCompany seller = Rival(3, 10);
        SimulatedCompany issuer = Rival(4, 30);
        SimulatedCompany owner = Rival(5, 40);
        SimulatedCompany successor = Rival(6, 50);
        DistributionPlatform shop = Store(owner, .15f, .25f);
        Stake(issuer, seller, 1000);
        Start(owner);
        Check(council.Receive(game, Date(0), Reply(Order("5 hold 0 0"))) == null, "Receipt without logging opt-in");
        council.Stop("Test");
        foreach (SimulatedCompany firm in new SimulatedCompany[] { buyer, seller, issuer, successor })
            council.Selected.Add(firm, firm.LeadDesigner);
        council.Start(game, Date(1), Session + ":record");
        string id = council.Pending.Id;
        string reply = Reply(String.Join("\n", new string[] { Order("3 hold 0 0"), Order("2 buy 1 100"), Order("4 error 0 0"),
            Order("5 cut 0 1400"), Order("6 hold 0 0") }));
        shop.Cut = .17f;
        successor.LeadDesigner = new Employee { Name = "Replacement" };
        Check(council.Receive(game, Date(1), reply.Replace(id, "unrelated")) == null, "Acknowledged stale meeting");
        string receipt = council.Receive(game, Date(1), reply);
        Check(receipt.StartsWith(Session + ":" + id + ":receipt:last:") && !council.Enabled(), "Unbound receipt or runaway session");
        string rows = ReadField(receipt.Split(':')[4]);
        Check(rows.Contains("3\theld\t" + Meeting.Encode("Held") + "\t10300000\n") &&
            rows.Contains("2\tapplied\t") && rows.Contains("\t199700000\n") && rows.Contains("4\terror\t") &&
            rows.Contains("5\trejected\t") && rows.Contains("6\tskipped\t") && !rows.Contains("50000000"),
            "Receipt misrepresented outcome or final balances");
        Check(council.Receive(game, Date(1), reply) == null, "Receipt replay");
    }

    void WholeRoster()
    {
        SimulatedCompany first = Rival(2, 20);
        council.Selected.Add(first, first.LeadDesigner);
        string[] orders = new string[73];
        for (int i = 0; i < orders.Length; i++)
        {
            if (i > 0) Rival((uint)(i + 2), 20);
            orders[i] = Order((i + 2) + " hold 0 0");
        }
        Rival(80, 20).Bankrupt = true;
        Rival(81, 20).Subsidiary = true;
        Rival(82, 20).LeadDesigner = null;
        Rival(83, 20).Player = true;
        Rival(84, 20).TakeOver = Date(2);
        council.AddAll(game);
        Check(council.Selected.Count == orders.Length && !council.Enabled() && council.Pending == null,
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
        Check(!council.Selected.ContainsKey(first) && council.Selected.Count == orders.Length - 1,
            "Draft selected successor or counted departed firm");
        council.AddAll(game);
        SimulatedCompany late = Rival(86, 20);
        council.Start(game, Date(0), Session + ":record");
        council.ClearSelection();
        council.AddAll(game);
        Check(!council.Selected.ContainsKey(late) && council.Selected.Count == orders.Length &&
            council.Pending.TimeoutSeconds == 1445, "Roster changed after selection or did not account for queued executives");
        Check(council.Pending.Parse(Meeting.Encode(String.Join("\n", orders, 0, 6))) == null, "Partial roster accepted");
        string receipt = council.Receive(game, Date(0), Reply(String.Join("\n", orders)));
        Check(ReadField(receipt.Split(':')[4]).TrimEnd().Split('\n').Length == orders.Length &&
            council.History.Count == orders.Length, "Incomplete full-roster meeting");
        first.LeadDesigner = new Employee { Name = "Another successor" };
        council.RefreshDraft(game);
        council.Begin(game, Date(1));
        Check(!council.Enabled() && council.Pending == null && council.Selected.Count == 0, "Bulk selection followed a successor");
    }

    public static void Run()
    {
        new IntrigueTests().WholeRoster();
        new IntrigueTests().Receipts();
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
