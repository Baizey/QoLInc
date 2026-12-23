using System;
using System.Collections.Generic;

class Loan { public int Months; public double Monthly; }

partial class GameSettings
{
    public List<Loan> Loans = new List<Loan>();
    public MarketSimulation simulation = new MarketSimulation();
    public bool IsNetworkMode, EditMode, CampaignMode, PreSimActive;
}

partial class MarketSimulation
{
    public Company PrivateInvestors = new Company();
    public bool SimulateCompanies = true;
    public Dictionary<uint, SimulatedCompany> Companies = new Dictionary<uint, SimulatedCompany>();
    public List<DistributionPlatform> DistributionPlatforms = new List<DistributionPlatform>();
}

partial class Employee
{
    public string Name;
    public string FullName { get { return Name; } }
    public string[] PersonalityTraits;
    public SDateTime BirthDate = new SDateTime();
    public float Creativity = .5f;
}

partial class DistributionPlatform
{
    public bool Open = true;
    public float Cut;
    public int Changes;
    public static float AcceptableCut(float share) { return Math.Min(.30f, .05f + share * .625f); }
    public float GetCut() { return Cut; }
    public void SetCut(float cut, bool fromNetwork) { Cut = cut; Changes++; }
}

class NewStock
{
    public Company Seller, Buyer;
    public double ShareWorth { get { return Seller.GetShareWorth(true); } }
    public uint Shares;
}

partial class Company
{
    public uint ID, Fans, Shares = 10000;
    public SDateTime Founded = new SDateTime();
    public int Trades;
    public double GetShare()
    {
        double portion = 1;
        foreach (NewStock block in NewStock) portion -= (double)block.Shares / Shares;
        return portion;
    }
    public bool Player, Bankrupt, Subsidiary;
    public int StockQuarantine;
    public SDateTime? TakeOver;
    public double Money;
    public List<NewStock> NewStock = new List<NewStock>();
    public bool IsSubsidiary() { return Subsidiary; }
    public bool CanMakeTransaction(double amount) { return Money + amount >= 0; }
    public double GetCompanyShares(Company owner)
    {
        NewStock block = NewStock.Find(s => s.Buyer == owner);
        return block == null ? 0 : (double)block.Shares / Shares;
    }
    public int Valuations;
    public double GetShareWorth(bool includeStocks) { Valuations++; return Money / Shares; }
    public bool CanOwnStock(Company buyer) { return buyer.GetCompanyShares(this) == 0; }
    public bool TradeStock(Company buyer, uint shares, SDateTime time, double? offer, NewStock block)
    {
        if (block.Seller != this || !NewStock.Contains(block) || block.Shares < shares || shares == 0 || !offer.HasValue || offer.Value <= 0)
            throw new Exception("Invalid transfer");
        Trades++;
        double cost = offer.Value;
        buyer.Money -= cost;
        block.Buyer.Money += cost;
        block.Shares -= shares;
        if (block.Shares == 0) NewStock.Remove(block);
        if (buyer == this) { Shares -= shares; return true; }
        NewStock position = NewStock.Find(s => s.Buyer == buyer);
        if (position == null) NewStock.Add(new NewStock { Buyer = buyer, Seller = this, Shares = shares });
        else position.Shares += shares;
        return true;
    }
}

partial class SimulatedCompany : Company
{
    public bool CampaignProtected;
    public bool Autonomous = true;
    public Employee LeadDesigner;
    public float BusinessSavy = .5f;
    public double BudgetUsed;
    public bool CanTakeStockFrom() { return true; }
    public double GetStockBudget(double needed) { return Math.Max(0, Math.Min((Money - 20000000) * .3 - BudgetUsed, needed)); }
}

static class MarketFormatting
{
    public static string Currency(this double value) { return value.ToString("N0"); }
}
