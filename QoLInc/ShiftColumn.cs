using System;
using UnityEngine;
using UnityEngine.UI;

namespace QoLInc
{
    // Use the same column type and click routing as the native Crunch checkbox.
    internal class ShiftColumn
    {
        private const string Key = "QoLIncShifts";
        private readonly NativeShifts owner;
        private GUIListView list;
        private GUIColumn shifts;
        private GUIColumn arrival;
        private GUIColumn departure;
        private Action<object, object> originalArrival;
        private Cell[] cells = new Cell[0];

        public ShiftColumn(NativeShifts owner)
        {
            this.owner = owner;
        }

        public void Update(GUIListView table)
        {
            if (list != table || shifts == null)
            {
                Detach();
                Attach(table);
            }
            if (!shifts.isActiveAndEnabled || !shifts.ContentPanel.activeInHierarchy)
                return;

            // Rows are pooled. Resolve the visible team after sorting, filtering
            // and scrolling, not from the selection or the original row order.
            if (cells.Length != shifts.Items.Count)
                cells = new Cell[shifts.Items.Count];
            int scroll = list.Scroll;
            for (int i = 0; i < cells.Length && scroll + i < list.ActualItems.Count; i++)
            {
                GUIListItem item = shifts.Items[i];
                if (!item.gameObject.activeSelf)
                    continue;
                if (cells[i] == null || cells[i].Item != item)
                    cells[i] = new Cell(item);
                Team team = (Team)list.ActualItems[scroll + i];
                cells[i].Bind(team, owner.IsSplit(team));
            }
        }

        private void Attach(GUIListView table)
        {
            list = table;
            arrival = list["TeamStart"];
            departure = list["TeamEnd"];
            list.AddColumn(new GUIListView.ColumnDefinition<Team>("Shifts", owner.IsSplit,
                true, 66f, owner.SetSplit));
            shifts = list.GUIColumns[list.GUIColumns.Count - 1];
            shifts.name = Key;
            shifts.Header.text = "Shifts";
            SetTip(shifts.TipPanel, "Three shifts", "Arrival sets the first of three 8-hour shifts.");
            if (departure != null)
            {
                list.GUIColumns.Remove(shifts);
                list.GUIColumns.Insert(list.GUIColumns.IndexOf(departure) + 1, shifts);
                shifts.transform.SetSiblingIndex(departure.transform.GetSiblingIndex() + 1);
            }
            if (arrival != null)
            {
                originalArrival = arrival.SetVariable;
                arrival.SetVariable = ChangeArrival;
            }
            float width;
            if (Options.GetColumnWidth(list.SpecialID + Key, out width))
                shifts.layoutElement.preferredWidth = width;
            shifts.LoadActiveState();
            list.LoadOrder();
            LayoutRebuilder.ForceRebuildLayoutImmediate(list.ContentRect);
            list.UpdateElements(false);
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

        public void Detach()
        {
            if (arrival != null && arrival.SetVariable == ChangeArrival)
                arrival.SetVariable = originalArrival;
            if (list != null && shifts != null)
            {
                if (list.LastSort == shifts)
                    list.LastSort = null;
                shifts.DeactivateFilter();
                list.GUIColumns.Remove(shifts);
                shifts.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(shifts.gameObject);
            }
            list = null;
            shifts = arrival = departure = null;
            originalArrival = null;
            cells = new Cell[0];
        }

        private static void SetTip(GUIToolTipper tip, string title, string description)
        {
            tip.Localize = false;
            tip.OnlyLocalizeDescription = false;
            tip.ToolTipValue = title;
            tip.TooltipDescription = description;
            tip.UpdateTip();
        }

        private class Cell
        {
            public readonly GUIListItem Item;
            private readonly GUIToolTipper tip;
            private readonly Toggle toggle;
            private int start = -1;
            private int count;
            private bool split;
            private bool available;

            public Cell(GUIListItem item)
            {
                Item = item;
                tip = item.GetComponent<GUIToolTipper>();
                toggle = item.GetComponentInChildren<Toggle>();
            }

            public void Bind(Team team, bool enabled)
            {
                bool allowed = enabled || team.WorkHours == ShiftClock.Hours;
                if (start == team.WorkStart && count == team.Count && split == enabled && available == allowed)
                    return;
                start = team.WorkStart;
                count = team.Count;
                split = enabled;
                available = allowed;
                Item.SetValue(split);
                if (toggle != null)
                    toggle.interactable = allowed;
                SetTip(tip, split ? "Three shifts" : "Three shifts (preview)",
                    allowed ? ShiftClock.Preview(start, count) : "Set an 8-hour workday first.");
            }
        }
    }
}
