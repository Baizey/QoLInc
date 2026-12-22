using System;
using System.Collections.Generic;
using QoLInc;

class PortfolioTests
{
    readonly Company me = new Company { Name = "Inc Inc" };
    readonly Company other = new Company { Name = "Studio" };
    readonly Portfolio book = new Portfolio();
    readonly List<SoftwareProduct> market = new List<SoftwareProduct>();
    readonly List<DistributionPlatform> stores = new List<DistributionPlatform>();

    void Refresh() { book.Refresh(market, me, stores, 1000, null); }

    SoftwareProduct Add(string name, SoftwareCategory category, int users, Company company)
    {
        SoftwareProduct product = new SoftwareProduct { Name = name, Category = category,
            DevCompany = company, Userbase = users, ID = (uint)market.Count + 1 };
        market.Add(product);
        return product;
    }

    static void Check(bool ok, string error)
    {
        if (!ok) throw new Exception(error);
    }

    void Markets()
    {
        SoftwareCategory editors = new SoftwareCategory { Name = "2D Editor" };
        SoftwareCategory systems = new SoftwareCategory { Name = "Operating System" };
        SoftwareProduct old = Add("Editor 2", editors, 10, me);
        SoftwareProduct current = Add("Editor 3", editors, 40, me);
        SoftwareProduct os = Add("OS", systems, 100, me);
        SoftwareProduct paint = Add("Paint", editors, 35, other);
        SoftwareProduct node = Add("Node", systems, 400, other);
        Add("Hidden", editors, 15, me).PlayerArchived = true;
        Add("Unreleased", editors, 900, other).IsMock = true;
        Add("Internal", editors, 900, me).InHouse = true;
        Add("Gone", editors, 900, other).Archived = true;
        Add("Other category", new SoftwareCategory { Name = editors.Name }, 900, other);
        Refresh();
        Check(book.Count == 3 && book.Rows.Count == 3 && book.Selected.Product == os, "Wrong initial products");
        book.Toggle(current);
        book.Toggle(os);
        Check(book.Rows.Count == 5 && book.Rows[1].Product == node && book.Rows[3].Product == paint,
            "Markets interleaved or included an unrelated product");
        Check(book.Rows[0].Share == .2 && book.Rows[2].Share == .4 && book.Rows[3].Share == .35,
            "Market share must count active users, not visible rows");
        book.Selected = book.Rows[3];
        book.ToggleAll();
        book.Order = (a, b) => a.Userbase.CompareTo(b.Userbase);
        book.Rebuild();
        Check(book.AllExpanded() && book.Rows.Count == 6 && book.Rows[0].Product == old &&
            book.Rows[1].Product == paint && book.Selected == book.Rows[3], "Lost the rival's parent on sort");
        book.Toggle(current);
        Check(book.Selected.Product == current && !book.Selected.Rival && book.Rows[1].Product == paint,
            "Collapsing a selected rival affected another release");
        book.Query = "nOdE";
        book.Rebuild();
        Check(book.Count == 1 && book.Rows[0].Owner == os && book.Rows[1].Product == node,
            "Rival search lost the context release");
        book.Query = "2d editor";
        book.Rebuild();
        Check(book.Count == 2 && book.Rows.Count == 3 && book.Rows[0].Share == .1,
            "Category search changed the expansion state or market denominator");
        book.Query = "";
        book.Selected = book.Rows[1];
        paint.Archived = true;
        Refresh();
        Check(book.Selected.Product == old && !book.Selected.CanExpand, "Stale rival after archive");
        old.DevCompany = other;
        Refresh();
        Check(book.Selected.Product == current && !Portfolio.Owned(old, me), "Sold product kept its actions");
        market.Clear();
        Refresh();
        Check(book.Selected == null && book.Rows.Count == 0 && !book.AllExpanded(), "Stale empty selection");
    }

    void RivalLimit()
    {
        SoftwareCategory systems = new SoftwareCategory { Name = "Operating System" };
        SoftwareProduct os = Add("OS", systems, 100, me);
        SoftwareProduct small = Add("Indie", systems, 10, other);
        Add("Second", systems, 70, other);
        Add("First", systems, 80, other);
        Add("Third", systems, 40, other);
        Refresh();
        book.Order = (a, b) => a.Userbase.CompareTo(b.Userbase);
        book.Toggle(os);
        Check(book.Rows.Count == 4 && book.Rows[1].Product.Name == "Third" &&
            book.Rows[0].Share == 100.0 / 300, "Top three should be ranked before sorting, without changing share");
        ReleaseRow pressed = book.Rows[1];
        Refresh();
        Check(pressed.SameTarget(book.Rows[1]), "Refresh invalidated the same product");
        book.AllRivals = true;
        book.Rebuild();
        Check(book.Rows.Count == 5 && book.Rows[1].Product == small && !pressed.SameTarget(book.Rows[1]),
            "Rebound row accepted an old press");
        book.AllRivals = false;
        book.Query = "Indie";
        book.Rebuild();
        Check(book.Rows.Count == 2 && book.Rows[1].Product == small, "Search missed a minor rival");
    }

    void Distribution()
    {
        SoftwareCategory category = new SoftwareCategory { Name = "Tools" };
        SoftwareProduct app = Add("Editor", category, 12, me);
        SoftwareProduct own = new SoftwareProduct { ID = 9, Name = "Mall", Userbase = 20, InHouse = true, DevCompany = me };
        SoftwareProduct rival = new SoftwareProduct { ID = 10, Name = "Bazaar", Userbase = 60, DevCompany = other };
        stores.Add(new DistributionPlatform { Owner = other, Software = rival, MarketShare = .5f });
        Refresh();
        Check(book.Count == 1 && book.Selected.Product == app && book.Selected.CanManage(me), "No store yet");
        me.Distribution = new DistributionPlatform { Owner = me, Software = own, MarketShare = .125f };
        stores.Add(me.Distribution);
        stores.Add(me.Distribution);
        Refresh();
        Check(book.Count == 2 && book.Selected.Product == app && book.Rows[0].Product == own &&
            book.Rows[0].Share == .125 && book.Share(app) == 1, "Platform and category shares mixed");
        book.Toggle(own);
        ReleaseRow store = book.Rows[0];
        Check(store.CanManage(me) && book.Rows[1].Product == rival && !book.Rows[1].CanManage(me) &&
            book.Rows[1].Share == .5, "Wrong store ownership, rivals or share");
        book.Query = "studio";
        book.Selected = book.Rows[1];
        Refresh();
        Check(book.Count == 1 && book.Selected.Product == rival && book.Selected.Platform == stores[0], "Store search lost selection");
        me.Distribution.Software = new SoftwareProduct { ID = own.ID, Name = "Mall 2", DevCompany = me };
        Check(!store.CanManage(me), "Old platform software still actionable");
        book.Query = "distribution";
        Refresh();
        Check(book.Count == 1 && book.Selected.CanManage(me) && !store.SameTarget(book.Selected), "Replacement kept old presses");
        me.Distribution = null;
        Check(!book.Selected.CanManage(me), "Closed platform still actionable");
        stores.Clear();
        Refresh();
        Check(book.Selected == null, "Retained removed platform");
    }

    void StoreFigures()
    {
        SoftwareProduct app = Add("Editor", new SoftwareCategory(), 12, me);
        app.Income = 67;
        SoftwareProduct own = new SoftwareProduct { ID = 9, Name = "Mall", Userbase = 32, Income = -999 };
        SoftwareProduct rival = new SoftwareProduct { ID = 10, Name = "Other", Userbase = 44 };
        me.Distribution = new DistributionPlatform { Owner = me, Software = own, MarketShare = .25f, ActualUsers = 575 };
        stores.Add(me.Distribution);
        stores.Add(new DistributionPlatform { Owner = other, Software = rival, ActualUsers = 700 });
        book.Refresh(market, me, stores, 1000, -250);
        Check(book.ReviewOrReach(own) == .575 && book.ReviewOrReach(rival) == .7 && book.Share(own) == .25,
            "Store reach must use platform consumers, not active users, sales share or combined reach");
        Check(book.PastDay(app) == 67 && book.PastDay(own) == -250 && !book.PastDay(rival).HasValue,
            "Leaked store finances or used the platform software's income");
        Check(!book.ReviewOrReach(app).HasValue, "Unreviewed app was scored");
        app.PositiveReviews = 3;
        app.NegativeReviews = 1;
        app.ReviewScore = .75f;
        Check(book.ReviewOrReach(app) == .75, "Normal review replaced by reach");
        book.Refresh(market, me, stores, 0, null);
        Check(!book.ReviewOrReach(own).HasValue && !book.PastDay(own).HasValue, "Missing data should not be zero");
        book.Refresh(market, me, stores, 500, 0);
        Check(book.ReviewOrReach(own) == 1 && book.PastDay(own) == 0, "Reach cap or genuine zero income lost");
    }

    static void CloseDay(StoreAccounts accounts, GameSettings game, int today)
    {
        SDateTime.Clock = today * 1440;
        accounts.CloseDay(game);
    }

    void StoreBills()
    {
        int clock = SDateTime.Clock;
        GameSettings game = new GameSettings { MyCompany = me };
        me.Distribution = new DistributionPlatform { Owner = me };
        StoreAccounts accounts = new StoreAccounts();
        Dictionary<string, float> fees = new Dictionary<string, float>();
        Dictionary<string, float> deals = new Dictionary<string, float>();
        game.BillsNext.Add(Company.TransactionCategory.Distribution, fees);
        game.BillsNext.Add(Company.TransactionCategory.Deals, deals);
        fees.Add("Digital store cut", -700);
        fees.Add("Physical store cut", -900);
        deals.Add("Unrelated", 2000);
        Check(new StoreStatement(game.BillsNext).Net == 0, "Unrelated transactions counted");
        fees.Add("Digital store", 200);
        CloseDay(accounts, game, 2);
        Check(!accounts.PastDay(game).HasValue, "Mid-month load fabricated a daily amount");
        fees["Digital store"] = 250;
        deals.Add("ExclusivityDeal", -300);
        CloseDay(accounts, game, 3);
        Check(accounts.PastDay(game) == -250, "Past day didn't subtract exclusivity purchases");
        fees["Digital store"] = 290;
        CloseDay(accounts, game, 4);
        game.BillsCurrent = game.BillsNext;
        game.BillsNext = new Dictionary<Company.TransactionCategory, Dictionary<string, float>>();
        Check(accounts.PastDay(game) == 40 && new StoreStatement(game.BillsCurrent).Net == -10,
            "Daily or monthly total lost at rollover");
        CloseDay(accounts, game, 5);
        Check(accounts.PastDay(game) == 0, "First day carried a prior month balance");
        me.Distribution = new DistributionPlatform { Owner = me };
        Check(!accounts.PastDay(game).HasValue, "Replaced store inherited old daily amount");
        CloseDay(accounts, game, 6);
        Check(!accounts.PastDay(game).HasValue, "Delta computed across stores");
        CloseDay(accounts, game, 8);
        Check(!accounts.PastDay(game).HasValue, "Skipped day produced a multi-day delta");
        accounts = new StoreAccounts();
        game.BillsNext.Add(Company.TransactionCategory.Distribution, fees);
        CloseDay(accounts, game, 9);
        Check(accounts.PastDay(game) == 290, "First completed day lacks a zero baseline after load");
        GameSettings.DaysPerMonth = 1;
        Check(new StoreAccounts().PastDay(game) == -10, "One-day months can use the completed bill on load");
        me.Distribution = new DistributionPlatform { Owner = me };
        Check(!accounts.PastDay(game).HasValue, "One-day replacement inherited prior fees");
        me.Distribution.Founded = SDateTime.Now();
        Check(!new StoreAccounts().PastDay(game).HasValue, "Newly founded store inherited prior fees on load");
        GameSettings.DaysPerMonth = 4;
        fees["Digital store"] = 320;
        CloseDay(accounts, game, 10);
        fees["Digital store"] = 330;
        CloseDay(accounts, game, 11);
        Check(accounts.PastDay(game) == 10, "Replacement didn't accumulate its own daily fees");
        SDateTime.Clock += 1440;
        Check(!accounts.PastDay(game).HasValue, "Stale daily net survived a skipped day");
        SDateTime.Clock = clock;
    }

    void History()
    {
        SoftwareProduct product = Add("New", new SoftwareCategory { Name = "Tools" }, 0, me);
        Refresh();
        Check(book.Selected.Share == 0, "Empty market has no share");
        long[] samples = { 7, 7, 7 };
        Portfolio.Sales(product, samples);
        Check(samples[0] == 0 && samples[2] == 0, "Pooled graph retained old data");
        product.Physical.Add(10);
        product.Digital.AddRange(new int[] { 1, 2, 3, 4 });
        Portfolio.Sales(product, samples);
        Check(samples[0] == 2 && samples[1] == 3 && samples[2] == 14, "Wrong sales order or channel alignment");
        product.Physical.Add(int.MaxValue);
        Portfolio.Sales(product, samples);
        Check(samples[2] == (long)int.MaxValue + 4, "Combined sales overflowed");
        product.UnitSum = 200;
        product.TotalPhysical = 37;
        Check(Portfolio.DigitalUnits(product) == 163, "Physical copies counted as digital");
        product.SubscriptionBased = true;
        product.SubscriptionSum = 50;
        Portfolio.Sales(product, samples);
        Check(samples[2] == 4 && Portfolio.DigitalUnits(product) == 13, "Subscribers counted as new unit sales");
        product.TotalPhysical = 51;
        Check(Portfolio.DigitalUnits(product) == 0, "Inconsistent sales underflowed");
    }

    public static void Run()
    {
        new PortfolioTests().Markets();
        new PortfolioTests().RivalLimit();
        new PortfolioTests().Distribution();
        new PortfolioTests().StoreFigures();
        new PortfolioTests().StoreBills();
        new PortfolioTests().History();
        Console.WriteLine("Passed: portfolio comparisons, store reach and net fees, filtering, sorting, market share, selection, transfers and sales history.");
    }
}
