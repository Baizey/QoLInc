using System.Collections.Generic;

namespace QoLInc
{
    // One row is one native staff role. Security spans two of the four-hour
    // headings, so a target can never imply a four-hour security hire.
    internal class StaffRow
    {
        public readonly string Name;
        public readonly AI.AIType Type;
        public readonly int HireCode;
        public readonly float Rate;
        public readonly int Hours;
        public readonly int[] Target;
        public readonly int[] Locked;
        public readonly List<KeyValuePair<Actor, int>> Moves = new List<KeyValuePair<Actor, int>>();
        public readonly List<int> Hires = new List<int>();
        public int Spare;

        private readonly List<Actor>[] movable;
        private readonly List<Actor> donors = new List<Actor>();
        private readonly int first;

        public StaffRow(string name, AI.AIType type, int hireCode, float rate, int start)
        {
            Name = name;
            Type = type;
            HireCode = hireCode;
            Rate = rate;
            Hours = Actor.GetStaffHours(type);
            first = start;
            Target = new int[24 / Hours];
            Locked = new int[Target.Length];
            movable = new List<Actor>[Target.Length];
            for (int i = 0; i < movable.Length; i++)
                movable[i] = new List<Actor>();
        }

        public int Start(int slot)
        {
            return (first + slot * Hours) % 24;
        }

        public bool Include(Actor actor, bool protect)
        {
            int offset = (actor.StaffOn - first + 24) % 24;
            if (offset % Hours != 0)
                return false;
            int slot = offset / Hours;
            if (protect)
                Locked[slot]++;
            else
                movable[slot].Add(actor);
            Target[slot]++;
            return true;
        }

        public void Preview()
        {
            // Keep each current shift intact up to its target. Only workers
            // above target can fill another shift, never another profession.
            donors.Clear();
            Moves.Clear();
            Hires.Clear();
            for (int i = 0; i < Target.Length; i++)
                for (int j = Target[i] - Locked[i]; j < movable[i].Count; j++)
                    donors.Add(movable[i][j]);

            for (int i = 0; i < Target.Length; i++)
            {
                int deficit = Target[i] - Locked[i] - movable[i].Count;
                for (int j = 0; j < deficit; j++)
                {
                    if (Moves.Count < donors.Count)
                        Moves.Add(new KeyValuePair<Actor, int>(donors[Moves.Count], Start(i)));
                    else
                        Hires.Add(Start(i));
                }
            }
            Spare = donors.Count - Moves.Count;
        }
    }

    internal class StaffPlan
    {
        public readonly StaffRow[] Rows;
        public readonly string Group;
        public readonly int First;
        public int Manual;
        public int Protected;
        public float Payroll;
        public float ExtraPay;
        public int Hires;
        public int Moves;
        public int Spare;
        private readonly Dictionary<Actor, int> snapshot = new Dictionary<Actor, int>();

        public StaffPlan(IEnumerable<Actor> staff, string group, int first, HashSet<Actor> protect)
        {
            Group = group;
            First = first;
            // EmployActor's command IDs are not AIType enum values.
            Rows = new StaffRow[] {
                new StaffRow("Cleaning", AI.AIType.Cleaning, 1, StaffWindow.CleanerPay, first),
                new StaffRow("Maintenance", AI.AIType.Janitor, 0, StaffWindow.JanitorPay, first),
                new StaffRow("IT", AI.AIType.IT, 2, StaffWindow.ITPay, first),
                new StaffRow("Reception", AI.AIType.Receptionist, 3, StaffWindow.ReceptionPay, first),
                new StaffRow("Cooking", AI.AIType.Cook, 4, StaffWindow.CookPay, first),
                new StaffRow("Couriers", AI.AIType.Courier, 5, StaffWindow.CourierPay, first),
                new StaffRow("Security", AI.AIType.Security, 6, StaffWindow.SecurityPay, first)
            };
            foreach (Actor actor in staff)
            {
                if (actor == null || actor.OnCall || actor.employee == null || actor.employee.Dismissed)
                    continue;
                if (group == null ? actor.AssignedRoomGroups.Count != 0 :
                    actor.AssignedRoomGroups.Count != 1 || !actor.AssignedRoomGroups.Contains(group))
                    continue;
                foreach (StaffRow row in Rows)
                {
                    if (actor.AItype != row.Type)
                        continue;
                    bool keep = protect != null && protect.Contains(actor);
                    if (!row.Include(actor, keep))
                    {
                        Manual++;
                        break;
                    }
                    if (keep)
                        Protected++;
                    snapshot.Add(actor, row.HireCode * 24 + actor.StaffOn);
                    Payroll += actor.GetMonthlySalary();
                    break;
                }
            }
        }

        public void Preview()
        {
            Hires = Moves = Spare = 0;
            ExtraPay = 0;
            foreach (StaffRow row in Rows)
            {
                row.Preview();
                Moves += row.Moves.Count;
                Hires += row.Hires.Count;
                Spare += row.Spare;
                ExtraPay += row.Hires.Count * row.Rate;
            }
        }

        public bool Matches(IEnumerable<Actor> staff)
        {
            StaffPlan current = new StaffPlan(staff, Group, First, null);
            if (snapshot.Count != current.snapshot.Count || Payroll != current.Payroll)
                return false;
            foreach (KeyValuePair<Actor, int> item in snapshot)
            {
                int slot;
                if (!current.snapshot.TryGetValue(item.Key, out slot) || item.Value != slot)
                    return false;
            }
            return true;
        }
    }
}
