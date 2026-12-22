using System;
using System.Collections.Generic;

namespace QoLInc
{
    internal class RivalCouncil
    {
        public const int Limit = 6;
        public readonly Dictionary<SimulatedCompany, Employee> Selected = new Dictionary<SimulatedCompany, Employee>();
        public List<string> History = new List<string>();
        public string Status = "Select rivals · Start the Codex companion";
        public Meeting Pending;
        public bool Enabled() { return session != null; }
        private string session;
        private int lastMonth = -1;
        private Dictionary<uint, string> leaders = new Dictionary<uint, string>();
        private Dictionary<uint, string> notes = new Dictionary<uint, string>();
        private Dictionary<uint, double> cash = new Dictionary<uint, double>();
        private Dictionary<uint, int> observed = new Dictionary<uint, int>();
        private Dictionary<uint, int> cooldown = new Dictionary<uint, int>();

        // Neither the old simulation toggle nor loading a save grants consent
        // to send game data or use a ChatGPT subscription.
        public void Save(WriteDictionary data)
        {
            if (lastMonth < 0 && History.Count == 0) return;
            data["IntrigueMonth"] = lastMonth;
            data["IntrigueLeaders"] = new Dictionary<uint, string>(leaders);
            data["IntrigueNotes"] = new Dictionary<uint, string>(notes);
            data["IntrigueCash"] = new Dictionary<uint, double>(cash);
            data["IntrigueObserved"] = new Dictionary<uint, int>(observed);
            data["IntrigueCooldown"] = new Dictionary<uint, int>(cooldown);
            data["IntrigueHistory"] = new List<string>(History);
        }

        public void Load(WriteDictionary data)
        {
            Stop("Select rivals · Start the Codex companion");
            Selected.Clear();
            lastMonth = data.Get("IntrigueMonth", -1);
            leaders = new Dictionary<uint, string>(data.Get("IntrigueLeaders", new Dictionary<uint, string>()));
            notes = new Dictionary<uint, string>(data.Get("IntrigueNotes", new Dictionary<uint, string>()));
            cash = new Dictionary<uint, double>(data.Get("IntrigueCash", new Dictionary<uint, double>()));
            observed = new Dictionary<uint, int>(data.Get("IntrigueObserved", new Dictionary<uint, int>()));
            cooldown = new Dictionary<uint, int>(data.Get("IntrigueCooldown", new Dictionary<uint, int>()));
            History = new List<string>(data.Get("IntrigueHistory", new List<string>()));
        }

        public static bool Available(GameSettings game)
        {
            return game != null && !game.IsNetworkMode && !game.EditMode && !game.CampaignMode && !game.PreSimActive &&
                game.MyCompany != null && game.simulation != null && game.simulation.SimulateCompanies;
        }

        private static bool Eligible(GameSettings game, SimulatedCompany company)
        {
            SimulatedCompany current;
            return company != null && company != game.MyCompany && !company.Player && !company.Bankrupt &&
                !company.IsSubsidiary() && company.Autonomous && !company.CampaignProtected && !company.TakeOver.HasValue &&
                company.LeadDesigner != null && game.simulation.Companies.TryGetValue(company.ID, out current) &&
                current == company && company.GetCompanyShares(game.MyCompany) < .5;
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

        public string Memory(Executive actor)
        {
            string previous, note;
            uint id = actor.Company.ID;
            return leaders.TryGetValue(id, out previous) && previous == actor.Identity && notes.TryGetValue(id, out note)
                ? note : "";
        }

        public double CashChange(Executive actor, int month, out int months)
        {
            uint id = actor.Company.ID;
            double previous;
            int date;
            months = 0;
            if (Memory(actor) == "" || !cash.TryGetValue(id, out previous) ||
                !observed.TryGetValue(id, out date) || date >= month) return 0;
            months = month - date;
            return actor.Cash - previous;
        }

        public static int Month(SDateTime now) { return now.Year * 12 + now.Month; }

        public void Stop(string reason)
        {
            session = null;
            Pending = null;
            Status = reason;
        }

        public void Start(GameSettings game, SDateTime now, string greeting)
        {
            if (Enabled() || !Available(game) || Selected.Count == 0 || Selected.Count > Limit) return;
            string[] parts = (greeting ?? "").Split(':');
            if (parts.Length != 2 || parts[0].Length != 32 || parts[1] != "ready")
            {
                Stop("Start the Codex companion first");
                return;
            }
            session = parts[0];
            Status = "Codex · Next meeting next month";
            Begin(game, now);
        }

        public void Begin(GameSettings game, SDateTime now)
        {
            int month = Month(now);
            if (!Enabled() || month <= lastMonth) return;
            if (!Available(game) || Pending != null) { Stop("Meeting expired"); return; }
            List<Executive> participants = Executives(game).FindAll(delegate(Executive actor) {
                Employee lead;
                return Selected.TryGetValue(actor.Company, out lead) && lead == actor.Lead;
            });
            if (participants.Count != Selected.Count) { Stop("Rivals changed · Reselect executives"); Selected.Clear(); return; }
            Pending = new Meeting(this, game, now, participants, session);
            Status = "Codex · Waiting for " + participants.Count + " executives";
        }

        public void Receive(GameSettings game, SDateTime now, string reply)
        {
            if (!Enabled() || Pending == null) return;
            int month = Month(now);
            if (!Available(game) || month != Pending.Month) { Stop("Meeting expired"); return; }
            string[] parts = (reply ?? "").Split(':');
            if (parts.Length != 4 || parts[0] != session || parts[1] != Pending.Id) return;
            List<Decision> decisions = Pending.Parse(parts[3]);
            if (decisions == null || (parts[2] != "last" && parts[2] != "more"))
            {
                Stop("Invalid companion response");
                return;
            }
            Pending = null;
            lastMonth = month;
            foreach (uint id in new List<uint>(cooldown.Keys))
                if (month >= cooldown[id] || !game.simulation.Companies.ContainsKey(id)) cooldown.Remove(id);
            foreach (uint id in new List<uint>(leaders.Keys))
                if (!game.simulation.Companies.ContainsKey(id))
                {
                    leaders.Remove(id);
                    notes.Remove(id);
                    cash.Remove(id);
                    observed.Remove(id);
                }
            bool failed = false;
            foreach (Decision decision in decisions)
            {
                if (decision.Kind == "error") failed = true;
                Apply(game, now, decision);
            }
            if (decisions.Exists(d => d.Actor.Company.LeadDesigner != d.Actor.Lead))
            {
                Selected.Clear();
                Stop("Leadership changed · Reselect executives");
            }
            else if (failed) Stop("Codex error · Check Activity and companion");
            else if (parts[2] == "last") Stop("Round limit reached · See Activity");
            else Status = "Codex · Monthly meetings active";
        }

        private void Apply(GameSettings game, SDateTime now, Decision order)
        {
            Executive actor = order.Actor;
            SimulatedCompany company = actor.Company;
            Employee selected;
            if (!Selected.TryGetValue(company, out selected) || selected != actor.Lead || !Eligible(game, company) ||
                company.LeadDesigner != actor.Lead) return;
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
            if (action != null)
            {
                leaders[company.ID] = actor.Identity;
                cash[company.ID] = actor.Cash;
                observed[company.ID] = lastMonth;
                notes[company.ID] = action + ": " + order.Note;
            }
            string result = order.Kind == "error" ? "Codex unavailable" : action ?? "Rejected · unavailable or changed";
            History.Insert(0, (now.Month + 1).ToString("00") + "/" + now.RealYear + "    " + company.Name + " · " +
                actor.Lead.FullName + " · " + result + "\n" + order.Note);
            if (History.Count > 64) History.RemoveAt(64);
        }
    }
}
