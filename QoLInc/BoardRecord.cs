using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace QoLInc
{
    // One current lead per company. The model maintains the plan; only the
    // game writes dated outcomes. None of these objects enter the save graph.
    internal class BoardRecord
    {
        private const int ActionLimit = 6;
        private readonly string leader;
        private Employee boundLead;
        private SimulatedCompany boundCompany;
        private int? hired;
        public string Minute = "", Strategy = "", Checkpoint = "", Lessons = "";
        private string revised = "", lastAttempt = "";
        private string pauseDate = "", reports = "";
        private List<string> actions = new List<string>();
        private int observed = -1;
        private double cash;

        public BoardRecord(string leader)
        {
            this.leader = leader;
        }

        // Single-player employees have no persistent unique ID. Match their
        // hire as well as name/birth date on disk, then pin live references.
        public bool Matches(Executive actor)
        {
            if (leader != actor.Identity || (hired.HasValue && hired.Value != actor.Lead.Hired.ToInt())) return false;
            if (boundLead == null) Bind(actor);
            return boundLead == actor.Lead && boundCompany == actor.Company;
        }

        private void Bind(Executive actor)
        {
            boundLead = actor.Lead;
            boundCompany = actor.Company;
            hired = actor.Lead.Hired.ToInt();
        }

        public bool Current()
        {
            return boundCompany == null || boundCompany.LeadDesigner == boundLead;
        }

        public static bool ValidLine(string text, int limit)
        {
            if (text == null || text.Length > limit || text.Trim() != text ||
                (text.Length > 0 && (text[0] == '\ufeff' || text[text.Length - 1] == '\ufeff'))) return false;
            bool visible = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (Char.IsControl(c) || c == '\u2028' || c == '\u2029') return false;
                if (!Char.IsWhiteSpace(c) && Char.GetUnicodeCategory(text, i) != UnicodeCategory.Format) visible = true;
                if (Char.IsSurrogatePair(text, i)) i++;
            }
            return text == "" || visible;
        }

        public static bool ValidPlan(string strategy, string checkpoint, string lessons)
        {
            return ValidLine(strategy, 360) && ValidLine(checkpoint, 180) && ValidLine(lessons, 240);
        }

        public static bool ValidReports(string reports)
        {
            if (reports == "") return true;
            if (reports == null || reports.Length > 100) return false;
            HashSet<string> remaining = new HashSet<string> {
                "list_investments", "inspect_stores", "inspect_portfolio", "inspect_operations", "research_markets"
            };
            foreach (string report in reports.Split(','))
                if (!remaining.Remove(report)) return false;
            return true;
        }

        private static bool ValidDate(string date)
        {
            if (date == null || date.Length != 7 || date[2] != '/') return false;
            for (int i = 0; i < date.Length; i++)
                if (i != 2 && (date[i] < '0' || date[i] > '9')) return false;
            int month = (date[0] - '0') * 10 + date[1] - '0';
            return month >= 1 && month <= 12;
        }

        public void Brief(StringBuilder output, Executive actor, int month)
        {
            uint id = actor.Company.ID;
            int elapsed = observed >= 0 && observed < month && !Double.IsNaN(cash) && !Double.IsInfinity(cash)
                ? month - observed : 0;
            Meeting.Row(output, "financial", id, elapsed == 0 ? 0 : actor.Cash - cash, elapsed);
            if (pauseDate != "") Meeting.Row(output, "resume", id, pauseDate, reports);
            if (lastAttempt == "" && Strategy == "") return;
            Meeting.Row(output, "continuity", id, Meeting.Encode(Strategy), Meeting.Encode(Checkpoint),
                Meeting.Encode(Lessons), revised, Meeting.Encode(lastAttempt), Meeting.Encode(String.Join("\n", actions.ToArray())));
        }

        // Game-generated names can contain line breaks. Keep one bounded line
        // per event so no product or company can manufacture journal entries.
        internal static string Event(string date, string action)
        {
            StringBuilder line = new StringBuilder(date + " · ");
            foreach (char c in action)
            {
                if (line.Length >= 200 && !Char.IsLowSurrogate(c)) break;
                line.Append(Char.IsControl(c) || c == '\u2028' || c == '\u2029' ? ' ' : c);
            }
            return line.ToString().TrimEnd();
        }

        // Remember which reports to refresh, never their contents or order IDs.
        public void Pause(Executive actor, SDateTime now, string reports)
        {
            if (!ValidReports(reports) || !Matches(actor)) return;
            pauseDate = Operations.Date(now);
            this.reports = reports;
        }

        public void Record(Decision order, SDateTime now, string action)
        {
            Bind(order.Actor);
            pauseDate = reports = "";
            string date = Operations.Date(now);
            if (action == null)
            {
                lastAttempt = Event(date, "Rejected " + order.Kind + " (" + order.Rejection + "). No action taken.");
                return;
            }
            lastAttempt = Event(date, action);
            if (order.Kind != "hold")
            {
                actions.Insert(0, lastAttempt);
                if (actions.Count > ActionLimit) actions.RemoveAt(ActionLimit);
            }
            if (order.Strategy != "" && order.Strategy != Strategy)
            {
                Strategy = order.Strategy;
                revised = date;
            }
            if (order.Checkpoint != "") Checkpoint = order.Checkpoint;
            if (order.Lessons != "") Lessons = order.Lessons;
            Minute = action + ": " + order.Note;
            observed = RivalCouncil.Month(now);
            cash = order.Actor.Cash;
        }

        public WriteDictionary Save()
        {
            WriteDictionary data = new WriteDictionary();
            data["Leader"] = leader;
            if (hired.HasValue) data["Hired"] = hired.Value;
            if (pauseDate != "")
            {
                data["PauseDate"] = pauseDate;
                data["Reports"] = reports;
            }
            data["Minute"] = Minute;
            data["Observed"] = observed;
            data["Cash"] = cash;
            data["Strategy"] = Strategy;
            data["Checkpoint"] = Checkpoint;
            data["Lessons"] = Lessons;
            data["Revised"] = revised;
            data["LastAttempt"] = lastAttempt;
            data["Actions"] = new List<string>(actions);
            return data;
        }

        public static Dictionary<uint, BoardRecord> Load(WriteDictionary data)
        {
            Dictionary<uint, BoardRecord> result = new Dictionary<uint, BoardRecord>();
            Dictionary<uint, WriteDictionary> saved = data.Get<Dictionary<uint, WriteDictionary>>("IntrigueRecords", null);
            if (saved == null)
            {
                // Earlier versions stored only the last successful minute and
                // treasury observation. Retain them without inventing a plan.
                Dictionary<uint, string> leaders = data.Get("IntrigueLeaders", new Dictionary<uint, string>());
                Dictionary<uint, string> notes = data.Get("IntrigueNotes", new Dictionary<uint, string>());
                Dictionary<uint, double> balances = data.Get("IntrigueCash", new Dictionary<uint, double>());
                Dictionary<uint, int> dates = data.Get("IntrigueObserved", new Dictionary<uint, int>());
                foreach (uint id in leaders.Keys)
                {
                    string note;
                    if (!notes.TryGetValue(id, out note)) continue;
                    BoardRecord record = new BoardRecord(leaders[id]);
                    record.Minute = note;
                    if (balances.TryGetValue(id, out record.cash) && dates.ContainsKey(id)) record.observed = dates[id];
                    result.Add(id, record);
                }
                return result;
            }
            foreach (KeyValuePair<uint, WriteDictionary> entry in saved)
            {
                WriteDictionary row = entry.Value;
                if (row == null) continue;
                BoardRecord record = new BoardRecord(row.Get("Leader", ""));
                int stamp = row.Get("Hired", Int32.MinValue);
                if (stamp != Int32.MinValue) record.hired = stamp;
                string pauseDate = row.Get<object>("PauseDate", null) as string;
                string reports = row.Get<object>("Reports", null) as string;
                if (record.hired.HasValue && ValidDate(pauseDate) && ValidReports(reports))
                {
                    record.pauseDate = pauseDate;
                    record.reports = reports;
                }
                record.Minute = row.Get("Minute", "");
                record.observed = row.Get("Observed", -1);
                record.cash = row.Get("Cash", 0.0);
                string strategy = row.Get("Strategy", ""), checkpoint = row.Get("Checkpoint", "");
                string lessons = row.Get("Lessons", ""), date = row.Get("Revised", "");
                if (strategy != "" && checkpoint != "" && ValidPlan(strategy, checkpoint, lessons) && ValidDate(date))
                {
                    record.Strategy = strategy;
                    record.Checkpoint = checkpoint;
                    record.Lessons = lessons;
                    record.revised = date;
                }
                string attempt = row.Get("LastAttempt", "");
                if (ValidLine(attempt, 201)) record.lastAttempt = attempt;
                List<string> history = row.Get<List<string>>("Actions", null);
                result.Add(entry.Key, record);
                if (history == null) continue;
                foreach (string action in history)
                {
                    if (record.actions.Count == ActionLimit) break;
                    if (action != "" && ValidLine(action, 201)) record.actions.Add(action);
                }
            }
            return result;
        }
    }
}
