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
            label.text = "Select one 8-hour team in Manage Teams to toggle three shifts. Single-player only.";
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
        private Button toggle;
        private Text caption;
        private Team shownTeam;
        private int shownStart;
        private bool shownSplit;

        public override void OnActivate()
        {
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
            if (toggle != null)
                Destroy(toggle.gameObject);
            toggle = null;
            shownTeam = null;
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

            if (enabledTeams.Count > 0 && SDateTime.Now().ToInt() != lastMinute)
                Sync();
            if (HUD.Instance != null && HUD.Instance.TeamWindow != null && HUD.Instance.TeamWindow.Window.Shown)
                UpdateToggle(HUD.Instance.TeamWindow);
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

        private static Team Selection(TeamWindow window)
        {
            return window.TeamList.Selected.Count == 1 ? window.TeamList.GetFirstSelected<Team>() : null;
        }

        private void UpdateToggle(TeamWindow window)
        {
            if (toggle == null)
            {
                toggle = WindowManager.SpawnButton();
                caption = toggle.GetComponentInChildren<Text>();
                toggle.onClick.AddListener(ToggleSelected);
                WindowManager.AddElementToElement(toggle.gameObject, window.Window.gameObject,
                    new Rect(-458, 4, 180, 24), new Rect(1, 0, 0, 0));
                shownTeam = null;
            }
            Team team = Selection(window);
            if (team == null)
            {
                shownTeam = null;
                toggle.gameObject.SetActive(false);
                return;
            }
            bool split = enabledTeams.Contains(team.HR);
            bool available = split || team.WorkHours == ShiftClock.Hours;
            if (shownTeam == team && shownStart == team.WorkStart && shownSplit == split &&
                toggle.interactable == available)
                return;
            shownTeam = team;
            shownStart = team.WorkStart;
            shownSplit = split;
            toggle.gameObject.SetActive(true);
            toggle.interactable = available;
            if (split)
                caption.text = string.Format("3 shifts: {0:00} / {1:00} / {2:00}", team.WorkStart,
                    ShiftClock.StartHour(team.WorkStart, 1), ShiftClock.StartHour(team.WorkStart, 2));
            else
                caption.text = available ? "Enable 3 shifts" : "3 shifts need 8h";
        }

        private void ToggleSelected()
        {
            if (!Playing())
                return;
            Team team = Selection(HUD.Instance.TeamWindow);
            if (team == null)
                return;
            if (!enabledTeams.Remove(team.HR))
            {
                if (team.WorkHours != ShiftClock.Hours)
                    return;
                enabledTeams.Add(team.HR);
            }
            Sync();
        }
    }
}
