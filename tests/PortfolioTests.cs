using System;
using System.Collections.Generic;
using QoLInc;

class PortfolioTests
{
    readonly Company me = new Company { Name = "Inc Inc" };
    readonly Company other = new Company { Name = "Studio" };
    readonly Portfolio book = new Portfolio();
    readonly List<SoftwareProduct> market = new List<SoftwareProduct>();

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
        book.Refresh(market, me);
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
        book.Refresh(market, me);
        Check(book.Selected.Product == old && !book.Selected.CanExpand, "Stale rival after archive");
        old.DevCompany = other;
        book.Refresh(market, me);
        Check(book.Selected.Product == current && !Portfolio.Owned(old, me), "Sold product kept its actions");
        market.Clear();
        book.Refresh(market, me);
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
        book.Refresh(market, me);
        book.Order = (a, b) => a.Userbase.CompareTo(b.Userbase);
        book.Toggle(os);
        Check(book.Rows.Count == 4 && book.Rows[1].Product.Name == "Third" &&
            book.Rows[0].Share == 100.0 / 300, "Top three should be ranked before sorting, without changing share");
        ReleaseRow pressed = book.Rows[1];
        book.Refresh(market, me);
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

    void History()
    {
        SoftwareProduct product = Add("New", new SoftwareCategory { Name = "Tools" }, 0, me);
        book.Refresh(market, me);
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
    }

    public static void Run()
    {
        new PortfolioTests().Markets();
        new PortfolioTests().RivalLimit();
        new PortfolioTests().History();
        Console.WriteLine("Passed: portfolio comparisons, filtering, sorting, market share, selection, transfers and sales history.");
    }
}
