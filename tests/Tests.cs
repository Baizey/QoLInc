using System;
using System.Collections.Generic;
using QoLInc;

class Tests
{
    const int Day = 1440;
    readonly ActorManager manager = new ActorManager();
    readonly Team team = new Team();
    readonly HashSet<HRManagement> enabled = new HashSet<HRManagement>();
    Arrivals arrivals = new Arrivals();

    Tests(int size, int start)
    {
        manager.Teams.Add("Marketing", team);
        team.WorkStart = start;
        team.WorkEnd = (start + 8) % 24;
        enabled.Add(team.HR);
        for (int i = 0; i < size; i++)
        {
            Actor actor = new Actor { DID = (uint)i + 1, Team = team };
            team.Members.Add(actor);
            manager.Travel[actor] = Day + start * 60 - 30;
        }
    }

    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    void Tick(int time) { arrivals.Sync(manager, enabled, time); }

    void Week()
    {
        int[] counts = new int[team.Members.Count];
        // Trips start half an hour before work. Each driver may collect ANY
        // queued teammate with the same date, even if they leave hours later.
        for (int now = Day - 60; now < Day * 8 - 60; ++now)
        {
            Tick(now);
            foreach (Actor driver in team.Members)
            {
                if (!manager.Travel.ContainsKey(driver) || manager.Travel[driver] >= now)
                    continue;
                for (int i = 0; i < counts.Length; ++i)
                {
                    Actor actor = team.Members[i];
                    if (!manager.Travel.ContainsKey(actor) || manager.Travel[actor] / Day != now / Day)
                        continue;
                    int hour = (team.WorkStart + 8 * (i % 3)) % 24;
                    Check((now + 29) % Day == hour * 60, "Wrong carpool: " + i + " at " + now);
                    counts[i]++;
                    manager.Travel.Remove(actor);
                    actor.isActiveAndEnabled = true;
                }
            }
            for (int i = 0; i < counts.Length; ++i)
            {
                Actor actor = team.Members[i];
                int home = (team.WorkStart * 60 + (i % 3 + 1) * 480 + 10) % Day;
                if (!actor.isActiveAndEnabled || now % Day != home)
                    continue;
                actor.isActiveAndEnabled = false;
                actor.DespawnTime = SDateTime.FromInt(now);
                int day = now / Day + (now % Day >= team.WorkStart * 60 ? 1 : 0);
                manager.Travel[actor] = day * Day + team.WorkStart * 60 - 30;
            }
        }
        foreach (int count in counts)
            Check(count == 7, "Start " + team.WorkStart + ": expected seven trips; got " + count);
    }

    void Restore()
    {
        Actor evening = team.Members[1];
        Actor night = team.Members[2];
        night.DespawnTime = SDateTime.FromInt(16 * 60);
        int pickup = Day + 7 * 60;
        Tick(pickup);
        Check(manager.Travel[evening] > 2 * Day, "Carpool guard missing");
        int writes = manager.Writes;
        Tick(pickup + 1);
        Check(manager.Writes == writes, "Repeated queue writes");
        WriteDictionary data = new WriteDictionary();
        arrivals.Save(data);
        arrivals = new Arrivals();
        arrivals.Load(data);
        manager.Travel.Remove(team.Members[0]);
        Tick(pickup + 31);
        Check(manager.Travel[evening] == Day + 930, "Reload lost evening pickup");
        Check(manager.Travel[night] == Day + 1410, "Reload lost overnight pickup");
        Team other = new Team();
        manager.Teams.Add("Other", other);
        team.Members.Remove(evening);
        other.Members.Add(evening);
        evening.Team = other;
        Tick(pickup + 32);
        Check(manager.Travel[evening] == 2 * Day + 450, "Transfer retained old shift");
        enabled.Clear();
        Tick(pickup + 33);
        Check(manager.Travel[night] == 2 * Day + 450, "Disable retained old shift");
    }

    void EditDuringPickup()
    {
        Tick(Day + 420);
        Actor evening = team.Members[1];
        arrivals.MoveStart(manager, enabled, Day + 421, team, 3);
        Check(manager.Travel[evening] == Day + 1110, "Edited trip retained carpool delay");
        team.Members.RemoveAt(0);
        Tick(Day + 422);
        Check(manager.Travel[evening] == Day + 630, "Roster change did not rebalance");
        Tick(Day + 600);
        enabled.Clear();
        Tick(Day + 601);
        foreach (Actor actor in team.Members)
            Check(manager.Travel[actor] == Day + 630, "Opt-out during pickup left a delay");
    }

    void MoveArrival(int step)
    {
        // Edit with a full roster at home, between pickup windows.
        int oldStart = team.WorkStart;
        int now = Day + oldStart * 60 - 270;
        Actor absent = team.Members[3];
        absent.SpecialState = Actor.HomeState.Vacation;
        int leave = manager.Travel[absent];
        Tick(now);
        arrivals.MoveStart(manager, enabled, now, team, step);
        int start = (oldStart + step + 24) % 24;
        Check(team.WorkStart == start && team.WorkEnd == (start + 8) % 24, "Departure did not follow Arrival");
        Check(enabled.Contains(team.HR), "Arrival edit disabled shifts");
        for (int i = 0; i < 3; i++)
        {
            int expected = Day + oldStart * 60 - 30 + step * 60 + i * 480;
            Check(manager.Travel[team.Members[i]] == expected, "Unexpected pickup after moving Arrival");
        }
        Check(manager.Travel[absent] == leave, "Moved a vacation return");
        int writes = manager.Writes;
        Tick(now + 1);
        Check(manager.Writes == writes, "Second tick changed a rebased trip");
    }

    void DeferredEdit()
    {
        Actor actor = team.Members[1];
        actor.DespawnTime = SDateTime.FromInt(16 * 60);
        int returnTime = 2 * Day + 450;
        manager.Travel[actor] = returnTime;
        int now = Day + 480;
        for (int i = 0; i < 6; i++)
            arrivals.MoveStart(manager, enabled, now, team, -1);
        WriteDictionary data = new WriteDictionary();
        arrivals.Save(data);
        arrivals = new Arrivals();
        arrivals.Load(data);
        actor.DespawnTime = SDateTime.FromInt(0);
        Tick(now + 1);
        Check(manager.Travel[actor] == returnTime, "Arrival edit cancelled a day off");
    }

    void Exclusions()
    {
        enabled.Clear();
        Tick(Day);
        Check(manager.Writes == 0, "Non-opted team changed");
        enabled.Add(team.HR);
        List<Actor> a = team.Members;
        a[1].TakingCourses = true;
        a[2].SpecialState = Actor.HomeState.Sick;
        a[3].SpecialState = Actor.HomeState.Vacation;
        a[4].AItype = AI.AIType.Robot;
        a[5].isActiveAndEnabled = true;
        manager.Travel.Remove(a[6]);
        manager.ReadyForBus.Add(a[7]);
        a[8].employee.Dismissed = true;
        Tick(Day + 420);
        Check(manager.Writes == 0, "Protected trip changed");
        team.WorkEnd = 17;
        Tick(Day + 421);
        Check(enabled.Count == 0, "Expected opt-out when hours changed");
    }

    static void Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--rehearse") { IntrigueTests.Rehearse(); return; }
        if (args.Length == 1 && args[0] == "--bridge") { IntrigueTests.Bridge(); return; }
        for (int start = 0; start < 24; start++)
        {
            new Tests(7, start).Week();
            new Tests(4, start).MoveArrival(-1);
            new Tests(4, start).MoveArrival(1);
        }
        Check(ShiftClock.Preview(17, 7) == "17:00 – 01:00    3 employees\n01:00 – 09:00    2 employees\n09:00 – 17:00    2 employees", "Unbalanced preview");
        Check(ShiftClock.Preview(8, 1).StartsWith("08:00 – 16:00    1 employee\n"), "Single employee preview");
        new Tests(3, 8).Restore();
        new Tests(3, 8).EditDuringPickup();
        new Tests(3, 8).DeferredEdit();
        for (int lead = 0; lead <= 240; lead++)
        {
            int trip = ShiftClock.Retime(0, 480 - lead, 8, 8, 1);
            Check(trip == 960 - lead, "Commute lead changed");
            Check(ShiftClock.Retime(0, trip, 8, 8, 1) == trip, "Non-idempotent trip");
        }
        new Tests(9, 8).Exclusions();
        StaffTests.Run();
        PatchTests.Run();
        PortfolioTests.Run();
        LoginTests.Run();
        ApiTests.Run();
        BriefingTests.Run();
        TurnTests.Run();
        BoardJournalTests.Run();
        NativeTests.Run();
        IntrigueTests.Run();
        Check(ShiftClock.Retime(500, 449, 8, 8, 2) == 1409, "Overdue vanilla pickup");
        Check(ShiftClock.Retime(500, 449, 8, 8, 0) == 449, "Postponed a due trip");
        Check(ShiftClock.Retime(430, 2000, 8, 8, 1) == 2000, "Advanced leave");
        Console.WriteLine("Passed: 24 start hours, seven simulated days each, Arrival edits, previews, carpool, reload, transfer, opt-out and exclusions.");
    }
}
