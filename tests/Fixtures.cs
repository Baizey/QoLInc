using System.Collections.Generic;

// Only the state used by Arrivals. These fixtures never load Unity or a save.
class WriteDictionary : Dictionary<string, object>
{
    public T Get<T>(string key, T fallback) { return ContainsKey(key) ? (T)this[key] : fallback; }
}

struct SDateTime
{
    private int minutes;
    public int ToInt() { return minutes; }
    public static SDateTime FromInt(int time) { return new SDateTime { minutes = time }; }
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

class AI { public enum AIType { Employee, Robot } }
class Employee { public bool Dismissed = false; }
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
    public HomeState SpecialState;
}

class ActorManager
{
    public Dictionary<string, Team> Teams = new Dictionary<string, Team>();
    public HashSet<Actor> ReadyForBus = new HashSet<Actor>();
    public Dictionary<Actor, int> Travel = new Dictionary<Actor, int>();
    public int Writes;

    public SDateTime? GetArriveTime(Actor actor)
    {
        return Travel.ContainsKey(actor) ? SDateTime.FromInt(Travel[actor]) : (SDateTime?)null;
    }

    public void AddToAwaiting(Actor actor, SDateTime time, bool replace)
    {
        if (!replace || !Travel.ContainsKey(actor))
            throw new System.Exception("Unexpected new trip");
        Travel[actor] = time.ToInt();
        Writes++;
    }
}
