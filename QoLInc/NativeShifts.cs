using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace QoLInc
{
    public class ShiftMeta : ModMeta
    {
        public override string Name { get { return "QoLInc"; } }

        public override void ConstructOptionsScreen(RectTransform parent, bool inGame)
        {
            Text label = WindowManager.SpawnLabel();
            label.text = "Use the Shifts column in Manage Teams. Arrival sets the first shift. Single-player only.";
            WindowManager.AddElementToElement(label.gameObject, parent.gameObject,
                new Rect(8, 8, 380, 64), Rect.zero);
        }
    }

    public class NativeShifts : ModBehaviour
    {
        // Renaming creates a new Team but retains the original HR object.
        private readonly HashSet<HRManagement> enabledTeams = new HashSet<HRManagement>();
        private Arrivals arrivals = new Arrivals();
        private string[] pending;
        private int lastMinute = -1;
        private bool active;
        private ShiftColumn column;

        public override void OnActivate()
        {
            column = new ShiftColumn(this);
            active = true;
            GameSettings.OnQuit += Quit;
            TimeOfDay.OnHourPassed += HourPassed;
        }

        public override void OnDeactivate()
        {
            GameSettings.OnQuit -= Quit;
            TimeOfDay.OnHourPassed -= HourPassed;
            if (Playing())
            {
                enabledTeams.Clear();
                Sync();
            }
            active = false;
            Quit(null, null);
        }

        private void Quit(object sender, EventArgs args)
        {
            enabledTeams.Clear();
            arrivals = new Arrivals();
            pending = null;
            lastMinute = -1;
            if (column != null)
                column.Detach();
        }

        public override void Serialize(WriteDictionary data, GameReader.LoadMode mode)
        {
            if (mode != GameReader.LoadMode.Full || !Playing())
                return;

            List<string> names = new List<string>();
            foreach (Team team in GameSettings.Instance.sActorManager.Teams.Values)
                if (enabledTeams.Contains(team.HR))
                    names.Add(team.Name);
            // Overwrite a prior opt-in even when the last team was disabled.
            data["Teams"] = pending ?? names.ToArray();
            arrivals.Save(data);
        }

        public override void Deserialize(WriteDictionary data, GameReader.LoadMode mode)
        {
            if (mode == GameReader.LoadMode.Full)
            {
                enabledTeams.Clear();
                arrivals = new Arrivals();
                arrivals.Load(data);
                pending = data.Get("Teams", new string[0]);
                lastMinute = -1;
            }
        }

        private bool Playing()
        {
            GameSettings game = GameSettings.Instance;
            return active && game != null && !game.EditMode && !game.IsNetworkMode &&
                SelectorController.Instance != null && SelectorController.Instance.DoneLoading &&
                TimeOfDay.Instance != null && game.sActorManager != null;
        }

        private void LateUpdate()
        {
            if (!Playing())
                return;
            if (pending != null)
            {
                foreach (string name in pending)
                {
                    Team team;
                    if (GameSettings.Instance.sActorManager.Teams.TryGetValue(name, out team))
                        enabledTeams.Add(team.HR);
                }
                pending = null;
            }

            TeamWindow window = HUD.Instance == null ? null : HUD.Instance.TeamWindow;
            bool visible = window != null && window.Window.Shown;
            if (enabledTeams.Count > 0 && (SDateTime.Now().ToInt() != lastMinute ||
                (visible && HasWorkdayEdit())))
                Sync();
            if (visible)
                column.Update(window.TeamList);
        }

        // The native Departure buttons and bulk edits work even while paused.
        private bool HasWorkdayEdit()
        {
            foreach (Team team in GameSettings.Instance.sActorManager.Teams.Values)
                if (IsSplit(team) && team.WorkHours != ShiftClock.Hours)
                    return true;
            return false;
        }

        private void HourPassed(object sender, EventArgs args)
        {
            // Fast-forward can advance several hours inside one frame.
            if (Playing() && enabledTeams.Count > 0 && pending == null)
                Sync();
        }

        private void Sync()
        {
            lastMinute = SDateTime.Now().ToInt();
            arrivals.Sync(GameSettings.Instance.sActorManager, enabledTeams, lastMinute);
        }

        internal bool IsSplit(Team team)
        {
            return enabledTeams.Contains(team.HR);
        }

        internal void SetSplit(Team team, bool split)
        {
            if (!Playing() || split == IsSplit(team))
                return;
            if (split)
            {
                if (team.WorkHours != ShiftClock.Hours)
                    return;
                enabledTeams.Add(team.HR);
            }
            else
                enabledTeams.Remove(team.HR);
            Sync();
        }

        internal void MoveArrival(Team team, int step)
        {
            if (!Playing())
                return;
            lastMinute = SDateTime.Now().ToInt();
            arrivals.MoveStart(GameSettings.Instance.sActorManager, enabledTeams, lastMinute, team, step);
            CalendarWindow.ScheduleRefresh = true;
        }
    }
}
