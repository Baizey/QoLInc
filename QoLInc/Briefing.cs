using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Map = System.Collections.Generic.Dictionary<string, object>;
using Rows = System.Collections.Generic.List<object>;

namespace QoLInc
{
    internal class Briefing
    {
        public Map Opening, Reports, Offers;

        private static void Require(bool valid)
        {
            if (!valid) throw new CodexFault("Invalid meeting snapshot");
        }

        private static readonly UTF8Encoding StrictText = new UTF8Encoding(false, true);

        private static string Text(string field)
        {
            try
            {
                byte[] bytes = Convert.FromBase64String(field);
                Require(Convert.ToBase64String(bytes) == field);
                return StrictText.GetString(bytes);
            }
            catch (FormatException) { throw new CodexFault("Invalid meeting text"); }
            catch (DecoderFallbackException) { throw new CodexFault("Invalid meeting text"); }
        }

        private static string Month(string field)
        {
            Require(Regex.IsMatch(field, @"\A(0[1-9]|1[0-2])/[0-9]{4}\z"));
            return field;
        }

        private static long UInt(string field)
        {
            uint value;
            Require(UInt32.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out value));
            return value;
        }

        private static long Target(string field)
        {
            long id = UInt(field);
            Require(id > 0);
            return id;
        }

        private static bool Flag(string field)
        {
            Require(field == "0" || field == "1");
            return field == "1";
        }

        private static double Number(string field)
        {
            double value;
            Require(Double.TryParse(field, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint |
                NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out value) && !Double.IsNaN(value) && !Double.IsInfinity(value));
            return value;
        }

        private static double Positive(string field)
        {
            double value = Number(field);
            Require(value > 0);
            return value;
        }

        // Only stores are public. Route every other record by its explicit owner
        // (buyer for quotes), never by row adjacency or a game-provided name.
        public static Dictionary<uint, Briefing> Build(string snapshot)
        {
            Require(!String.IsNullOrEmpty(snapshot));
            string month = null;
            Rows stores = new Rows();
            var records = new Dictionary<uint, Records>();
            using (StringReader input = new StringReader(snapshot))
            {
                string row;
                while ((row = input.ReadLine()) != null)
                {
                    string[] f = row.Split('\t');
                    if (f[0] == "month")
                    {
                        Require(f.Length == 2 && month == null);
                        month = Month(f[1]);
                    }
                    else if (f[0] == "store")
                    {
                        Require(f.Length == 5);
                        stores.Add(Json.Obj("owner", Text(f[1]), "name", Text(f[2]), "share", Number(f[3]), "cut", UInt(f[4])));
                    }
                    else
                    {
                        Require(f.Length >= 3);
                        uint owner = (uint)UInt(f[f[0] == "quote" ? 2 : 1]);
                        Records own;
                        if (!records.TryGetValue(owner, out own)) records.Add(owner, own = new Records());
                        own.Add(owner, f);
                    }
                }
            }
            Require(month != null && records.Count > 0);
            var result = new Dictionary<uint, Briefing>();
            foreach (var pair in records) result.Add(pair.Key, pair.Value.Finish(month, stores));
            return result;
        }

        private class Records
        {
            private Map actor, financial, continuity;
            private string resumeMonth, resumeReports;
            private readonly Rows holdings = new Rows(), quotes = new Rows(), releases = new Rows(), projects = new Rows();
            private readonly Rows markets = new Rows(), opportunities = new Rows(), ledger = new Rows(), launches = new Rows();
            private readonly Rows campaigns = new Rows(), research = new Rows(), staff = new Rows(), candidates = new Rows();
            private readonly Map summary = new Map();
            private readonly Rows tradeNews = new Rows();

            public void Add(long owner, string[] f)
            {
                switch (f[0])
                {
                    case "actor":
                        Require(f.Length == 11 && actor == null);
                        Rows traits = new Rows();
                        foreach (string trait in Text(f[4]).Split('\n')) if (trait != "") traits.Add(trait);
                        actor = Json.Obj("id", owner, "name", Text(f[2]), "lead", Text(f[3]), "traits", traits,
                            "creativity", Number(f[5]), "savvy", Number(f[6]), "cash", Number(f[7]), "fans", Number(f[8]),
                            "cut", f[9] == "-1" ? null : (object)UInt(f[9]), "memory", Text(f[10]));
                        break;
                    case "resume":
                        Require(f.Length == 4 && resumeMonth == null && BoardRecord.ValidReports(f[3]));
                        resumeMonth = Month(f[2]);
                        resumeReports = f[3];
                        break;
                    case "continuity":
                        Require(f.Length == 8 && continuity == null);
                        string strategy = Text(f[2]), checkpoint = Text(f[3]), lessons = Text(f[4]);
                        Require(BoardRecord.ValidPlan(strategy, checkpoint, lessons));
                        Rows actions = new Rows();
                        if (f[7] != "") actions.AddRange(Text(f[7]).Split('\n'));
                        Require(actions.Count <= 6 && !actions.Contains(""));
                        continuity = Json.Obj("actorId", owner, "strategy", strategy, "checkpoint", checkpoint, "lessons", lessons,
                            "revised", f[5] == "" ? "" : Month(f[5]), "lastAttempt", Text(f[6]), "actions", actions);
                        break;
                    case "financial":
                        Require(f.Length == 4 && financial == null);
                        financial = Json.Obj("actorId", owner, "delta", Number(f[2]), "months", UInt(f[3]));
                        break;
                    case "holding":
                        Require(f.Length == 6);
                        holdings.Add(Json.Obj("actorId", owner, "issuer", Text(f[2]), "stake", Positive(f[3]),
                            "price", Number(f[4]), "value", Number(f[5])));
                        break;
                    case "quote":
                        Require(f.Length == 10);
                        quotes.Add(Json.Obj("id", Target(f[1]), "buyer", owner, "issuer", Text(f[3]), "holder", Text(f[4]),
                            "price", Number(f[5]), "maxShares", UInt(f[6]), "totalShares", UInt(f[7]),
                            "fans", Number(f[8]), "owned", Number(f[9])));
                        break;
                    case "tradeNews":
                        Require(f.Length == 3 && tradeNews.Count < 4);
                        tradeNews.Add(Text(f[2]));
                        break;
                    case "equity":
                        Require(f.Length == 17 && (f[3] == "sell" || f[3] == "buy_private" || f[3] == "incoming" || f[3] == "sent"));
                        Map row = Json.Obj("actorId", owner, "id", Target(f[2]), "side", f[3], "issuer", Text(f[4]),
                            "holder", Text(f[5]), "buyerName", Text(f[6]), "price", Positive(f[7]), "maxShares", Target(f[8]),
                            "totalShares", Target(f[9]), "fans", Number(f[10]), "owned", Number(f[11]));
                        if (f[3] == "sell" || f[3] == "buy_private")
                        {
                            Require(f[12] == "0" && f[13] == "0" && f[14] == "0" && f[15] == "0" && f[16] == "");
                            row.Add("ticket", 0L);
                            row.Add("shares", 0L);
                            row.Add("total", 0L);
                            row.Add("maxTotal", 0L);
                            row.Add("deadline", "");
                        }
                        else
                        {
                            row.Add("ticket", Target(f[12]));
                            row.Add("shares", Target(f[13]));
                            row.Add("total", Target(f[14]));
                            row.Add("maxTotal", UInt(f[15]));
                            row.Add("deadline", Month(f[16]));
                        }
                        quotes.Add(row);
                        break;
                    case "market":
                        Require(f.Length == 9);
                        markets.Add(Json.Obj("actorId", owner, "category", Text(f[2]), "recognition", Number(f[3]),
                            "totalUsers", Number(f[4]), "leader", Text(f[5]), "topProduct", Text(f[6]),
                            "topUsers", Number(f[7]), "topPrice", ExecutiveEconomics.DisplayPrice(Number(f[8]))));
                        break;
                    case "release":
                        Require(f.Length == 14);
                        Map release = Json.Obj("actorId", owner, "id", UInt(f[2]), "category", Text(f[3]), "name", Text(f[4]),
                            "users", Number(f[5]), "lifetimeUnits", Number(f[6]), "price", Number(f[7]), "minimum", UInt(f[8]),
                            "maximum", UInt(f[9]), "subscription", Flag(f[10]), "lifetimeProfit", Number(f[13]));
                        if (f[11] != "") release.Add("lastMonthUnits", Number(f[11]));
                        if (f[12] != "") release.Add("priorMonthUnits", Number(f[12]));
                        releases.Add(release);
                        break;
                    case "project":
                        Require(f.Length == 6);
                        Map project = Json.Obj("actorId", owner, "category", Text(f[2]), "name", Text(f[3]), "status", Text(f[4]));
                        if (f[5] != "") project.Add("estimatedMonthlyCost", Number(f[5]));
                        projects.Add(project);
                        break;
                    case "opportunity":
                        Require(f.Length == 5);
                        string predecessor = Text(f[4]);
                        opportunities.Add(Json.Obj("actorId", owner, "id", Target(f[2]), "category", Text(f[3]),
                            "projectType", predecessor == "" ? "new IP" : "sequel", "predecessor", predecessor));
                        break;
                    case "ledger":
                        Require(f.Length == 6);
                        long periods = UInt(f[5]);
                        Require(periods == 1 || periods == 2);
                        ledger.Add(Json.Obj("actorId", owner, "category", Text(f[2]), "latest", Number(f[3]),
                            "prior", Number(f[4]), "periods", periods));
                        break;
                    case "launch":
                        Require(f.Length == 9);
                        long delay = UInt(f[8]);
                        Require(delay <= 3);
                        launches.Add(Json.Obj("actorId", owner, "id", Target(f[2]), "name", Text(f[3]), "due", Month(Text(f[4])),
                            "remainingWork", Number(f[5]), "scheduledMonths", UInt(f[6]), "canRelease", Flag(f[7]), "maxDelay", delay));
                        break;
                    case "campaign":
                        Require(f.Length == 6);
                        campaigns.Add(Json.Obj("actorId", owner, "id", Target(f[2]), "name", Text(f[3]),
                            "awareness", Number(f[4]), "maxBudget", UInt(f[5])));
                        break;
                    case "research":
                        Require(f.Length == 8);
                        research.Add(Json.Obj("actorId", owner, "id", UInt(f[2]), "spec", Text(f[3]), "year", UInt(f[4]),
                            "eta", Month(Text(f[5])), "patent", Flag(f[6]), "monthlyWages", Positive(f[7])));
                        break;
                    case "staff":
                        Require(f.Length == 5 && staff.Count == 0);
                        staff.Add(Json.Obj("actorId", owner, "age", Number(f[2]), "monthlySalary", Number(f[3]), "focus", Number(f[4])));
                        break;
                    case "candidate":
                        Require(f.Length == 7);
                        candidates.Add(Json.Obj("actorId", owner, "id", Target(f[2]), "age", Number(f[3]), "creativity", Number(f[4]),
                            "monthlySalary", Number(f[5]), "hiringCost", Number(f[6])));
                        break;
                    default: throw new CodexFault("Invalid meeting record");
                }
            }

            public Briefing Finish(string month, Rows stores)
            {
                Require(actor != null);
                Map reports = Json.Obj("inspect_stores", stores, "list_investments", quotes,
                    "inspect_portfolio", Json.Obj("releases", releases, "projects", projects),
                    "research_markets", Json.Obj("markets", markets, "opportunities", opportunities),
                    "inspect_operations", Json.Obj("ledger", ledger, "launches", launches, "campaigns", campaigns,
                        "research", research, "staff", staff, "candidates", candidates));
                Rows active = research.Where(row => (long)((Map)row)["id"] == 0).ToList();
                Map offers = Overview(stores, active);
                Map balance = ledger.Cast<Map>().FirstOrDefault(row => (string)row["category"] == "Balance");
                if (financial != null && balance != null && (long)balance["periods"] == 2)
                {
                    double change = (double)balance["latest"] - (double)balance["prior"];
                    financial.Add("lastMonthCashChange", change);
                    double cash = (double)actor["cash"];
                    if (change < 0 && cash > 0) financial.Add("monthsAtLastCashBurn", Math.Round(cash / -change, 1));
                }
                Map opening = Json.Obj("month", month, "actor", actor, "overview", summary, "financial", financial,
                    "continuity", continuity, "projects", projects, "research", active,
                    "holdings", holdings.OrderByDescending(row => (double)((Map)row)["value"]).Take(8).ToList(),
                    "counts", Json.Obj("projects", (long)projects.Count, "releases", (long)releases.Count,
                        "opportunities", (long)opportunities.Count));
                if (tradeNews.Count > 0) opening.Add("tradeNews", tradeNews);
                if (resumeMonth != null)
                {
                    // A pause saves names, not old report contents or target IDs.
                    Rows refreshed = new Rows();
                    if (resumeReports != "")
                        foreach (string name in resumeReports.Split(',')) refreshed.Add(Json.Obj("name", name, "data", reports[name]));
                    opening.Add("resume", Json.Obj("month", resumeMonth, "reports", refreshed));
                }
                return new Briefing { Opening = opening, Reports = reports, Offers = offers };
            }

            // Count before ranking, grouping issuers or taking a prefix. A duplicate
            // outside the overview must never make an ambiguous ID actionable.
            private static IEnumerable<Map> Targets(Rows rows, bool keepZero)
            {
                var groups = rows.Cast<Map>().ToLookup(row => (long)row["id"]);
                foreach (Map row in rows)
                {
                    long id = (long)row["id"];
                    if (id == 0 ? keepZero : groups[id].Count() == 1) yield return row;
                }
            }

            private static double Weight(Map row)
            {
                string category = (string)row["category"];
                if (category == "Sales" || category == "Salaries" || category == "Bills") return Double.PositiveInfinity;
                return Math.Max(Math.Abs((double)row["latest"]), (long)row["periods"] == 2 ? Math.Abs((double)row["prior"]) : 0);
            }

            private Map Overview(Rows stores, Rows active)
            {
                Rows accounts = Show("ledger", ledger.Cast<Map>().OrderByDescending(Weight), 6);
                Rows products = Show("releases", Targets(releases, true).OrderByDescending(r => (double)r["users"]), 3);
                Rows upcoming = Show("launches", Targets(launches, false).OrderBy(r => (long)r["scheduledMonths"]), 3);
                Rows promotions = Show("campaigns", Targets(campaigns, false).OrderByDescending(r => {
                    Map product = products.Cast<Map>().FirstOrDefault(p => (string)p["name"] == (string)r["name"]);
                    return product == null ? 0 : (double)product["users"];
                }), 2);
                // Ongoing work is already in Opening, but an active patent blocks replacement.
                Rows options = new Rows(active);
                options.AddRange(Show("research", Targets(research, false), 2));
                Rows categories = Show("markets", markets.Cast<Map>().OrderByDescending(r => (double)r["totalUsers"]), 3);
                var audience = new Dictionary<string, double>();
                foreach (Map market in markets) audience[(string)market["category"]] = (double)market["totalUsers"];
                Rows development = Show("opportunities", Targets(opportunities, false).OrderByDescending(r => {
                    double users;
                    return audience.TryGetValue((string)r["category"], out users) ? users : 0;
                }), 3);
                Rows platforms = Show("stores", stores.Cast<Map>().OrderByDescending(r =>
                    (string)r["owner"] == (string)actor["name"] ? Double.PositiveInfinity : (double)r["share"]), 3);
                var trades = Targets(quotes, false).ToList();
                var pending = trades.Where(r => r.ContainsKey("deadline") && (string)r["deadline"] != "").OrderBy(r => (string)r["side"] == "incoming" ? 0 : 1).ToList();
                var blocks = trades.Except(pending).GroupBy(r => (string)r["issuer"])
                    .Select(group => group.OrderByDescending(r => (long)r["maxShares"]).First());
                Rows investments = Show("investments", pending.Concat(blocks.OrderByDescending(r => (double)r["fans"])), pending.Count + 2);
                Rows lead = Show("staff", staff.Cast<Map>(), 1);
                Rows successors = Show("candidates", Targets(candidates, false).OrderByDescending(r => (double)r["creativity"]), 1);
                return Json.Obj("inspect_stores", platforms, "list_investments", investments,
                    "inspect_portfolio", Json.Obj("releases", products, "projects", new Rows()),
                    "research_markets", Json.Obj("markets", categories, "opportunities", development),
                    "inspect_operations", Json.Obj("ledger", accounts, "launches", upcoming, "campaigns", promotions,
                        "research", options, "staff", lead, "candidates", successors));
            }

            // Only the presentation is compacted. Validation gets the original rows.
            private Rows Show(string key, IEnumerable<Map> ranked, int limit)
            {
                Rows offered = new Rows(), displayed = new Rows();
                foreach (Map row in ranked.Take(limit))
                {
                    offered.Add(row);
                    Map entry = new Map();
                    foreach (var field in row)
                    {
                        if (field.Key == "actorId" || field.Key == "buyer" || field.Key == "periods" ||
                            (field.Key == "prior" && (long)row["periods"] != 2)) continue;
                        string text = field.Value as string;
                        if (key != "campaigns" && text != null && text.Length > 64)
                            entry[field.Key] = Char.IsHighSurrogate(text[62]) ? text.Substring(0, 62) + "\ufffd…" : text.Substring(0, 63) + "…";
                        else entry[field.Key] = field.Value;
                    }
                    if (key == "investments" && !entry.ContainsKey("side")) entry.Add("side", "buy");
                    displayed.Add(entry);
                }
                if (displayed.Count != 0) summary.Add(key, displayed);
                return offered;
            }
        }
    }
}
