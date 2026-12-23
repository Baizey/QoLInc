using System.Collections.Generic;

// Only the state used by the schedulers. Never load Unity or a save.
class WriteDictionary : Dictionary<string, object>
{
    public T Get<T>(string key, T fallback) { return ContainsKey(key) ? (T)this[key] : fallback; }
}

struct SDateTime
{
    private int minutes;
    public int Minute { get { return minutes % 60; } }
    public int Hour { get { return minutes / 60 % 24; } }
    public int Day { get { return minutes / 1440; } }
    public int Month, Year;
    public int RealYear { get { return Year + 1900; } }
    public SDateTime(int minute, int hour, int day, int month, int year)
    {
        Month = month;
        Year = year;
        minutes = day * 1440 + hour * 60 + minute;
    }
    public static int Clock = 10 * 60;
    public static SDateTime Now() { return FromInt(Clock); }
    public int ToInt() { return minutes + (Year * 12 + Month) * GameSettings.DaysPerMonth * 1440; }
    public static bool operator >(SDateTime a, SDateTime b) { return a.ToInt() > b.ToInt(); }
    public static bool operator <(SDateTime a, SDateTime b) { return a.ToInt() < b.ToInt(); }
    public static SDateTime operator -(SDateTime end, SDateTime start)
    {
        return new SDateTime { Year = (end.ToInt() - start.ToInt()) / (12 * GameSettings.DaysPerMonth * 1440) };
    }
    public static SDateTime operator -(SDateTime date, int months)
    {
        date.Month -= months;
        while (date.Month < 0) { date.Month += 12; date.Year--; }
        return date;
    }
    public static SDateTime operator +(SDateTime date, int months)
    {
        date.Month += months;
        date.Year += date.Month / 12;
        date.Month %= 12;
        return date;
    }
    public static int GetMonthsFlat(SDateTime start, SDateTime end) { return (end.Year - start.Year) * 12 + end.Month - start.Month; }
    public static float GetYears(SDateTime start, SDateTime end) { return GetMonthsFlat(start, end) / 12f; }
    public static float GetMonths(SDateTime start, SDateTime end) { return GetMonthsFlat(start, end); }
    public static SDateTime FromInt(int time) { return new SDateTime { minutes = time }; }
}

partial class DistributionPlatform
{
    public Company Owner;
    public SoftwareProduct Software;
    public float MarketShare;
    public uint ActualUsers;
    public SDateTime Founded;
}

partial class GameSettings
{
    public static int DaysPerMonth = 4;
    public Company MyCompany;
    public Dictionary<Company.TransactionCategory, Dictionary<string, float>> BillsNext = new Dictionary<Company.TransactionCategory, Dictionary<string, float>>();
    public Dictionary<Company.TransactionCategory, Dictionary<string, float>> BillsCurrent = new Dictionary<Company.TransactionCategory, Dictionary<string, float>>();
}

partial class Company
{
    public enum TransactionCategory { Distribution, Deals, Marketing }
    public DistributionPlatform Distribution;
    public string Name;
    public HashSet<WorkItem> WorkItems = new HashSet<WorkItem>();
    public void AddWorkItem(WorkItem item) { WorkItems.Add(item); }
}

partial class SoftwareCategory
{
    public string Name;
    public string GetPrettyName() { return Name; }
}

partial class SoftwareProduct
{
    public Company DevCompany;
    public uint ID;
    public string Name;
    public SoftwareCategory Category;
    public bool Archived, PlayerArchived, IsMock, InHouse;
    public int FixableBugs, Userbase;
    public uint PositiveReviews, NegativeReviews;
    public float ReviewScore, Income;
    public float GetLastDayIncome(bool gross) { return Income; }
    public bool SubscriptionBased;
    public double Sum = 0, Loss = 0;
    public uint UnitSum, SubscriptionSum, TotalPhysical;
    public uint GetTotalPhysicalSales() { return TotalPhysical; }
    public List<int> Digital = new List<int>();
    public List<int> Physical = new List<int>();
    public List<int> GetUnitSales(bool online) { return online ? Digital : Physical; }
}

class HRManagement { }
class Team
{
    public HRManagement HR = new HRManagement();
    public int WorkStart = 8;
    public int WorkEnd = 16;
    public int WorkHours { get { return (WorkEnd - WorkStart + 24) % 24; } }
    public List<Actor> Members = new List<Actor>();
    public List<Actor> GetEmployeesDirect() { return Members; }
}

class AI { public enum AIType { Employee, Robot, Cleaning, IT, Cook, Courier, Receptionist, Janitor, Security } }
partial class Employee { public bool Dismissed = false; }
class Actor
{
    public enum HomeState { Default, Sick, Vacation }
    public uint DID;
    public Team Team;
    public Team GetTeam() { return Team; }
    public SDateTime DespawnTime;
    public Employee employee = new Employee();
    public bool isActiveAndEnabled;
    public bool TakingCourses;
    public AI.AIType AItype;
    public bool OnCall;
    public int StaffOn, StaffOff;
    public float Salary;
    public HashSet<string> AssignedRoomGroups = new HashSet<string>();
    public float GetMonthlySalary() { return Salary; }
    public static int GetStaffHours(AI.AIType type) { return type == AI.AIType.Security ? 8 : 4; }
    public int GetStaffHours() { return GetStaffHours(AItype); }
    public HomeState SpecialState;
}

class ActorManager
{
    public Dictionary<string, Team> Teams = new Dictionary<string, Team>();
    public HashSet<Actor> ReadyForBus = new HashSet<Actor>();
    public Dictionary<Actor, int> Travel = new Dictionary<Actor, int>();
    public int Writes;
    public List<Actor> Staff = new List<Actor>();
    public Dictionary<Actor, SDateTime> Awaiting = new Dictionary<Actor, SDateTime>();
    public Dictionary<Actor, SDateTime> GetAwaitingDict() { return Awaiting; }

    public SDateTime? GetArriveTime(Actor actor)
    {
        if (Awaiting.ContainsKey(actor)) return Awaiting[actor];
        return Travel.ContainsKey(actor) ? SDateTime.FromInt(Travel[actor]) : (SDateTime?)null;
    }

    public void AddToAwaiting(Actor actor, SDateTime time, bool replace)
    {
        if (replace && Awaiting.ContainsKey(actor))
        {
            Awaiting[actor] = time;
            return;
        }
        if (!replace || !Travel.ContainsKey(actor))
            throw new System.Exception("Unexpected new trip");
        Travel[actor] = time.ToInt();
        Writes++;
    }
}
