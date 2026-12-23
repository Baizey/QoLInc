using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace QoLInc
{
    // IDs are local to a single meeting. A model cannot name a global game
    // object or substitute another executive's product.
    internal abstract class ExecutiveOrder
    {
        public readonly SimulatedCompany Company;

        public string Rejection { get; protected set; }
        public abstract bool Accepts(string kind, uint amount);
        public abstract string Execute(MarketSimulation market, SDateTime now, uint amount);

        protected ExecutiveOrder(SimulatedCompany company)
        {
            Company = company;
        }
    }

    internal class Decision
    {
        public Executive Actor;
        public string Kind, Note, Strategy, Checkpoint, Lessons;
        public string Status = "skipped", Result = "Company or executive changed";
        public uint Amount;
        public ShareQuote Quote;
        public ExecutiveOrder Instruction;
        public string Rejection { get { return (Instruction == null ? null : Instruction.Rejection) ?? "unavailable or changed"; } }
    }

    // Only Snapshot (plain data) goes to workers. Live game references and
    // validation stay with this meeting on the main thread.
    internal class Meeting
    {
        public readonly int Month;
        public readonly string Id = Guid.NewGuid().ToString("N");
        public readonly string Snapshot;
        public readonly SDateTime Date;
        public int Count { get { return actors.Count; } }
        public IEnumerable<uint> Participants { get { return actors.Keys; } }
        public readonly HashSet<uint> Revoked = new HashSet<uint>();
        public readonly Dictionary<uint, Decision> Completed = new Dictionary<uint, Decision>();
        private readonly Dictionary<uint, Executive> actors = new Dictionary<uint, Executive>();
        private readonly HashSet<uint> planned = new HashSet<uint>();
        private readonly ProductDesk desk;
        private readonly List<ShareQuote> quotes = new List<ShareQuote>();

        public static string Encode(string value)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? ""));
        }

        public static void Row(StringBuilder output, params object[] fields)
        {
            for (int i = 0; i < fields.Length; i++)
            {
                if (i > 0) output.Append('\t');
                output.Append(Convert.ToString(fields[i], CultureInfo.InvariantCulture));
            }
            output.Append('\n');
        }

        public Meeting(RivalCouncil council, GameSettings game, SDateTime now, List<Executive> participants)
        {
            Date = now;
            Month = RivalCouncil.Month(now);
            StringBuilder output = new StringBuilder();
            Row(output, "month", (now.Month + 1).ToString("00") + "/" + now.RealYear);
            foreach (DistributionPlatform store in game.simulation.DistributionPlatforms)
                if (Executive.LiveStore(store))
                    Row(output, "store", Encode(store.Owner.Name), Encode(store.Software.Name), store.MarketShare,
                        Executive.BasisPoints(store));
            desk = new ProductDesk(game.simulation);
            foreach (Executive actor in participants)
            {
                SimulatedCompany buyer = actor.Company;
                actors.Add(buyer.ID, actor);
                BoardRecord record = council.RecordFor(actor);
                if (record.Strategy != "" && record.Checkpoint != "") planned.Add(buyer.ID);
                Row(output, "actor", buyer.ID, Encode(buyer.Name), Encode(actor.Lead.FullName),
                    Encode(String.Join("\n", actor.Lead.PersonalityTraits ?? new string[0])), actor.Lead.Creativity,
                    buyer.BusinessSavy, actor.Cash, buyer.Fans, actor.Store == null ? -1 : actor.Cut,
                    Encode(record.Minute));
                record.Brief(output, actor, Month);
                desk.Report(output, game, buyer, now);
                bool trading = council.Tradable(game, buyer, Month);
                foreach (SimulatedCompany issuer in game.simulation.Companies.Values)
                {
                    if (issuer == null || buyer == issuer || issuer == game.MyCompany || issuer.Player) continue;
                    // A cooldown removes quotes, not knowledge of a position we own.
                    double stake = issuer.GetCompanyShares(buyer);
                    if (stake > 0 && stake <= 1 && issuer.Shares > 0)
                    {
                        double price = issuer.GetShareWorth(true);
                        if (!Double.IsNaN(price) && !Double.IsInfinity(price))
                            Row(output, "holding", buyer.ID, Encode(issuer.Name), stake, price, price * stake * issuer.Shares);
                    }
                    if (!trading || !council.Tradable(game, issuer, Month)) continue;
                    foreach (NewStock block in issuer.NewStock)
                    {
                        SimulatedCompany holder = block.Buyer as SimulatedCompany;
                        if (!council.Tradable(game, holder, Month)) continue;
                        ShareQuote quote = new ShareQuote(buyer, issuer, holder, block);
                        if (quote.MaxShares == 0) continue;
                        quotes.Add(quote);
                        Row(output, "quote", quotes.Count, buyer.ID, Encode(issuer.Name), Encode(holder.Name),
                            quote.Price.ToString("R", CultureInfo.InvariantCulture), quote.MaxShares, issuer.Shares,
                            issuer.Fans, stake);
                    }
                }
            }
            Snapshot = output.ToString();
        }

        public Executive Actor(uint id)
        {
            Executive actor;
            return actors.TryGetValue(id, out actor) ? actor : null;
        }

        public Decision Resolve(uint id, Dictionary<string, object> fields)
        {
            Executive actor = Actor(id);
            object targetValue, amount;
            if (actor == null || Completed.ContainsKey(id) || fields == null || fields.Count != 7 ||
                !fields.TryGetValue("target", out targetValue) || !(targetValue is uint) ||
                !fields.TryGetValue("amount", out amount) || !(amount is uint)) return null;
            uint target = (uint)targetValue;
            Decision order = new Decision {
                Actor = actor, Kind = Json.Text(fields, "kind"), Amount = (uint)amount, Note = Json.Text(fields, "note"),
                Strategy = Json.Text(fields, "strategy"), Checkpoint = Json.Text(fields, "checkpoint"), Lessons = Json.Text(fields, "lessons")
            };
            if (String.IsNullOrEmpty(order.Kind) || order.Note == "" || !BoardRecord.ValidLine(order.Note, 140) ||
                !BoardRecord.ValidPlan(order.Strategy, order.Checkpoint, order.Lessons) ||
                (!planned.Contains(id) && (order.Strategy == "" || order.Checkpoint == ""))) return null;
            switch (order.Kind)
            {
                case "buy":
                    if (target == 0 || target > quotes.Count) return null;
                    order.Quote = quotes[(int)target - 1];
                    if (order.Quote.Buyer != order.Actor.Company || order.Amount == 0 ||
                        order.Amount > order.Quote.MaxShares) return null;
                    break;
                case "cut":
                    if (target != 0 || order.Actor.Store == null || order.Amount < 500 || order.Amount > 3000 ||
                        Math.Abs((int)order.Amount - order.Actor.Cut) > 200) return null;
                    break;
                case "hold":
                    if (target != 0 || order.Amount != 0) return null;
                    break;
                default:
                    order.Instruction = desk.Resolve(order, target);
                    if (order.Instruction == null) return null;
                    break;
            }
            return order;
        }
    }
}
