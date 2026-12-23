using System;
using System.Linq;
using QoLInc;

partial class IntrigueTests
{
    uint EquityId(Company actor, string side)
    {
        return UInt32.Parse(Report().Split('\n').Select(x => x.Split('\t'))
            .First(f => f[0] == "equity" && f[1] == actor.ID.ToString() && f[3] == side)[2]);
    }

    void MarketSnapshot()
    {
        var buyer = Rival(2, 100);
        var holder = Rival(3, 70);
        var issuer = Rival(4, 50);
        Stake(issuer, holder, 1000);
        Stake(issuer, game.simulation.PrivateInvestors, 2000);
        var first = Catalog(buyer);
        first.Userbase = 80000; // tie with the later player release
        var other = new SoftwareProduct { ID = 11, DevCompany = holder, Name = "Other",
            Type = first.Type, Category = first.Category, Userbase = 500, PlayerArchived = true };
        game.simulation.Products.Add(other);
        Start();
        string report = Report();
        Check(issuer.Valuations == 1, "Repeated an issuer valuation for each participant or side");
        Check(report.Contains("\t160500\t" + Meeting.Encode(buyer.Name) + "\t" + Meeting.Encode(first.Name)) &&
            !report.Contains(Meeting.Encode(other.Name)), "Changed public totals, tie order or archived release visibility");
        uint sell = EquityId(holder, "sell");
        Check(Accepts(buyer.ID, Order("buy", 1, 10)) && Accepts(holder.ID, Order("sell", sell, 10)) &&
            !Accepts(buyer.ID, Order("sell", sell, 10)), "Shared quote lost actor isolation");
        issuer.Money = 60000000;
        Check(council.Shares.PlayerQuotes(game, Date(0), true).Single().Price == 6000, "UI reused old meeting price");
        first.Userbase = 1;
        council.Begin(game, Date(1));
        Check(issuer.Valuations == 3 && Report().Contains("\t80501\t" + Meeting.Encode(game.MyCompany.Name)) &&
            Report().Contains("\t6000\t500\t10000"), "Stale market data on rollover");
    }

    void ShareAuthority()
    {
        Company me = game.MyCompany;
        me.Money = 100000000;
        var seller = Rival(2, 60);
        var issuer = Rival(3, 50);
        var outsider = Rival(4, 90);
        var block = Stake(issuer, seller, 1000);
        var investors = Stake(issuer, game.simulation.PrivateInvestors, 1000);
        var buyback = Stake(me, seller, 1000);
        Stake(issuer, me, 5100);
        Start();
        var desk = council.Shares;
        Check(desk.Route(game, block) && !desk.Route(game, investors) && desk.Route(game, buyback), "Corporate vs private routing");
        me.TakeOver = Date(0);
        Check(!desk.Route(game, buyback), "Blocked native takeover defense");
        me.TakeOver = null;
        seller.LeadDesigner = null;
        Check(desk.Route(game, block) && !desk.PlayerQuotes(game, Date(0), true).Any(), "Vacancy became unilateral sale");
        seller.LeadDesigner = new Employee { Name = "New" };
        Func<ShareQuote> lookup = delegate { return desk.PlayerQuotes(game, Date(0), true).Single(q => q.Block == block); };
        ShareQuote first = lookup();
        Func<ShareOffer> bid = delegate {
            Check(desk.Propose(game, Date(0), me, lookup(), 10, 50000) != null, "Majority prevented follow-up bid");
            return desk.Pending(me).Single();
        };
        ShareOffer offer = bid();
        Check(desk.Pending(outsider).Count == 0 && desk.Pending(issuer).Count == 0 &&
            desk.Reply(game, Date(0), outsider, offer, "accept", 0) == null &&
            desk.Reply(game, Date(0), me, offer, "accept", 0) == null &&
            desk.Reply(game, Date(0), seller, offer, "withdraw", 0) == null, "Unauthorized access");
        Check(desk.Reply(game, Date(0), me, offer, "withdraw", 0) != null &&
            desk.Reply(game, Date(0), seller, offer, "accept", 0) == null, "Withdrawn terms were actionable");
        offer = bid();
        Check(desk.Reply(game, Date(0), seller, offer, "decline", 0) != null && desk.Pending(me).Count == 0, "Decline failed");
        offer = bid();
        seller.LeadDesigner = new Employee { Name = "New" };
        desk.Refresh(game, Date(0));
        Check(desk.Pending(me).Count == 0, "Successor retained an open offer");
        offer = bid();
        block.Shares--;
        desk.Refresh(game, Date(0));
        block.Shares++;
        Check(desk.Reply(game, Date(0), seller, offer, "accept", 0) == null, "Changed holding revived");
        offer = bid();
        me.Money = 0;
        desk.Refresh(game, Date(0));
        me.Money = 100000000;
        Check(desk.Pending(me).Count == 0, "Unfunded buyer signature survived");
        offer = bid();
        WriteDictionary saved = new WriteDictionary();
        council.Save(saved);
        council.Load(saved);
        Start();
        Check(desk.Pending(me).Count == 0 && desk.Reply(game, Date(0), seller, offer, "accept", 0) == null &&
            desk.Propose(game, Date(0), me, first, 10, 50000) == null, "Approval survived session boundary");
        offer = bid();
        desk.Refresh(game, Date(2));
        Check(desk.Pending(me).Count == 1, "Expired before deadline month ended");
        desk.Refresh(game, Date(3));
        Check(desk.Pending(me).Count == 0 && desk.Recent(me).First().Contains("Expired") && issuer.Trades == 0, "Expired trade moved funds");
        council.Stop("Off");
        Check(!desk.Route(game, block) && !desk.PlayerQuotes(game, Date(3), true).Any(), "Stock routing after Stop");
    }

    void FirstPosition()
    {
        Company me = game.MyCompany;
        me.Money = 10000000;
        var buyer = Rival(2, 90);
        var block = Stake(me, game.simulation.PrivateInvestors, 5000);
        Start();
        uint target = EquityId(buyer, "buy_private");
        Check(!Accepts(buyer.ID, Order("buy", target, 1)) && !Accepts(buyer.ID, Order("buy_private", target, 501)),
            "Wrong transaction type or quantity");
        me.Money += 100;
        Check(Finish(0, buyer.ID, Order("buy_private", target, 10)).Status == "rejected" && block.Shares == 5000,
            "Market purchase exceeded authorization");
        council.Begin(game, Date(1));
        target = EquityId(buyer, "buy_private");
        Check(Finish(1, buyer.ID, Order("buy_private", target, 10)).Status == "applied" && block.Shares == 4990 &&
            buyer.Money == 90000000 - 10000.10 && me.Money == 10000100 && council.Shares.Incoming(me) == 0, "Private fill or issuer balance");
        council.Begin(game, Date(2));
        var briefing = Briefing.Build(Report())[buyer.ID];
        Check(Json.Write(briefing.Opening["holdings"]).Contains(me.Name), "Player position missing during cooldown");
    }

    void ShareSales()
    {
        Company me = game.MyCompany;
        var buyer = Rival(2, 90);
        var issuer = Rival(3, 50);
        var block = Stake(issuer, me, 1000);
        Start();
        var desk = council.Shares;
        ShareQuote sale = desk.PlayerQuotes(game, Date(0), false).Single(q => q.Buyer == buyer);
        Check(desk.Propose(game, Date(0), me, sale, 100, 550000) != null && issuer.Trades == 0, "Player sale settled immediately");
        council.Begin(game, Date(1));
        var reports = Briefing.Build(Report());
        Check(Json.Write(reports[buyer.ID].Opening).Contains("incoming") && !Json.Write(reports[issuer.ID].Opening).Contains("incoming"),
            "Trade inbox absent or disclosed to issuer");
        uint target = EquityId(buyer, "incoming");
        Check(Finish(1, buyer.ID, Order("accept", target, 0)).Status == "applied" && me.Money == 550000 &&
            buyer.Money == 89450000 && block.Shares == 900 && issuer.Trades == 1, "Buyer acceptance");
        Check(desk.SellPrivate(game, Date(1), block, 10, 1) == null &&
            desk.SellPrivate(game, Date(1), block, 10, 50000) != null && block.Shares == 890 && me.Money == 600000 &&
            issuer.NewStock.Any(s => s.Buyer == game.simulation.PrivateInvestors && s.Shares == 10), "Private settlement");
    }

    void PlayerShares()
    {
        Company me = game.MyCompany;
        me.Money = 500000;
        var seller = Rival(2, 60);
        var issuer = Rival(3, 50);
        var block = Stake(issuer, seller, 1000);
        Start();
        var desk = council.Shares;
        var quote = desk.PlayerQuotes(game, Date(0), true).Single();
        game.Loans.Add(new Loan { Months = 5, Monthly = 50000 });
        Check(desk.Propose(game, Date(0), me, quote, 60, 300000) == null, "Spent loan reserve");
        Check(desk.Propose(game, Date(0), me, quote, 60, 230000) != null && issuer.Trades == 0, "Player bid settled immediately");
        var first = desk.Pending(me).Single();
        council.Begin(game, Date(1));
        uint id = EquityId(seller, "incoming");
        Check(Finish(1, seller.ID, Order("counter", id, 249999)).Status == "applied", "Seller could not counter");
        var counter = desk.Pending(me).Single();
        Check(first.Id != counter.Id && counter.Shares == 60 && counter.Total == 249999 && counter.Receiver == me &&
            desk.Reply(game, Date(1), seller, first, "accept", 0) == null && issuer.Trades == 0, "Superseded offer settled");
        issuer.Money += 1000000;
        Check(counter.Quote.ReferenceTotal(60) == 306000 && counter.Total == 249999, "Live price changed the signed consideration");
        me.Money--;
        Check(desk.Reply(game, Date(1), me, counter, "accept", 0) != null && issuer.Trades == 1 && me.Money == 250000 &&
            seller.Money == 60249999 && block.Shares == 940 && desk.Reply(game, Date(1), me, counter, "accept", 0) == null,
            "Wrong agreed price, failed player acceptance or duplicate settlement");
        WriteDictionary data = new WriteDictionary();
        council.Save(data);
        council.Load(data);
        seller.LeadDesigner = new Employee { Name = "Successor" };
        Check(desk.Recent(seller).Single().Contains("Settled") && desk.Recent(me).Count == 1 && desk.Recent(issuer).Count == 0,
            "Factual history lost after succession or leaked to issuer");
    }
}
