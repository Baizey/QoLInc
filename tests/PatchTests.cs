using System;
using System.Collections.Generic;
using QoLInc;

class Company
{
    public HashSet<WorkItem> WorkItems = new HashSet<WorkItem>();
    public void AddWorkItem(WorkItem item) { WorkItems.Add(item); }
}

class WorkItem
{
    private static uint nextId;
    public uint ID = ++nextId;
    public bool Done, AutoDev, Paused;
    public bool Enabled = true;
    public object contract, NetworkDeal, ActiveDeal, CompanyWorker;
    public HashSet<string> DevTeams = new HashSet<string>();
}

class SoftwareProduct
{
    public Company DevCompany;
    public bool Archived, PlayerArchived, IsMock;
    public int FixableBugs;
}

class SupportWork : WorkItem { public SoftwareProduct TargetProduct; }
class AutoDevWorkItem : WorkItem
{
    public bool Updates;
    public List<SoftwareProduct> PastReleases = new List<SoftwareProduct>();
    public List<SoftwareProduct> PreviousSoftware = new List<SoftwareProduct>();
}

class SoftwareUpdate : WorkItem
{
    public SoftwareProduct Target;
    public bool FixBugs, Checked;
    public bool HasFinished = true; // Tech progress only, even before anyone has worked.
    public float FixedBugs;
    public object[] Features = new object[0];

    public SoftwareUpdate(SoftwareProduct target, bool fix, object tech,
        Dictionary<string, SoftwareProduct> tools, string scm, int index, uint network, object deal)
    {
        if (!fix || tech != null || tools.Count != 0 || scm != null || network != 0 || deal != null)
            throw new Exception("Expected a local bugs-only update");
        Target = target;
        FixBugs = fix;
    }

    public void AddDevTeams(IEnumerable<string> teams) { DevTeams.UnionWith(teams); }
    public void CheckCompetency() { Checked = true; }
    public bool DoBugs() { return FixBugs && FixedBugs < Target.FixableBugs; }
    public void Finish()
    {
        if (Done || FixedBugs < 1 || DoBugs() || !HasFinished) throw new Exception("Premature release");
        Target.FixableBugs = 0;
        Done = true;
        Target.DevCompany.WorkItems.Remove(this);
    }
}

class PatchTests
{
    readonly Company company = new Company();
    readonly SoftwareProduct product = new SoftwareProduct { FixableBugs = 2 };
    readonly SupportWork task = new SupportWork();
    PatchQueue queue = new PatchQueue();

    PatchTests()
    {
        product.DevCompany = company;
        task.TargetProduct = product;
        task.DevTeams.Add("Support");
        task.DevTeams.Add("Core");
        company.AddWorkItem(task);
        queue.Refresh(company);
    }

    static void Check(bool ok, string error)
    {
        if (!ok) throw new Exception(error);
    }

    SoftwareUpdate Tick()
    {
        queue.Tick(company);
        SoftwareUpdate result = null;
        foreach (WorkItem work in company.WorkItems)
            if (work is SoftwareUpdate && ((SoftwareUpdate)work).Target == product)
            {
                Check(result == null, "Duplicate update");
                result = (SoftwareUpdate)work;
            }
        return result;
    }

    void Cycle()
    {
        queue.Load(new WriteDictionary());
        queue.Refresh(company);
        Check(!queue.Enabled(product) && Tick() == null, "Old save opted in");
        queue.SetEnabled(product, true);
        product.FixableBugs = 0;
        Check(Tick() == null, "Patched unverified bugs");
        product.FixableBugs = 2;
        task.Paused = true;
        Check(Tick() == null, "Started on paused support");
        task.Paused = false;
        task.DevTeams.Clear();
        Check(Tick() == null, "Started without a team");
        task.DevTeams.UnionWith(new string[] { "Support", "Core" });
        SoftwareUpdate patch = Tick();
        Check(patch.Checked && patch.DevTeams.SetEquals(task.DevTeams) && !patch.AutoDev, "Incorrect assignment");
        Check(Tick() == patch && !patch.Done, "Released before work");
        patch.FixedBugs = 1.9f;
        WriteDictionary data = new WriteDictionary();
        queue.Save(data);
        queue = new PatchQueue();
        queue.Load(data);
        Check(Tick() == patch && queue.Enabled(product), "Lost patch on reload");
        patch.FixedBugs = 2;
        product.FixableBugs++;
        Check(Tick() == patch, "Missed newly verified bug");
        patch.FixedBugs = 3;
        patch.Paused = true;
        Check(Tick() == patch, "Released while paused");
        patch.Paused = false;
        task.Paused = true;
        Check(Tick() == patch, "Released under paused support");
        task.Paused = false;
        Check(Tick() == null && patch.Done && !task.Done && Tick() == null, "Failed to release once");
        product.FixableBugs = 1;
        task.DevTeams.Remove("Core");
        patch = Tick();
        Check(patch.DevTeams.SetEquals(task.DevTeams), "Reused previous teams");
        patch.FixedBugs = 1;
        queue.SetEnabled(product, false);
        queue.Save(data);
        queue.Load(data);
        Check(Tick() == patch && !patch.Done, "Opt-out did not hand off the update");
    }

    void ManualControl()
    {
        SoftwareUpdate manual = new SoftwareUpdate(product, true, null,
            new Dictionary<string, SoftwareProduct>(), null, -1, 0, null);
        manual.FixedBugs = 2;
        company.AddWorkItem(manual);
        queue.SetEnabled(product, true);
        Check(Tick() == manual && !manual.Done, "Adopted a manual patch");
        company.WorkItems.Remove(manual);
        SoftwareUpdate patch = Tick();
        company.WorkItems.Remove(patch);
        Check(Tick() == null && !queue.Enabled(product), "Recreated a cancelled patch");
        queue.SetEnabled(product, true);
        patch = Tick();
        company.WorkItems.Remove(patch);
        company.AddWorkItem(manual);
        Check(Tick() == manual && !manual.Done && !queue.Enabled(product), "Released a replacement patch");
        company.WorkItems.Remove(manual);
        queue.SetEnabled(product, true);
        patch = Tick();
        patch.FixedBugs = 2;
        company.WorkItems.Remove(task);
        Check(Tick() == patch && !patch.Done, "Released after support ended");
    }

    void ManagerTakeover()
    {
        SoftwareProduct other = new SoftwareProduct { DevCompany = company, FixableBugs = 3 };
        SupportWork second = new SupportWork { TargetProduct = other };
        second.DevTeams.Add("Other");
        company.AddWorkItem(second);
        queue.SetEnabled(product, true);
        SoftwareUpdate patch = Tick();
        Check(company.WorkItems.Count == 3 && !queue.Enabled(other), "Changed unselected product");
        queue.SetEnabled(other, true);
        patch.FixedBugs = 2;
        AutoDevWorkItem manager = new AutoDevWorkItem { Updates = true };
        manager.PreviousSoftware.Add(product);
        company.AddWorkItem(manager);
        Check(Tick() == patch && !patch.Done && !queue.Available(product), "Manager takeover ignored");
        Check(company.WorkItems.Count == 5 && queue.Enabled(other), "Blocked unrelated product");
        manager.Updates = false;
        queue.Refresh(company);
        Check(queue.Available(product) && !queue.Enabled(product), "Resumed after manager takeover");
    }

    void Exclusions()
    {
        task.AutoDev = true; Excluded(); task.AutoDev = false;
        task.contract = new object(); Excluded(); task.contract = null;
        task.NetworkDeal = new object(); Excluded(); task.NetworkDeal = null;
        task.ActiveDeal = new object(); Excluded(); task.ActiveDeal = null;
        task.CompanyWorker = new object(); Excluded(); task.CompanyWorker = null;
        product.IsMock = true; Excluded(); product.IsMock = false;
        product.Archived = true; Excluded(); product.Archived = false;
        product.PlayerArchived = true; Excluded(); product.PlayerArchived = false;
        product.DevCompany = new Company(); Excluded(); product.DevCompany = company;
        AutoDevWorkItem manager = new AutoDevWorkItem { Updates = true };
        manager.PastReleases.Add(product);
        company.AddWorkItem(manager);
        Excluded();
    }

    void Excluded()
    {
        queue.Refresh(company);
        queue.SetEnabled(product, true);
        Check(!queue.Available(product) && Tick() == null, "Ineligible support task");
    }

    public static void Run()
    {
        new PatchTests().Cycle();
        new PatchTests().ManualControl();
        new PatchTests().ManagerTakeover();
        new PatchTests().Exclusions();
        Console.WriteLine("Passed: native bug-only patch cycle, reload, manual control, pauses and exclusions.");
    }
}
