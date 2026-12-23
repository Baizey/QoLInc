using System;
using System.Collections.Generic;

namespace QoLInc
{
    internal class RivalCouncil
    {
        // A mandate follows this company, never a designer who leaves for another firm.
        public readonly HashSet<SimulatedCompany> Selected = new HashSet<SimulatedCompany>();
        public List<string> History = new List<string>();
        public string Status = "Select rivals";
        public Meeting Pending;
        private bool enabled;
        public bool Enabled() { return enabled; }
        private int lastMonth = -1, vacantMonth = -1;
        private Dictionary<uint, BoardRecord> records = new Dictionary<uint, BoardRecord>();
        private Dictionary<uint, int> cooldown = new Dictionary<uint, int>();

        // Neither the old simulation toggle nor loading a save grants consent
        // to send game data or use a ChatGPT subscription.
        public void Save(WriteDictionary data)
        {
            if (lastMonth < 0 && History.Count == 0 && records.Count == 0) return;
            data["IntrigueMonth"] = lastMonth;
            Dictionary<uint, WriteDictionary> saved = new Dictionary<uint, WriteDictionary>();
            foreach (KeyValuePair<uint, BoardRecord> entry in records)
                if (entry.Value.Current()) saved.Add(entry.Key, entry.Value.Save());
            data["IntrigueRecords"] = saved;
            data["IntrigueCooldown"] = new Dictionary<uint, int>(cooldown);
            data["IntrigueHistory"] = new List<string>(History);
        }

        public void Load(WriteDictionary data)
        {
            Stop("Select rivals");
            Selected.Clear();
            lastMonth = data.Get("IntrigueMonth", -1);
            records = BoardRecord.Load(data);
            cooldown = new Dictionary<uint, int>(data.Get("IntrigueCooldown", new Dictionary<uint, int>()));
            History = new List<string>(data.Get("IntrigueHistory", new List<string>()));
        }

        public static bool Available(GameSettings game)
        {
            return game != null && !game.IsNetworkMode && !game.EditMode && !game.CampaignMode && !game.PreSimActive &&
                game.MyCompany != null && game.simulation != null && game.simulation.SimulateCompanies;
        }

        private static bool EligibleCompany(GameSettings game, SimulatedCompany company)
        {
            SimulatedCompany current;
            return company != null && company != game.MyCompany && !company.Player && !company.Bankrupt &&
                !company.IsSubsidiary() && company.Autonomous && !company.CampaignProtected && !company.TakeOver.HasValue &&
                game.simulation.Companies.TryGetValue(company.ID, out current) &&
                Object.ReferenceEquals(current, company) && company.GetCompanyShares(game.MyCompany) < .5;
        }

        private static bool Eligible(GameSettings game, SimulatedCompany company)
        {
            return EligibleCompany(game, company) && company.LeadDesigner != null;
        }

        public bool Tradable(GameSettings game, SimulatedCompany company, int month)
        {
            int ready;
            return Eligible(game, company) && company.StockQuarantine <= 0 &&
                (!cooldown.TryGetValue(company.ID, out ready) || month >= ready);
        }

        public static List<Executive> Executives(GameSettings game)
        {
            List<Executive> list = new List<Executive>();
            if (Available(game))
                foreach (SimulatedCompany company in game.simulation.Companies.Values)
                    if (Eligible(game, company)) list.Add(new Executive(company, game.simulation));
            return list;
        }

        // Only currently eligible firms can be added. Future firms require a new selection.
        public void AddAll(GameSettings game)
        {
            if (Enabled() || !Available(game)) return;
            Selected.Clear();
            foreach (Executive actor in Executives(game)) Selected.Add(actor.Company);
        }

        public bool IsSelected(Executive actor)
        {
            return Selected.Contains(actor.Company);
        }

        public void RefreshDraft(GameSettings game)
        {
            if (Enabled() || !Available(game)) return;
            PruneSelection(game);
        }

        private void PruneSelection(GameSettings game)
        {
            // An active mandate can span a vacancy. A draft can only show staffed firms.
            Selected.RemoveWhere(delegate(SimulatedCompany company) {
                return !EligibleCompany(game, company) || (!enabled && company.LeadDesigner == null);
            });
        }

        public List<SimulatedCompany> Vacancies(GameSettings game)
        {
            List<SimulatedCompany> vacant = new List<SimulatedCompany>();
            if (Enabled() && Available(game))
                foreach (SimulatedCompany company in Selected)
                    if (company.LeadDesigner == null && EligibleCompany(game, company)) vacant.Add(company);
            return vacant;
        }

        public void ClearSelection()
        {
            if (!Enabled()) Selected.Clear();
        }

        public BoardRecord RecordFor(Executive actor)
        {
            BoardRecord record;
            return records.TryGetValue(actor.Company.ID, out record) && record.Matches(actor)
                ? record : new BoardRecord(actor.Identity);
        }

        public static int Month(SDateTime now) { return now.Year * 12 + now.Month; }

        public void Stop(string reason)
        {
            enabled = false;
            vacantMonth = -1;
            Pending = null;
            Status = reason;
        }

        public void Start(GameSettings game, SDateTime now)
        {
            if (Enabled() || !Available(game) || Selected.Count == 0) return;
            enabled = true;
            Status = "Next meeting next month";
            Begin(game, now);
        }

        public void Begin(GameSettings game, SDateTime now)
        {
            int month = Month(now);
            if (!Enabled() || month <= lastMonth || month == vacantMonth || (Pending != null && month <= Pending.Month)) return;
            if (!Available(game)) { Stop("Meeting unavailable"); return; }
            PruneSelection(game);
            if (Selected.Count == 0) { Stop("No eligible companies left"); return; }
            List<Executive> participants = Executives(game).FindAll(IsSelected);
            if (participants.Count == 0)
            {
                vacantMonth = month;
                Pending = null;
                Status = "Waiting for a lead designer";
                return;
            }
            Pending = new Meeting(this, game, now, participants);
            foreach (uint id in new List<uint>(cooldown.Keys))
                if (month >= cooldown[id] || !game.simulation.Companies.ContainsKey(id)) cooldown.Remove(id);
            foreach (uint id in new List<uint>(records.Keys))
                if (!game.simulation.Companies.ContainsKey(id)) records.Remove(id);
            Status = "Waiting for " + participants.Count + " executives";
        }

        public bool Authorized(GameSettings game, Meeting meeting, uint id)
        {
            if (meeting == null || Pending != meeting || !Enabled() || !Available(game) || meeting.Completed.ContainsKey(id)) return false;
            Executive actor = meeting.Actor(id);
            if (actor == null || !IsSelected(actor)) return false;
            if (EligibleCompany(game, actor.Company)) return actor.CurrentLead();
            // Revoke on detection, even if eligibility returns before other turns finish.
            Selected.Remove(actor.Company);
            return false;
        }

        public void Progress(GameSettings game, Meeting meeting, uint id, string reports)
        {
            if (!Authorized(game, meeting, id) || !BoardRecord.ValidReports(reports)) return;
            Executive actor = meeting.Actor(id);
            BoardRecord record = RecordFor(actor);
            record.Pause(actor, meeting.Date, reports);
            records[id] = record;
        }

        public Decision Finish(GameSettings game, SDateTime now, Meeting meeting, uint id,
            Dictionary<string, object> fields, string failure)
        {
            if (!Enabled() || meeting == null || Pending != meeting || Month(now) != meeting.Month || !Available(game) ||
                meeting.Completed.ContainsKey(id) || meeting.Actor(id) == null) return null;
            Decision decision = meeting.Resolve(id, fields) ?? new Decision {
                Actor = meeting.Actor(id), Kind = "error", Note = failure ?? "Invalid order"
            };
            bool authorized = Authorized(game, meeting, id);
            lastMonth = meeting.Month;
            meeting.Completed.Add(id, decision);
            if (authorized) Apply(game, now, decision);
            int keep = Math.Max(64, meeting.Count);
            if (History.Count > keep) History.RemoveRange(keep, History.Count - keep);
            Status = meeting.Completed.Count + "/" + meeting.Count + " finished";
            if (meeting.Completed.Count == meeting.Count)
            {
                Pending = null;
                PruneSelection(game);
                if (Selected.Count == 0) Stop("No eligible companies left");
                else Status = "Monthly meetings active";
            }
            return decision;
        }

        private void Apply(GameSettings game, SDateTime now, Decision order)
        {
            Executive actor = order.Actor;
            SimulatedCompany company = actor.Company;
            string action = null;
            if (order.Instruction != null) action = order.Instruction.Execute(game.simulation, now, order.Amount);
            else if (order.Kind == "hold") action = "Held";
            else if (order.Kind == "cut" && actor.SetCut(game, order.Amount))
                action = "Fee → " + (order.Amount / 10000.0).ToString("P2");
            else if (order.Kind == "buy" && order.Quote.Execute(this, game, actor, order.Amount, now))
            {
                ShareQuote quote = order.Quote;
                cooldown[company.ID] = cooldown[quote.Issuer.ID] = cooldown[quote.Holder.ID] = lastMonth + 3;
                action = "Bought " + order.Amount + " shares of " + quote.Issuer.Name + " from " + quote.Holder.Name;
            }
            if (order.Kind != "error")
            {
                BoardRecord record = RecordFor(actor);
                record.Record(order, now, action);
                records[company.ID] = record;
            }
            order.Status = order.Kind == "error" ? "error" : action == null ? "rejected" : order.Kind == "hold" ? "held" : "applied";
            order.Result = order.Kind == "error" ? "Deferred" : action ?? "Rejected · unavailable or changed";
            History.Insert(0, (now.Month + 1).ToString("00") + "/" + now.RealYear + "    " + company.Name + " · " +
                actor.Lead.FullName + " · " + order.Result + "\n" + order.Note);
        }
    }
}
