using System;
using System.Collections.Generic;

partial class Company
{
    public Dictionary<string, List<float>> Cashflow = new Dictionary<string, List<float>>();
    public bool LeadBidHappening = false;
    public int GetLocalLatestResearch(string spec, int fallback) { return fallback; }
}

partial class GameSettings
{
    public string[] Unlocked = new string[0];
    public string[] GetUnlockedSpecializations(Employee.EmployeeRole role) { return Unlocked; }
}

partial class MarketSimulation
{
    public static MarketSimulation Active;
    public HashSet<Employee> FreeLeads = new HashSet<Employee>();
    public Dictionary<string, List<TechLevel>> TechLevels = new Dictionary<string, List<TechLevel>>();
    public Dictionary<string, float> TechComplexity = new Dictionary<string, float>();
    public float GetTechMonths(string field) { return TechComplexity[field]; }
    public int Researchers;
    public int GetAIResearching(string spec) { return Researchers; }
    public float GetMaxAwareness(SoftwareProduct p) { return 80; }
}

class HUD
{
    public static HUD Instance = new HUD();
    public DealWindow dealWindow = new DealWindow();
}
class DealWindow
{
    public List<object> Active = new List<object>();
    public List<object> GetActiveDealsPerformance() { return Active; }
}
class WorkDeal
{
    public enum WorkType { Marketing }
    public WorkType workType = WorkType.Marketing;
    public object WorkItem;
}
class MarketingPlan
{
    public static float PostMarketingPrice = 1000;
    public SoftwareProduct TargetProduct;
}
partial class SoftwareCategory { public float Retention = 1; }
partial class SoftwareProduct
{
    public bool OpenSource = false;
    public float Marketing, Awareness, Expense;
    public enum LossType { Marketing }
    public float GetRealAwareness() { return Awareness; }
    public void AddToMarketing(float value) { Marketing += value; }
    public void AddLoss(float amount, LossType type, bool immediately, bool network)
    {
        if (!immediately || network || type != LossType.Marketing) throw new Exception("Bad marketing expense");
        Expense += amount;
    }
}

static class GameData
{
    public static float ProjectDevTimeGeneric(int months) { return months; }
    public static int GetOptimalEmployees(int months) { return months / 2; }
}
class DifficultyValues
{
    public static DifficultyValues Difficulty = new DifficultyValues();
    public float ResearchAggressiveness = .5f;
}

partial class SimulatedCompany
{
    public bool Searched;
    public void FindNewLead(SDateTime now, bool poachPlayer)
    {
        if (poachPlayer) throw new Exception("Player poaching");
        foreach (Employee free in MarketSimulation.Active.FreeLeads)
        {
            if (free.Creativity <= .85f || free.CreativityKnown < 1 || free.GetAge(now) > Employee.RetirementAge - 2) continue;
            if (Array.Exists(Type.Supported, type => !free.LeadSpecializationFix.ContainsKey(type.Name) ||
                free.LeadSpecializationFix[type.Name] < 1)) continue;
            free.RefreshUpfrontDemand(false);
            if (free.UpfrontDemand + free.GetDemandPrices(false) >= Money * .1f) continue;
            LeadDesigner = free;
            free.Employ(this, now, false, false);
            Searched = true;
            return;
        }
        throw new Exception("Fallback recruitment");
    }
    public float FocusLeft = 1;
    public TechResearch SpecResearch;
    public class TechResearch
    {
        public string Spec;
        public int Year;
        public SDateTime ETA;
        public TechLevel Patent;
        public TechResearch(string spec, SDateTime eta, int year) { Spec = spec; ETA = eta; Year = year; }
    }
    private double GetProductMonthlyCost(ProductPrototype project)
    {
        return 16000.0 / GameSettings.DaysPerMonth;
    }

    public partial class ProductPrototype
    {
        public SimulatedCompany DevCompany;
        public bool DevStarted, Deal, PrintDeal;
        public bool Released = false, InHouse = false;
        public uint PhysicalCopies = 0;
        public float DevTimeLeft;
        public SDateTime DevStart;
        public bool IsInDeal() { return Deal; }
    }
}

class LeadDesignDemands { public enum Demand { GoldenHandshake } }
partial class Employee
{
    public enum EmployeeRole { Designer }
    public static float AverageWage = 5000;
    public static int RetirementAge = 65;
    public Company MyEmployer;
    public SDateTime Hired = new SDateTime();
    public bool PreviousEmployment, Handshake, Cleaned;
    public bool Retired = false;
    public float CreativityKnown = 1, Salary = 5000, UpfrontDemand;
    public MarketSimulation Market;
    public Dictionary<string, float> LeadSpecializationFix = new Dictionary<string, float>();
    public int GetAgeFlat(SDateTime now) { return 35; }
    public float GetAge(SDateTime now) { return 35; }
    public bool HasDemanded(LeadDesignDemands.Demand demand) { return Handshake; }
    public float GetMonthlySalary(object team) { return Salary; }
    public float GetDemandPrices(bool transfer) { return 10000; }
    public void RefreshUpfrontDemand(bool transfer) { UpfrontDemand = PreviousEmployment ? 12 * Salary : 0; }
    public void Dismiss(bool transfer) { Dismissed = true; }
    public void CleanUp() { Cleaned = true; }
    public void Employ(Company firm, SDateTime now, bool transfer, bool offshore)
    {
        if (transfer || offshore || !Market.FreeLeads.Remove(this)) throw new Exception("Bad succession");
        MyEmployer = firm;
        Hired = now;
        firm.Money -= UpfrontDemand + GetDemandPrices(transfer);
        UpfrontDemand = 0;
    }
}
