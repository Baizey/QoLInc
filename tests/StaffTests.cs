using System;
using System.Collections.Generic;
using QoLInc;

class CalendarWindow { public static bool ScheduleRefresh; }

class StaffWindow
{
    public const float CleanerPay = 1000, JanitorPay = 1500, ITPay = 2500, ReceptionPay = 2500;
    public const float CookPay = 2000, CourierPay = 2000, SecurityPay = 1500;
    readonly ActorManager manager;
    public StaffWindow(ActorManager actors) { manager = actors; }
    public void EmployActor(int code)
    {
        AI.AIType[] roles = { AI.AIType.Janitor, AI.AIType.Cleaning, AI.AIType.IT,
            AI.AIType.Receptionist, AI.AIType.Cook, AI.AIType.Courier, AI.AIType.Security };
        Actor hire = new Actor { AItype = roles[code], StaffOn = 8, StaffOff = 12 };
        // Native registration in Staff occurs later, but the queue is immediate.
        manager.Awaiting.Add(hire, SDateTime.FromInt(7 * 60 + 19));
    }
}

static class StaffTests
{
    static void Check(bool ok, string error)
    {
        if (!ok) throw new Exception(error);
    }

    static Actor Cleaner(int hour, params string[] groups)
    {
        Actor a = new Actor { AItype = AI.AIType.Cleaning, StaffOn = hour, Salary = 1000 };
        foreach (string group in groups) a.AssignedRoomGroups.Add(group);
        return a;
    }

    static void Redistribution()
    {
        ActorManager m = new ActorManager();
        Actor pinned = Cleaner(8, "A"), move = Cleaner(8, "A"), offGrid = Cleaner(9, "A");
        Actor temp = Cleaner(8, "A"), dismissed = Cleaner(8, "A");
        temp.OnCall = true;
        dismissed.employee.Dismissed = true;
        m.Staff.AddRange(new Actor[] { pinned, move, offGrid, temp, dismissed,
            Cleaner(8, "B"), Cleaner(8), Cleaner(8, "A", "B") });
        m.Awaiting.Add(move, SDateTime.FromInt(460));
        StaffPlan plan = new StaffPlan(m.Staff, "A", 0, new HashSet<Actor> { pinned });
        StaffRow row = plan.Rows[0];
        Check(plan.Payroll == 2000 && plan.Protected == 1 && plan.Manual == 1, "Scope leak");
        Check(row.Target[2] == 2 && row.Locked[2] == 1, "Protected count");
        row.Target[2] = 1;
        row.Target[5] = 2;
        plan.Preview();
        plan.Preview();
        Check(plan.Hires == 1 && plan.Moves == 1 && plan.ExtraPay == 1000, "Reuse before hiring");
        Check(move.StaffOn == 8 && m.Awaiting.Count == 1 && plan.Matches(m.Staff), "Preview changed staff");
        StaffChanges.Apply(new StaffWindow(m), m, plan);
        Check(move.StaffOn == 20 && move.StaffOff == 0 && m.Awaiting[move].ToInt() == 19 * 60 + 40, "Reschedule");
        Check(pinned.StaffOn == 8 && offGrid.StaffOn == 9 && temp.StaffOn == 8, "Changed exception");
        Check(!plan.Matches(m.Staff) && m.Awaiting.Count == 2, "Stale plan or missing hire");
        foreach (Actor a in m.Awaiting.Keys)
            if (a != move)
                Check(a.AssignedRoomGroups.SetEquals(new string[] { "A" }) && a.StaffOn == 20 &&
                    m.Awaiting[a].ToInt() == 19 * 60 + 19, "New hire scope or pickup");
    }

    static void SecurityAndSurplus()
    {
        Actor guard = new Actor { AItype = AI.AIType.Security, StaffOn = 22, Salary = 1500 };
        ActorManager m = new ActorManager();
        m.Staff.Add(guard);
        m.Staff.Add(Cleaner(6));
        StaffPlan plan = new StaffPlan(m.Staff, null, 6, null);
        StaffRow security = plan.Rows[6];
        Check(security.Target.Length == 3 && security.Target[2] == 1 && security.Start(2) == 22, "Security grid");
        plan.Rows[0].Target[0] = 0;
        security.Target[0] = 1;
        plan.Preview();
        Check(plan.Hires == 1 && plan.ExtraPay == 1500 && plan.Spare == 1 && plan.Moves == 0, "Cross-role move");
        StaffChanges.Apply(new StaffWindow(m), m, plan);
        Check(m.Staff.Count == 2 && !m.Staff[1].employee.Dismissed && guard.StaffOn == 22, "Unexpected firing");
        foreach (Actor a in m.Awaiting.Keys)
            Check(a.AItype == AI.AIType.Security && a.StaffOn == 6 && a.StaffOff == 14 &&
                m.Awaiting[a].ToInt() == 1440 + 5 * 60 + 19, "Next-day guard schedule");
        guard.AssignedRoomGroups.Add("B");
        Check(!plan.Matches(m.Staff), "Room change missed");
    }

    static void ImminentShift()
    {
        ActorManager m = new ActorManager();
        Actor a = Cleaner(12);
        m.Staff.Add(a);
        m.Awaiting.Add(a, SDateTime.FromInt(11 * 60 + 10));
        StaffPlan p = new StaffPlan(m.Staff, null, 0, null);
        p.Rows[0].Target[3] = 0;
        p.Rows[0].Target[2] = 2;
        p.Preview();
        SDateTime.Clock = 7 * 60 + 50;
        Check(StaffChanges.Apply(new StaffWindow(m), m, p), "Incomplete pickup change");
        foreach (SDateTime pickup in m.Awaiting.Values)
            Check(pickup.Day == 0 && pickup.Hour == 7, "Missed imminent shift");
        SDateTime.Clock = 10 * 60;
    }

    static void HireAllRoles()
    {
        ActorManager m = new ActorManager();
        StaffPlan p = new StaffPlan(m.Staff, null, 0, null);
        foreach (StaffRow row in p.Rows) row.Target[0] = 2;
        p.Preview();
        Check(p.Hires == 14 && p.ExtraPay == 26000, "Wrong staff price");
        StaffChanges.Apply(new StaffWindow(m), m, p);
        Check(m.Awaiting.Count == 14 && CalendarWindow.ScheduleRefresh, "Missing hires or calendar refresh");
        foreach (Actor a in m.Awaiting.Keys)
            Check(a.StaffOn == 0 && a.StaffOff == a.GetStaffHours() && m.Awaiting[a].Hour == 23,
                "Midnight hire");
    }

    public static void Run()
    {
        Redistribution();
        SecurityAndSurplus();
        ImminentShift();
        HireAllRoles();
        Console.WriteLine("Passed: staffing previews, groups, locks, redistribution, surplus, stale drafts and seven hiring roles.");
    }
}
