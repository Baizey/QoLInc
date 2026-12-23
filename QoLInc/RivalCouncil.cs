using System;
using System.Collections.Generic;

namespace QoLInc
{
    internal class RivalCouncil
    {
        public List<string> History = new List<string>();
        public string Status = "Codex off";
        public Meeting Pending;
        private bool enabled;
        private readonly Dictionary<uint, SimulatedCompany.ProductPrototype> commissions =
            new Dictionary<uint, SimulatedCompany.ProductPrototype>();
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
            Stop("Codex off");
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

        // Checked by the native strategy guards for each company as it acts,
        // even between meetings. A vacancy must be allowed to fill itself.
        public bool Controls(GameSettings game, SimulatedCompany company)
        {
            return enabled && Available(game) && Eligible(game, company);
        }

        // Only a project commissioned in this session may rejoin the native
        // work-offer branch. Never infer ownership from a name or queue slot.
        public bool ClaimStart(SimulatedCompany company, SimulatedCompany.ProductPrototype project)
        {
            SimulatedCompany.ProductPrototype commissioned;
            if (!enabled || !commissions.TryGetValue(company.ID, out commissioned) ||
                !Object.ReferenceEquals(project, commissioned) || project.DevCompany != company) return false;
            commissions.Remove(company.ID);
            return !project.InHouse && !project.PrintDeal && !project.IsInDeal();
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

        public static List<SimulatedCompany> Vacancies(GameSettings game)
        {
            List<SimulatedCompany> vacant = new List<SimulatedCompany>();
            if (Available(game))
                foreach (SimulatedCompany company in game.simulation.Companies.Values)
                    if (EligibleCompany(game, company) && company.LeadDesigner == null) vacant.Add(company);
            return vacant;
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
            commissions.Clear();
            vacantMonth = -1;
            Pending = null;
            Status = reason;
        }

        public void Start(GameSettings game, SDateTime now)
        {
            if (Enabled() || !Available(game)) return;
            enabled = true;
            Status = "Next meeting next month";
            Begin(game, now);
        }

        public void Begin(GameSettings game, SDateTime now)
        {
            int month = Month(now);
            if (!Enabled() || month <= lastMonth || month == vacantMonth || (Pending != null && month <= Pending.Month)) return;
            if (!Available(game)) { Stop("Meeting unavailable"); return; }
            foreach (uint id in new List<uint>(cooldown.Keys))
                if (month >= cooldown[id] || !game.simulation.Companies.ContainsKey(id)) cooldown.Remove(id);
            foreach (uint id in new List<uint>(records.Keys))
                if (!game.simulation.Companies.ContainsKey(id)) records.Remove(id);
            foreach (uint id in new List<uint>(commissions.Keys))
            {
                SimulatedCompany owner;
                if (!game.simulation.Companies.TryGetValue(id, out owner) || !Controls(game, owner) ||
                    !owner.ProjectQueue.Contains(commissions[id])) commissions.Remove(id);
            }
            // Confirmation covers the whole market. Freeze identities only for this meeting.
            List<Executive> participants = Executives(game);
            if (participants.Count == 0)
            {
                vacantMonth = month;
                Pending = null;
                Status = "Waiting for eligible rivals";
                return;
            }
            Pending = new Meeting(this, game, now, participants);
            Status = "Waiting for " + participants.Count + " executives";
        }

        public bool Authorized(GameSettings game, Meeting meeting, uint id)
        {
            if (meeting == null || Pending != meeting || !Enabled() || !Available(game) || meeting.Completed.ContainsKey(id)) return false;
            Executive actor = meeting.Actor(id);
            if (actor == null || meeting.Revoked.Contains(id)) return false;
            if (EligibleCompany(game, actor.Company) && actor.CurrentLead()) return true;
            // A returning company or lead must wait for a fresh snapshot.
            meeting.Revoked.Add(id);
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
                Status = "Monthly meetings active";
            }
            return decision;
        }

        private void Apply(GameSettings game, SDateTime now, Decision order)
        {
            Executive actor = order.Actor;
            SimulatedCompany company = actor.Company;
            string action = null;
            if (order.Instruction != null)
            {
                action = order.Instruction.Execute(game.simulation, now, order.Amount);
                DevelopmentOrder design = order.Instruction as DevelopmentOrder;
                if (action != null && design != null) commissions[company.ID] = design.Queued;
            }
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
            order.Result = order.Kind == "error" ? "Deferred" : action ?? ("Rejected · " + order.Rejection);
            History.Insert(0, (now.Month + 1).ToString("00") + "/" + now.RealYear + "    " + company.Name + " · " +
                actor.Lead.FullName + " · " + order.Result + "\n" + order.Note);
        }
    }
}
