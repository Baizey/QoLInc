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
    }

    // Only the native mod setting and a mod-local XML asset cross processes.
    // Encode free text independently of the tabular framing, then wrap the
    // whole snapshot as a single settings line, even for multiline names.
    internal class Meeting
    {
        public readonly int Month;
        public readonly string Id = Guid.NewGuid().ToString("N");
        public readonly string Request;
        public readonly int TimeoutSeconds;
        private readonly Dictionary<uint, Executive> actors = new Dictionary<uint, Executive>();
        private readonly HashSet<uint> planned = new HashSet<uint>();
        private readonly ProductDesk desk;
        private readonly List<ShareQuote> quotes = new List<ShareQuote>();

        public static string Encode(string value)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? ""));
        }

        private static readonly UTF8Encoding StrictText = new UTF8Encoding(false, true);

        private static string Decode(string value)
        {
            // Workshop wraps each method separately. Reject bad input here,
            // before the injected handler can turn it into a ModException.
            try
            {
                byte[] bytes = Convert.FromBase64String(value);
                return Convert.ToBase64String(bytes) == value ? StrictText.GetString(bytes) : null;
            }
            catch (FormatException) { return null; }
            catch (DecoderFallbackException) { return null; }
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

        public Meeting(RivalCouncil council, GameSettings game, SDateTime now, List<Executive> selected, string session)
        {
            Month = RivalCouncil.Month(now);
            // Companion runs six conversations at a time, each with a 110s deadline.
            TimeoutSeconds = 15 + 110 * ((selected.Count + 5) / 6);
            StringBuilder output = new StringBuilder();
            Row(output, "month", (now.Month + 1).ToString("00") + "/" + now.RealYear);
            foreach (DistributionPlatform store in game.simulation.DistributionPlatforms)
                if (Executive.LiveStore(store))
                    Row(output, "store", Encode(store.Owner.Name), Encode(store.Software.Name), store.MarketShare,
                        Executive.BasisPoints(store));
            desk = new ProductDesk(game.simulation);
            foreach (Executive actor in selected)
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
            Request = session + ":" + Id + ":" + Encode(output.ToString());
        }

        // A proposal is not evidence that the game executed it. Report only
        // after the full batch, including payments from other participants.
        public static string Receipt(List<Decision> decisions)
        {
            StringBuilder output = new StringBuilder();
            foreach (Decision decision in decisions)
            {
                string cash = decision.Status == "skipped" ? "" :
                    decision.Actor.Company.Money.ToString("R", CultureInfo.InvariantCulture);
                Row(output, decision.Actor.Company.ID, decision.Status, Encode(decision.Result), cash);
            }
            return Encode(output.ToString());
        }

        // Validate the entire batch before performing the first native call.
        public List<Decision> Parse(string payload)
        {
            // Per actor: 920 UTF-16 units, framing and two layers of base64.
            if (payload.Length > 5120L * actors.Count) return null;
            List<Decision> orders = new List<Decision>();
            HashSet<uint> seen = new HashSet<uint>();
            string decoded = Decode(payload);
            if (decoded == null) return null;
            foreach (string row in decoded.Split('\n'))
            {
                string[] f = row.Split('\t');
                Decision order = new Decision();
                uint id, target;
                if (f.Length != 8 || !UInt32.TryParse(f[0], out id) || !actors.TryGetValue(id, out order.Actor) ||
                    !seen.Add(id) || !UInt32.TryParse(f[2], out target) || !UInt32.TryParse(f[3], out order.Amount))
                    return null;
                order.Kind = f[1];
                order.Note = Decode(f[4]);
                order.Strategy = Decode(f[5]);
                order.Checkpoint = Decode(f[6]);
                order.Lessons = Decode(f[7]);
                if (order.Note == "" || !BoardRecord.ValidLine(order.Note, 140) ||
                    !BoardRecord.ValidPlan(order.Strategy, order.Checkpoint, order.Lessons)) return null;
                if (order.Kind == "error")
                {
                    if (order.Strategy != "" || order.Checkpoint != "" || order.Lessons != "") return null;
                }
                else if (!planned.Contains(id) && (order.Strategy == "" || order.Checkpoint == "")) return null;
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
                    case "error":
                        if (target != 0 || order.Amount != 0) return null;
                        break;
                    default:
                        order.Instruction = desk.Resolve(order, target);
                        if (order.Instruction == null) return null;
                        break;
                }
                orders.Add(order);
            }
            return orders.Count == actors.Count ? orders : null;
        }
    }
}
