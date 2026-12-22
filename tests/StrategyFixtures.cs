using System;
using System.Collections.Generic;

partial class MarketSimulation
{
    public Random Random = new Random(0);
    public Dictionary<string, SoftwareType> SoftwareTypes = new Dictionary<string, SoftwareType>();
    public SoftwareType DigitalDistSoft = new SoftwareType();
    public List<SoftwareProduct> Products = new List<SoftwareProduct>();
    public IEnumerable<SoftwareProduct> GetAllProducts(bool archived) { return Products; }
    public SoftwareProduct GetProduct(uint id, bool mock, bool threaded, bool distribution)
    {
        return Products.Find(p => p.ID == id);
    }
    public string GenerateFrameworkName(Random rng) { return "Test framework"; }
    public string GenerateProductName(SoftwareCategory category, Random rng, bool preSim) { return "Fresh"; }
    public string GenerateProductSequalName(string name, bool force) { return name + " II"; }
}

partial class SoftwareProduct
{
    public SoftwareType Type;
    public float Price, OriginalPrice;
    public bool Traded, HasSequel, DesignerOwned;
    public Employee LeadDesigner;
    public object Publishing;
    public double[] Submarkets = new double[] { .25, .75 };
    public int PriceChanges;
    public bool ChangePrice(float value) { PriceChanges++; Price = value; return true; }
}

class FeatureBase { public string Spec; }
class TechLevel
{
    public int Year;
    public static void CleanTechLevels(Dictionary<string, TechLevel> levels, FeatureBase[] features) { }
}
static class Utilities
{
    public static float GetMarketingEffort(float retention) { return 100; }
    public static float MapRange(float x, float a, float b, float c, float d, bool clamp) { return c + (d - c) * (x - a) / (b - a); }
    public static float RandomGaussClamped(float mean, float deviation, Random rng) { return mean; }
}

partial class SoftwareCategory
{
    public bool Hardware, Hidden;
    public float Iterative = .8f;
    public int UnlockYear;
    public bool IsUnlocked(int year) { return year >= UnlockYear; }
}

class SoftwareType
{
    public string Name;
    public Dictionary<string, FeatureBase> Features = new Dictionary<string, FeatureBase>();
    public bool OSSpecific;
    public int Designs;
    public string[] Required = new string[0];
    public Dictionary<string, SoftwareCategory> Categories = new Dictionary<string, SoftwareCategory>();
    public bool IsUnlocked(int year) { return true; }
    public bool ForceIssueBool(string category, Dictionary<string, SoftwareProduct> needs, SoftwareProduct[] os) { return false; }
    public HashSet<string> GetValidSpecs(SoftwareProduct[] os) { return null; }
    public string[] GetNeeds(FeatureBase[] features, string category) { return Required; }
    public FeatureBase[] GenerateFeatures(float tolerance, SoftwareCategory category, Dictionary<string, SoftwareProduct> needs,
        Dictionary<string, TechLevel> techs, HashSet<string> specs, SDateTime now, double[] targets, Random rng, bool online)
    {
        Designs++;
        return new FeatureBase[] { new FeatureBase() };
    }
    public float DevTime(FeatureBase[] features, SoftwareCategory category, Company company, Dictionary<string, TechLevel> techs,
        SoftwareProduct[] systems, object framework, bool newFramework, SoftwareProduct predecessor) { return 12; }
}

class CompanyType
{
    public bool Frameworks = true;
    public SoftwareType[] Supported = new SoftwareType[0];
    public SoftwareType[] GetDistinctTypes(SDateTime time) { return Supported; }
}
class SoftwareFramework { }
partial class SimulatedCompany
{
    public List<SoftwareProduct> Products = new List<SoftwareProduct>();
    public readonly CompanyType Type = new CompanyType();
    public bool RejectConstructor;
    public static SoftwareFramework FindFramework(Company company, SoftwareCategory category, SDateTime now, float savvy)
    {
        return null;
    }
    public void MakeTransaction(double value, TransactionCategory category, bool taxed, string bill, bool valuated)
    {
        if (category != TransactionCategory.Marketing || !taxed || bill != null || valuated) throw new Exception("Wrong reversal");
        Money += value;
    }
    public partial class ProductPrototype
    {
        public string Name;
        public SoftwareType Type;
        public SoftwareCategory Category;
        public SoftwareProduct SequelTo;
        public string NewFramework;
        public SDateTime ReleaseDate = new SDateTime();
        public ProductPrototype(string name, SoftwareType type, SoftwareCategory category, Dictionary<string, SoftwareProduct> tools,
            SoftwareProduct[] os, double code, double art, double codeQuality, double artQuality, float price, bool subscription,
            double[] audience, SimulatedCompany owner, bool inHouse, float reception, SoftwareProduct predecessor,
            FeatureBase[] features, Dictionary<string, TechLevel> techs, double loss, object framework, string newFramework)
        {
            if (loss != 10000 || reception != 1 || price <= 0 || audience.Length == 0 || features.Length == 0 || inHouse)
                throw new Exception("Invalid project order");
            if (owner.RejectConstructor) throw new InvalidOperationException("Rejected native design");
            DevCompany = owner;
            NewFramework = newFramework;
            Name = name;
            Type = type;
            Category = category;
            SequelTo = predecessor;
        }
    }
    public List<ProductPrototype> Releases = new List<ProductPrototype>();
    public List<ProductPrototype> ProjectQueue = new List<ProductPrototype>();
    public bool Compatible = true;
    public bool CompatibleSoftware(string type, string category) { return Compatible; }
    public bool CanMakeSequel(SoftwareProduct p) { return !p.HasSequel && p.DevCompany == this; }
    public float GetReputation(SoftwareCategory category) { return .55f; }
    public Dictionary<string, SoftwareProduct> ChooseNeeds(SoftwareType type, string name, SDateTime now)
    {
        return new Dictionary<string, SoftwareProduct>();
    }
    public SoftwareProduct[] ChooseOS(SoftwareType type, SDateTime now) { return null; }
    public static Dictionary<string, TechLevel> PickTechs(SoftwareCategory category, SDateTime now,
        Dictionary<string, SoftwareProduct> needs, object framework, Company company) { return new Dictionary<string, TechLevel>(); }
    public static double[] PickMarketFocus(SoftwareCategory category, float accuracy, SDateTime now) { return new double[] { 1 }; }
    public static float PickPrice(SoftwareType type, SoftwareCategory category, bool subscription, FeatureBase[] features,
        Dictionary<string, TechLevel> levels, float savvy) { return 60; }
    public double PickQuality(bool art, bool progress) { return .75; }
    public KeyValuePair<double, double> Premarket(float duration)
    {
        Money -= 10000;
        return new KeyValuePair<double, double>(1, 10000);
    }
}
