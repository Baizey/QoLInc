using System;
using QoLInc;

class IntrigueTests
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
        SimulatedCompany firm = new SimulatedCompany { ID = id, Name = "Firm " + id, Money = millions * 1000000,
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

    BoardPlan Plan(SimulatedCompany company, int month)
    {
        return council.Preview(game, January + month).Find(p => p.Lead.Company == company);
    }

    void Pricing()
    {
        DistributionPlatform steam = Store(game.MyCompany, .15f, .65f);
        SimulatedCompany bold = Rival(2, 400, "Cocky", "Stubborn");
        DistributionPlatform shop = Store(bold, .15f, .16f);
        SimulatedCompany cautious = Rival(3, 400, "Pessimistic");
        DistributionPlatform other = Store(cautious, .15f, .16f);
        Check(Plan(bold, 0).NextCut < .15f && Plan(cautious, 0).NextCut > .15f, "Identical tactics for opposing personalities");
        council.Meet(game, Date(0));
        WriteDictionary pristine = new WriteDictionary();
        council.Save(pristine);
        Check(pristine.Count == 0, "Preview wrote mod data");
        Check(shop.Changes == 0 && other.Changes == 0 && council.History.Count == 0, "Preview or default mode mutated game");
        council.Enabled = true;
        council.Meet(game, Date(0));
        council.Meet(game, Date(0));
        Check(Math.Abs(shop.Cut - .13f) < .00001 && shop.Changes == 1 && steam.Changes == 0, "Wrong price step or repeated month");
        WriteDictionary data = new WriteDictionary();
        council.Save(data);
        steam.MarketShare = .05f;
        other.MarketShare = .79f;
        Check(Plan(bold, 5).Rival == steam && Plan(bold, 6).Rival == other, "Lost focus early or held forever");
        council.Meet(game, Date(1));
        council.Load(data);
        council.Meet(game, Date(0));
        Check(council.Enabled && shop.Changes == 2 && council.History.Count == 2 && Plan(bold, 1).Rival == steam,
            "Mid-month reload lost memory or replayed actions");
        bold.LeadDesigner = new Employee { Name = "New lead", PersonalityTraits = new string[] { "Pessimistic" } };
        Check(Plan(bold, 1).Succession && Plan(bold, 1).Rival == other, "Successor inherited outgoing rivalry");
        council.Meet(game, Date(1));
        Check(council.History.Exists(s => s.Contains("New lead") && s.Contains("Took over")), "Missing succession");
        shop.Open = false;
        int before = shop.Changes;
        council.Meet(game, Date(2));
        Check(shop.Changes == before, "Managed a closed platform");
        before = other.Changes;
        council.Enabled = false;
        council.Meet(game, Date(3));
        Check(other.Changes == before, "Opt-out ignored");
        council.Load(new WriteDictionary());
        Check(!council.Enabled && council.History.Count == 0, "Leaked into another save");
    }

    void Stocks()
    {
        SimulatedCompany bidder = Rival(2, 400, "Optimistic");
        SimulatedCompany holder = Rival(3, 10);
        SimulatedCompany popular = Rival(4, 20);
        SimulatedCompany creative = Rival(5, 20);
        popular.Fans = 4000000;
        creative.LeadDesigner.Creativity = .98f;
        Stake(popular, holder, 1800);
        Stake(creative, holder, 1200);
        Check(Plan(bidder, 0).Deal.Issuer == popular, "Missed the established audience");
        bidder.LeadDesigner.Creativity = .94f;
        Check(Plan(bidder, 0).Deal.Issuer == creative, "Scout ignored creative talent");
        Check(creative.GetCompanyShares(bidder) == 0 && holder.Money == 10000000, "Preview traded shares");
        council.Enabled = true;
        council.Meet(game, Date(0));
        Check(creative.GetCompanyShares(bidder) == .05 && holder.Money == 11000000 && bidder.Money == 399000000 &&
            creative.Money == 20000000 && popular.GetCompanyShares(bidder) == 0, "Incorrect stock direction, price or scope");
        WriteDictionary data = new WriteDictionary();
        council.Save(data);
        council.Load(data);
        council.Meet(game, Date(2));
        Check(council.History.Count == 1 && Plan(bidder, 3).Deal != null, "Missing or indefinite cooldown");
        bidder.BudgetUsed = 113500000;
        Check(Plan(bidder, 3).Deal.Cost <= 200000, "Exceeded remaining native budget");
        bidder.BudgetUsed = 120000000;
        Check(Plan(bidder, 3).Deal == null, "Spent an exhausted budget");
    }

    void LongRun()
    {
        SimulatedCompany buyer = Rival(2, 400, "Cocky");
        SimulatedCompany seller = Rival(3, 60, "Stubborn");
        SimulatedCompany issuer = Rival(4, 50);
        Stake(issuer, seller, 2000);
        Check(Plan(buyer, 0).Deal == null, "Comfortable stubborn holder agreed to sell");
        seller.Money = 10000000;
        Check(Plan(buyer, 0).Deal != null, "Cash-poor holder wouldn't sell");
        seller.Subsidiary = true;
        council.Enabled = true;
        council.Meet(game, Date(0));
        Check(buyer.Money == 400000000, "Committed a preview after the seller became a subsidiary");
        seller.Subsidiary = false;
        var shop = Store(buyer, .25f, .4f);
        var playerStore = Store(game.MyCompany, .15f, .6f);
        for (int i = 1; i <= 120; i++)
        {
            float old = shop.Cut;
            playerStore.Cut = i % 2 == 0 ? .08f : .30f;
            council.Meet(game, Date(i));
            Check(Math.Abs(shop.Cut - old) <= .02001f && playerStore.Changes == 0, "Runaway pricing or player edit");
            Check(buyer.Money + seller.Money == 410000000 && issuer.GetCompanyShares(buyer) <= .24,
                "Invalid treasury or holding after extended play");
        }
        Check(council.History.Count == 64 && council.History[0].StartsWith("01/2000"), "Unbounded or stale activity log");
        WriteDictionary saved = new WriteDictionary();
        council.Save(saved);
        Check(((System.Collections.Generic.Dictionary<uint, int>)saved["IntrigueCooldown"]).Count == 0,
            "Expired cooldowns persisted");
    }

    void Boundaries()
    {
        SimulatedCompany buyer = Rival(2, 200, "Pessimistic");
        SimulatedCompany seller = Rival(3, 60);
        SimulatedCompany issuer = Rival(4, 50);
        Stake(issuer, seller, 2000);
        issuer.Fans = 1100000;
        Check(Plan(buyer, 0).Deal == null, "Holder sold a stake matching its audience strategy");
        issuer.Fans = 0;
        Check(Plan(buyer, 0).Deal != null, "No off-strategy sale");
        issuer.Money = 249999;
        Check(Plan(buyer, 0).Deal == null, "Trade at risk of renumbering other holdings");
        issuer.Money = 250000;
        Check(Plan(buyer, 0).Deal != null, "Excluded safe $25 share price");
        seller.Money = 10000000;
        buyer.Money = 40000000;
        Check(Plan(buyer, 0).Deal == null, "Cautious buyer spent reserves");
        buyer.Money += 10000;
        Check(Plan(buyer, 0).Deal.Cost == 10000, "Cautious budget exceeded cash above reserve");
    }

    void Protections()
    {
        SimulatedCompany buyer = Rival(2, 200);
        SimulatedCompany holder = Rival(3, 10);
        SimulatedCompany issuer = Rival(4, 30);
        NewStock shares = Stake(issuer, holder, 1800);
        Check(Plan(buyer, 0).Deal != null, "No eligible trade");
        shares.Shares = 2500;
        Check(Plan(buyer, 0).Deal == null, "Took a strategic block");
        shares.Shares = 1800;
        issuer.StockQuarantine = 1;
        Check(Plan(buyer, 0).Deal == null, "Ignored quarantine");
        issuer.StockQuarantine = 0;
        Stake(buyer, issuer, 500);
        Check(Plan(buyer, 0).Deal == null, "Created cross-holdings");
        buyer.NewStock.Clear();
        Stake(issuer, buyer, 2400);
        Check(Plan(buyer, 0).Deal == null, "Exceeded stake limit");
        issuer.NewStock.RemoveAt(1);
        shares.Buyer = game.MyCompany;
        Check(Plan(buyer, 0).Deal == null, "Sold player shares");
        shares.Buyer = holder;
        Stake(issuer, game.MyCompany, 5180);
        Check(Plan(buyer, 0).Deal == null && Plan(issuer, 0) == null, "Managed a player-controlled rival");
        issuer.NewStock.RemoveAt(1);
        holder.Subsidiary = true;
        Check(Plan(buyer, 0).Deal == null, "Sold a subsidiary's stake");
        holder.Subsidiary = false;
        holder.TakeOver = Date(1);
        Check(Plan(buyer, 0).Deal == null, "Interfered with takeover");
        holder.TakeOver = null;
        buyer.Bankrupt = true;
        holder.LeadDesigner = null;
        issuer.CampaignProtected = true;
        Check(council.Preview(game, January).Count == 0, "Unmanaged rivals participated");
        buyer.Bankrupt = false;
        issuer.CampaignProtected = false;
        holder.LeadDesigner = new Employee { Name = "Lead" };
        council.Enabled = true;
        game.IsNetworkMode = true;
        council.Meet(game, Date(0));
        game.IsNetworkMode = false;
        game.PreSimActive = true;
        council.Meet(game, Date(1));
        game.PreSimActive = false;
        game.CampaignMode = true;
        council.Meet(game, Date(2));
        game.CampaignMode = false;
        game.EditMode = true;
        council.Meet(game, Date(3));
        game.EditMode = false;
        game.simulation.SimulateCompanies = false;
        council.Meet(game, Date(4));
        Check(holder.Money == 10000000 && council.History.Count == 0, "Ran outside a supported game");
    }

    public static void Run()
    {
        new IntrigueTests().Pricing();
        new IntrigueTests().Stocks();
        new IntrigueTests().Protections();
        new IntrigueTests().LongRun();
        new IntrigueTests().Boundaries();
        Console.WriteLine("Passed: executive styles, rivalry, succession, opt-in, pricing, investment limits and save isolation.");
    }
}
