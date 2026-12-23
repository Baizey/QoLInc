using System;
using System.Collections.Generic;

namespace UnityEngine
{
    static class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
    }
}

partial class MarketSimulation
{
    public Random Random = new Random(0);
    public Dictionary<string, SoftwareType> SoftwareTypes = new Dictionary<string, SoftwareType>();
    public SoftwareType DigitalDistSoft = new SoftwareType();
    public List<SoftwareProduct> Products = new List<SoftwareProduct>();
    public IEnumerable<SoftwareProduct> GetAllProducts(bool archived) { return Products; }
    public float GetIdealMarketPrice(SoftwareCategory category, bool subscription) { return subscription ? 8 : 100; }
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
    public SoftwareProduct Sequel;
    public FeatureBase[] Features = new FeatureBase[0];
    public Dictionary<string, TechLevel> TechLevels = new Dictionary<string, TechLevel>();
    public SDateTime Release;
    public double RealQuality = 1;
    public float Price, OriginalPrice;
    public bool Traded, HasSequel, DesignerOwned;
    public Employee LeadDesigner;
    public object Publishing;
    public double[] Submarkets = new double[] { .25, .75 };
    public int PriceChanges;
    public bool ChangePrice(float value) { PriceChanges++; Price = value; return true; }
}

class FeatureBase
{
    public string Spec;
    public int? Unlock = null;
    public Dictionary<string, int> SoftwareCategories = null;
    public bool IsCompatible(string category) { return SoftwareCategories == null || SoftwareCategories.ContainsKey(category); }
    public virtual bool IsForced(string category) { return false; }
    public bool IsUnlocked(Dictionary<string, TechLevel> techs, SoftwareCategory category) { return !Unlock.HasValue; }
}
class SpecFeature : FeatureBase
{
    public bool Optional, CategoryOnly;
    public bool Forced { get { return !Optional && !CategoryOnly; } }
    public string[] Dependencies = new string[0];
    public override bool IsForced(string category) { return !Optional; }
}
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
    public float Iterative = .8f, TimeScale = 1;
    public double PerceivedValue(IList<FeatureBase> features, Dictionary<string, TechLevel> techs) { return 1; }
    public int UnlockYear;
    public bool IsUnlocked(int year) { return year >= UnlockYear; }
}

class SoftwareType
{
    public string Name;
    public Dictionary<string, FeatureBase> Features = new Dictionary<string, FeatureBase>();
    public bool OSSpecific;
    public bool SupportsOS(string name) { return OSSpecific && name == "Computer"; }
    public bool HasSpec(string spec)
    {
        foreach (FeatureBase feature in Features.Values)
            if (feature is SpecFeature && feature.Spec == spec) return true;
        return false;
    }
    public int Designs, ValidSpecChecks;
    public string[] Required = new string[0];
    public Dictionary<string, SoftwareCategory> Categories = new Dictionary<string, SoftwareCategory>();
    public bool IsUnlocked(int year) { return true; }
    public bool ForceIssueBool(string category, Dictionary<string, SoftwareProduct> needs, SoftwareProduct[] os)
    {
        return ForceIssue(category, needs, os) != null;
    }
    public string ForceIssue(string category, Dictionary<string, SoftwareProduct> needs, SoftwareProduct[] os)
    {
        foreach (FeatureBase feature in Features.Values)
            if (feature is SpecFeature && ((SpecFeature)feature).Forced && feature.IsCompatible(category) &&
                ((SpecFeature)feature).Dependencies != null)
                foreach (string key in ((SpecFeature)feature).Dependencies)
                    if (!needs.ContainsKey(key)) return key;
        return null;
    }
    public HashSet<string> GetValidSpecs(SoftwareProduct[] os)
    {
        ValidSpecChecks++;
        if (os == null) return null;
        HashSet<string> valid = new HashSet<string>();
        foreach (FeatureBase feature in Features.Values)
            if (Array.TrueForAll(os, p => Array.Exists(p.Features, f => f is SpecFeature && f.Spec == feature.Spec)))
                valid.Add(feature.Spec);
        return valid;
    }
    public string[] GetNeeds(FeatureBase[] features, string category) { return Required; }
    public FeatureBase[] GenerateFeatures(float tolerance, SoftwareCategory category, Dictionary<string, SoftwareProduct> needs,
        Dictionary<string, TechLevel> techs, HashSet<string> specs, SDateTime now, double[] targets, Random rng, bool online)
    {
        Designs++;
        if (specs != null)
            foreach (FeatureBase f in Features.Values)
                if (f.IsForced(category.Name) && f.IsUnlocked(techs, category) && !specs.Contains(f.Spec)) return null;
        return new FeatureBase[] { new FeatureBase() };
    }
    public float DevTime(FeatureBase[] features, SoftwareCategory category, Company company, Dictionary<string, TechLevel> techs,
        SoftwareProduct[] systems, object framework, bool newFramework, SoftwareProduct predecessor)
    {
        return techs.ContainsKey("Historical") ? (newFramework ? 14 : 10) : 11.75f;
    }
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
    public bool RejectConstructor, RejectLimit;
    private bool _firstLaunch = true;
    public bool FirstLaunch { get { return _firstLaunch; } set { _firstLaunch = value; } }
    public int Limits;
    public SDateTime Cutoff;
    public SoftwareCategory LimitedCategory;
    public float MarketingDuration;
    private void LimitInitialTechs(Dictionary<string, TechLevel> techs, SoftwareCategory category, SDateTime cutoff)
    {
        Limits++;
        if (RejectLimit) throw new InvalidOperationException();
        Cutoff = cutoff;
        LimitedCategory = category;
        techs.Add("Historical", new TechLevel { Year = cutoff.Year });
    }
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
        public bool Historical;
        public float Price;
        public SDateTime ReleaseDate = new SDateTime();
        public ProductPrototype(string name, SoftwareType type, SoftwareCategory category, Dictionary<string, SoftwareProduct> tools,
            SoftwareProduct[] os, double code, double art, double codeQuality, double artQuality, float price, bool subscription,
            double[] audience, SimulatedCompany owner, bool inHouse, float reception, SoftwareProduct predecessor,
            FeatureBase[] features, Dictionary<string, TechLevel> techs, double loss, object framework, string newFramework)
        {
            if (loss != 10000 || reception != 1 || price <= 0 || audience.Length == 0 || features.Length == 0 || inHouse)
                throw new Exception("Invalid project order");
            if (owner.RejectConstructor) throw new InvalidOperationException("Rejected native design");
            Historical = techs != null && techs.ContainsKey("Historical");
            Price = price;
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
    public int NeedChoices, OSChoices;
    public SoftwareProduct[] SelectedOS = null;
    public Dictionary<string, SoftwareProduct> ChooseNeeds(SoftwareType type, string name, SDateTime now)
    {
        NeedChoices++;
        return new Dictionary<string, SoftwareProduct>();
    }
    public SoftwareProduct[] ChooseOS(SoftwareType type, SDateTime now) { OSChoices++; return SelectedOS; }
    public static Dictionary<string, TechLevel> PickTechs(SoftwareCategory category, SDateTime now,
        Dictionary<string, SoftwareProduct> needs, object framework, Company company) { return new Dictionary<string, TechLevel>(); }
    public static double[] PickMarketFocus(SoftwareCategory category, float accuracy, SDateTime now) { return new double[] { 1 }; }
    public static float PickPrice(SoftwareType type, SoftwareCategory category, bool subscription, FeatureBase[] features,
        Dictionary<string, TechLevel> levels, float savvy) { return levels.ContainsKey("Historical") ? 45 : 60; }
    public double PickQuality(bool art, bool progress) { return .75; }
    public KeyValuePair<double, double> Premarket(float duration)
    {
        MarketingDuration = duration;
        Money -= 10000;
        return new KeyValuePair<double, double>(1, 10000);
    }
}
