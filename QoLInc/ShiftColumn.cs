using System;

namespace QoLInc
{
    internal class ShiftColumn : ToggleColumn
    {
        private readonly NativeShifts owner;
        private GUIColumn arrival;
        private GUIColumn departure;
        private Action<object, object> originalArrival;

        public ShiftColumn(NativeShifts owner)
        {
            this.owner = owner;
        }

        protected override void Attach(GUIListView table)
        {
            arrival = table["TeamStart"];
            departure = table["TeamEnd"];
            if (arrival != null)
            {
                originalArrival = arrival.SetVariable;
                arrival.SetVariable = ChangeArrival;
            }
            Add<Team>("QoLIncShifts", "Shifts", 66f, departure, owner.IsSplit, owner.SetSplit,
                "Three shifts", "Arrival sets the first of three 8-hour shifts.");
        }

        private void ChangeArrival(object value, object step)
        {
            Team team = (Team)value;
            if (!owner.IsSplit(team))
            {
                originalArrival(value, step);
                return;
            }
            owner.MoveArrival(team, (int)step);
            if (departure != null && departure.isActiveAndEnabled)
                departure.UpdateElements();
        }

        public override void Detach()
        {
            if (arrival != null && arrival.SetVariable == ChangeArrival)
                arrival.SetVariable = originalArrival;
            arrival = departure = null;
            originalArrival = null;
            base.Detach();
        }

        protected override Cell CreateCell(GUIListItem item)
        {
            return new ShiftCell(item, owner);
        }

        private class ShiftCell : Cell
        {
            private readonly NativeShifts owner;
            private int start = -1;
            private int count;
            private bool split;
            private bool available;

            public ShiftCell(GUIListItem item, NativeShifts owner) : base(item)
            {
                this.owner = owner;
            }

            public override void Bind(object row)
            {
                Team team = row as Team;
                if (team == null)
                    return;
                bool enabled = owner.IsSplit(team);
                bool allowed = enabled || team.WorkHours == ShiftClock.Hours;
                if (start == team.WorkStart && count == team.Count && split == enabled && available == allowed)
                    return;
                start = team.WorkStart;
                count = team.Count;
                split = enabled;
                available = allowed;
                Show(split, allowed, split ? "Three shifts" : "Three shifts (preview)",
                    allowed ? ShiftClock.Preview(start, count) : "Set an 8-hour workday first.");
            }
        }
    }
}
