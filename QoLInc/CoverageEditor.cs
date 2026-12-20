using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QoLInc
{
    internal class CoverageEditor
    {
        private const int Left = 122;
        private const int Width = 100;
        private const int Top = 78;
        private const int Height = 34;
        private GUIWindow window;
        private StaffWindow staff;
        private ActorManager manager;
        private StaffPlan plan;
        private GUICombobox group;
        private GUICombobox first;
        private readonly List<string> groups = new List<string>();
        private readonly List<RoomGroup> groupObjects = new List<RoomGroup>();
        private HashSet<Actor> selected;
        private bool protect;
        private Button lockButton;
        private Text[] headers;
        private Text[] changes;
        private Text[] securityHours;
        private Text[,] counts;
        private Button[,] minus;
        private Text totals;
        private Text payroll;
        private Text scope;
        private Button review;

        // The game injects try blocks around the first body after a field
        // initializer. A property here would get a try block outside its getter.
        public bool IsVisible()
        {
            return window != null && window.Shown;
        }

        public void Open(StaffWindow source)
        {
            staff = source;
            manager = GameSettings.Instance.sActorManager;
            selected = new HashSet<Actor>(staff.StaffList.GetSelected<Actor>());
            protect = selected.Count > 0;
            window = WindowManager.SpawnWindow();
            window.StartHidden = false;
            window.OnlyHide = false;
            window.ShowCentered = true;
            window.SavePosition = false;
            window.NonLocTitle = "Staff coverage";
            window.MinSize = new Vector2(854, 416);
            window.GetComponent<RectTransform>().sizeDelta = window.MinSize;
            if (window.SizeButton != null)
                window.SizeButton.SetActive(false);
            window.SetParentWindow(staff.Window);
            window.gameObject.SetActive(true);

            BuildSelectors();
            plan = Snapshot();
            BuildGrid();
            totals = Label("", 14, 322, 480, false);
            scope = Label("", 496, 322, 344, true);
            payroll = Label("", 14, 354, 550, false);
            MakeButton("Reset", 606, 354, 98, Reset);
            review = MakeButton("Review…", 714, 354, 124, Review);
            group.OnSelectedChanged.AddListener(Reset);
            first.OnSelectedChanged.AddListener(Reset);
            Refresh();
        }

        public void Close()
        {
            if (window != null)
                window.Close();
            window = null;
            plan = null;
        }

        private void BuildSelectors()
        {
            Label("Room group", 14, 12, 104, false);
            groups.Add(null);
            groupObjects.Add(null);
            List<string> names = new List<string>();
            names.Add("Unassigned");
            foreach (string key in GameSettings.Instance.GetRoomGroups(true, true))
            {
                RoomGroup rooms = GameSettings.Instance.GetRoomGroup(key);
                groups.Add(key);
                groupObjects.Add(rooms);
                names.Add(rooms.Name);
            }
            group = Combo(names, Left, 230);
            Label("First shift", 378, 12, 88, false);
            List<string> hours = new List<string>();
            for (int i = 0; i < 24; i++)
                hours.Add(i.ToString("00") + ":00");
            first = Combo(hours, 468, 102);
            if (selected.Count > 0)
                lockButton = MakeButton("", 606, 12, 232, ToggleProtection);
        }

        private StaffPlan Snapshot()
        {
            return new StaffPlan(manager.Staff, groups[group.Selected], first.Selected,
                protect ? selected : null);
        }

        private void ToggleProtection()
        {
            protect = !protect;
            Reset();
        }

        private void Reset()
        {
            plan = Snapshot();
            Refresh();
        }

        private void BuildGrid()
        {
            Label("Role", 14, 46, 104, false);
            headers = new Text[6];
            for (int i = 0; i < headers.Length; i++)
                headers[i] = Label("", Left + Width * i, 46, Width, true);
            Label("Plan", 728, 46, 110, true);
            changes = new Text[plan.Rows.Length];
            securityHours = new Text[3];
            counts = new Text[plan.Rows.Length, 6];
            minus = new Button[plan.Rows.Length, 6];
            for (int r = 0; r < plan.Rows.Length; r++)
            {
                StaffRow row = plan.Rows[r];
                int y = Top + Height * r;
                Label(row.Name, 14, y, 108, false);
                changes[r] = Label("", 728, y, 110, true);
                for (int s = 0; s < row.Target.Length; s++)
                {
                    int x = Left + s * Width * row.Hours / 4;
                    if (row.Hours == 8)
                    {
                        securityHours[s] = Label("", x, y, Width, true);
                        x += Width;
                    }
                    AddCounter(r, s, x, y);
                }
            }
        }

        private void AddCounter(int row, int slot, int x, int y)
        {
            minus[row, slot] = MakeButton("−", x + 3, y, 26, delegate { Adjust(row, slot, -1); });
            counts[row, slot] = Label("", x + 29, y, 42, true);
            MakeButton("+", x + 71, y, 26, delegate { Adjust(row, slot, 1); });
        }

        private void Adjust(int row, int slot, int delta)
        {
            StaffRow role = plan.Rows[row];
            role.Target[slot] = Math.Max(role.Locked[slot], role.Target[slot] + delta);
            Refresh();
        }

        private static string Range(int start, int hours)
        {
            return string.Format("{0:00}–{1:00}", start % 24, (start + hours) % 24);
        }

        private void Refresh()
        {
            plan.Preview();
            for (int i = 0; i < headers.Length; i++)
                headers[i].text = Range(plan.First + 4 * i, 4);
            for (int r = 0; r < plan.Rows.Length; r++)
            {
                StaffRow row = plan.Rows[r];
                changes[r].text = row.Hires.Count > 0 ? "Hire " + row.Hires.Count :
                    row.Spare > 0 ? row.Spare + " spare" : row.Moves.Count > 0 ? "Move " + row.Moves.Count : "–";
                for (int s = 0; s < row.Target.Length; s++)
                {
                    if (row.Hours == 8)
                        securityHours[s].text = Range(row.Start(s), 8);
                    counts[r, s].text = row.Target[s].ToString();
                    minus[r, s].interactable = row.Target[s] > row.Locked[s];
                }
            }
            if (lockButton != null)
                lockButton.GetComponentInChildren<Text>().text = "Protect selected: " + (protect ? "On" : "Off");
            scope.text = plan.Protected + " protected    ·    " + plan.Manual + " off-grid";
            totals.text = string.Format("Move {0}    ·    Hire {1}    ·    Keep {2} spare", plan.Moves, plan.Hires, plan.Spare);
            payroll.text = "Grid payroll: " + plan.Payroll.Currency() + " → " +
                (plan.Payroll + plan.ExtraPay).Currency() + " / month";
            review.interactable = plan.Moves + plan.Hires > 0;
        }

        private void Review()
        {
            StaffPlan draft = plan;
            string summary = group.SelectedItemString + "\n" + totals.text + "\n";
            foreach (StaffRow row in draft.Rows)
                if (row.Hires.Count > 0)
                    summary += "\n" + row.Name + ": +" + row.Hires.Count;
            summary += "\n\nAdditional payroll: " + draft.ExtraPay.Currency() + " / month\nApply these changes?";
            WindowManager.Instance.ShowMessageBox(summary, true, DialogWindow.DialogType.Question,
                delegate { Confirm(draft); });
        }

        private void Confirm(StaffPlan draft)
        {
            if (!IsVisible() || draft != plan || !QoLMeta.Playing() || GameSettings.Instance.sActorManager != manager)
                return;
            if (!draft.Matches(manager.Staff) || !object.ReferenceEquals(
                GameSettings.Instance.GetRoomGroup(draft.Group), groupObjects[group.Selected]))
            {
                Close();
                WindowManager.Instance.ShowMessageBox("Staff or room groups changed. Reopen coverage to review.",
                    false, DialogWindow.DialogType.Warning);
                return;
            }
            Close();
            try
            {
                if (StaffChanges.Apply(staff, manager, draft))
                    return;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
            WindowManager.Instance.ShowMessageBox("Coverage stopped. Check the staff list before retrying.",
                false, DialogWindow.DialogType.Error);
        }

        private void Place(GameObject obj, int x, int y, int width)
        {
            WindowManager.AddElementToWindow(obj, window, new Rect(x, y, width, 26), Rect.zero);
        }

        private Text Label(string text, int x, int y, int width, bool center)
        {
            Text label = WindowManager.SpawnLabel();
            label.text = text;
            label.alignment = center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            label.raycastTarget = false;
            Place(label.gameObject, x, y, width);
            return label;
        }

        private Button MakeButton(string text, int x, int y, int width, UnityAction click)
        {
            Button button = WindowManager.SpawnButton();
            button.GetComponentInChildren<Text>().text = text;
            button.onClick.AddListener(click);
            Place(button.gameObject, x, y, width);
            return button;
        }

        private GUICombobox Combo(List<string> values, int x, int width)
        {
            GUICombobox box = WindowManager.SpawnComboBox();
            box.LocalizeContent = false;
            box.OnSelectedChangedRemoveAllListeners();
            box.UpdateContent(values);
            box.Selected = 0;
            Place(box.gameObject, x, 12, width);
            return box;
        }
    }
}
