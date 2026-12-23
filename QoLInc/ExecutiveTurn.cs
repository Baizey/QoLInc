using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QoLInc
{
    internal static class ExecutiveTurn
    {
        private static object Get(Map map, string key)
        {
            object value;
            return map != null && map.TryGetValue(key, out value) ? value : null;
        }

        private static List<object> Rows(Map map, string key)
        {
            return Get(map, key) as List<object> ?? new List<object>();
        }

        // Never coerce a JSON string, null or boolean to a number.
        private static double Number(Map map, string key)
        {
            object value = Get(map, key);
            return value is long || value is double || value is uint || value is int ? Convert.ToDouble(value) : Double.NaN;
        }

        private static bool Whole(double value, double minimum, double maximum)
        {
            return value >= minimum && value <= maximum && value == Math.Truncate(value);
        }

        private static string Fit(string raw, int minimum, int limit)
        {
            if (raw == "" && minimum == 0) return "";
            if (String.IsNullOrEmpty(raw)) throw new CodexFault("Missing board text");
            // Validate even the discarded suffix. Only fold ordinary spacing and line breaks.
            StringBuilder line = new StringBuilder(limit + 2);
            bool space = false, visible = false;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (Char.IsSeparator(c) || c == '\t' || c == '\r' || c == '\n' || c == '\ufeff')
                {
                    space = line.Length > 0;
                    continue;
                }
                UnicodeCategory category = Char.GetUnicodeCategory(raw, i);
                if (category == UnicodeCategory.Surrogate || category == UnicodeCategory.Control || c == '\u061c' ||
                    c == '\u200e' || c == '\u200f' || (c >= '\u202a' && c <= '\u202e') || (c >= '\u2066' && c <= '\u2069'))
                    throw new CodexFault("Invalid board text");
                if (category != UnicodeCategory.Format) visible = true;
                int size = Char.IsSurrogatePair(raw, i) ? 2 : 1;
                if (line.Length <= limit)
                {
                    if (space) line.Append(' ');
                    line.Append(raw, i, size);
                }
                space = false;
                i += size - 1;
            }
            if (!visible) throw new CodexFault("Invalid board text");
            string text = line.ToString();
            if (text.Length <= limit) return text;
            int boundary = text.LastIndexOf(' ', limit - 1);
            if (boundary < 0) boundary = limit - 1;
            int end = 0;
            // Older Mono groups combining marks but not all joined emoji, modifiers or flags.
            foreach (int i in StringInfo.ParseCombiningCharacters(text))
            {
                if (i > boundary) break;
                int code = Char.ConvertToUtf32(text, i);
                if (i > 0 && (text[i - 1] == '\u200d' || code == 0x200d || (code >= 0x1f3fb && code <= 0x1f3ff) ||
                    (code >= 0xe0020 && code <= 0xe007f))) continue;
                if (i >= 2 && code >= 0x1f1e6 && code <= 0x1f1ff && text[i - 2] == '\ud83c' &&
                    text[i - 1] >= '\udde6' && text[i - 1] <= '\uddff' && i - end == 2) continue;
                end = i;
            }
            return text.Substring(0, end) + "…";
        }

        private static Map Line(string description, int limit, bool required)
        {
            return Json.Obj("type", "string", "minLength", required ? 1 : 0, "maxLength", limit,
                "description", description + " One trimmed line, at most " + limit + " UTF-16 code units." +
                    (required ? "" : " Use \"\" to preserve."));
        }

        private static Map Integer(string description, double minimum, double maximum)
        {
            return Json.Obj("type", "integer", "description", description, "minimum", minimum, "maximum", maximum);
        }

        // One menu per response: only a previously consumed report replaces its overview offers.
        private sealed class Menu
        {
            public readonly List<object> Tools = new List<object>();
            private readonly Dictionary<string, Map> fields = new Dictionary<string, Map>();
            private readonly Dictionary<string, Dictionary<uint, Map>> targets = new Dictionary<string, Dictionary<uint, Map>>();
            private readonly Map minutes;
            private readonly double cut;

            public Menu(Briefing brief, List<string> seen)
            {
                Map continuity = Get(brief.Opening, "continuity") as Map;
                bool first = String.IsNullOrEmpty(Get(continuity, "strategy") as string) || String.IsNullOrEmpty(Get(continuity, "checkpoint") as string);
                minutes = Json.Obj("note", Line("Public board minute with next meeting's intent.", 140, true),
                    "strategy", Line("Long-term ambition and concrete approach.", 360, first),
                    "checkpoint", Line("Next testable milestone and date or trigger.", 180, first),
                    "lessons", Line("Durable observations, including rival relationships.", 240, false));
                Map available = new Map(brief.Offers);
                foreach (string name in seen) available[name] = brief.Reports[name];
                if (!seen.Contains("inspect_stores"))
                    Add("inspect_stores", "Read all open stores, their market shares (0–1) and cuts in basis points.", null);
                if (!seen.Contains("list_investments"))
                    Add("list_investments", "Read all share listings and offers. No side = buy. Price is current dollars/share, total is for the entire block, owned is your stake (0–1).", null);
                foreach (string report in new string[] { "inspect_portfolio", "research_markets", "inspect_operations" })
                {
                    Map data = Get(brief.Reports, report) as Map;
                    if (seen.Contains(report) || data == null || !data.Values.OfType<List<object>>().Any(rows => rows.Count != 0)) continue;
                    if (report == "inspect_portfolio") Add(report,
                        "Read releases (price, minPrice, maxPrice in dollars; id 0 is read-only) and projects (queued or expected MM/YYYY).", null);
                    else if (report == "research_markets") Add(report,
                        "Read total active users by category, your recognition, the most-used product and its price in dollars, plus development opportunities. Check projectType and predecessor.", null);
                    else Add(report, "Inspect launches (scheduledMonths = calendar months until launch), campaigns, R&D (id 0 ongoing; monthlyWages estimated), " +
                        "current lead (staff.focus = remaining capacity) and successors. Unlock release, delay, promote, research or appoint where offered. " +
                        "Ledger: signed dollars for the most recent closed month (latest) and preceding month (prior only if periods=2). " +
                        "Balance is closing cash, not a flow. Cashflow isn't profit. Only Sales are sales. Deals mix publisher funding and IP. " +
                        "Separate Intercompany, Loan, Stocks and Dividends from operations. Salaries include development and research; Bills include taxes.", null);
                }
                Add("hold", "Wait this month. State what waiting gains and a specific trigger to act.", new Map());
                List<object> trades = Rows(available, "list_investments");
                Map quantity = Integer("Share count, up to maxShares.", 1, UInt32.MaxValue);
                Offer("buy_private", "Buy from private investors immediately at market, up to the quoted price. No negotiation.", trades, null, quantity);
                Offer("buy", "Offer to buy from holder at the quoted price, rounded to whole dollars in total. Needs acceptance.", trades, null, quantity);
                Offer("sell", "Offer your shares to buyerName at the quoted price, rounded to whole dollars in total. Needs acceptance.", trades, null, quantity);
                Offer("accept", "Accept incoming terms. Immediately transfer shares from holder to buyerName for total dollars.", trades, null, null);
                Offer("decline", "Reject an incoming offer.", trades, null, null);
                Offer("withdraw", "Cancel your outstanding offer.", trades, null, null);
                Offer("counter", "Replace an incoming offer with a different total. Same buyer, seller and share count. Needs acceptance.", trades, null,
                    Integer("New total in whole dollars for ALL shares, up to maxTotal.", 1, UInt32.MaxValue));
                Offer("develop", "Queue exactly the offered projectType (new IP or sequel). Premarketing can cost up to 10% of cash immediately; production has ongoing costs once capacity opens.",
                    Rows(Get(available, "research_markets") as Map, "opportunities"), "Opportunity id from overview.opportunities or research_markets.", null);
                Offer("reprice", "Change a release price in dollars. Use hold to keep its displayed price.", Rows(Get(available, "inspect_portfolio") as Map, "releases"),
                    "Positive release id from overview.releases or inspect_portfolio.", Json.Obj("type", "number", "description", "New dollar price with at most two decimals, within minPrice and maxPrice.", "minimum", 1, "maximum", 1500000));
                Map operations = Get(available, "inspect_operations") as Map;
                Offer("release", "Request release of a launch on the next simulation tick. Incomplete work incurs a penalty.", Rows(operations, "launches"), null, null);
                Offer("delay", "Postpone a launch. Remaining work and ongoing costs are preserved.", Rows(operations, "launches"), null,
                    Integer("Months to add, up to this launch's maxDelay.", 1, 3));
                Offer("promote", "Fund a campaign. Match the campaign id and exact product name, not a release id.", Rows(operations, "campaigns"), null,
                    Integer("Whole dollars to spend, up to this campaign's maxBudget.", 1, UInt32.MaxValue));
                List<object> research = Rows(operations, "research");
                if (!research.Cast<Map>().Any(row => Number(row, "id") == 0 && Equals(Get(row, "patent"), true)))
                    Offer("research", "Start native R&D with ongoing costs, not a free grant. Replaces any ongoing research shown, losing its progress. Patent work cannot be replaced.", research, null, null);
                Offer("appoint", "Replace yourself as executive with an eligible unemployed designer from candidates. Pays hiringCost. Your successor takes over next meeting with an independent plan.",
                    Rows(operations, "candidates"), null, null);
                cut = Number(Get(brief.Opening, "actor") as Map, "cut");
                double lower = Math.Max(500, cut - 200), upper = Math.Min(3000, cut + 200);
                if (lower <= upper && cut == Math.Truncate(cut))
                    Add("cut", "Change your store fee by at most 200 basis points. Use hold to keep it unchanged.",
                        Json.Obj("amount", Integer("New fee in basis points.", lower, upper)));
            }

            private void Add(string name, string description, Map properties)
            {
                if (properties == null) properties = new Map(); // Report tools take no arguments.
                else foreach (var field in minutes) properties.Add(field.Key, field.Value);
                fields.Add(name, properties);
                Tools.Add(Json.Obj("type", "function", "name", name, "description", description, "strict", true,
                    "parameters", Json.Obj("type", "object", "properties", properties, "required", properties.Keys.ToArray(), "additionalProperties", false)));
            }

            private void Offer(string name, string description, List<object> rows, string source, Map amount)
            {
                // Count duplicates before checking eligibility, even if only one row could be acted on.
                Dictionary<uint, Map> choices = new Dictionary<uint, Map>();
                foreach (var group in rows.Cast<Map>().GroupBy(row => Number(row, "id")))
                {
                    if (!Whole(group.Key, 1, UInt32.MaxValue) || group.Count() != 1) continue;
                    Map row = group.First();
                    if (ShareTarget.Handles(name))
                    {
                        string side = Get(row, "side") as string ?? "buy";
                        if (side == "incoming")
                        {
                            if (name != "accept" && name != "decline" && name != "counter") continue;
                            if (name == "accept" && Number(row, "total") > Number(row, "maxTotal")) continue;
                            if (name == "counter" && Number(row, "maxTotal") <= (Number(row, "total") == 1 ? 1 : 0)) continue;
                        }
                        else if ((side == "sent" ? "withdraw" : side) != name) continue;
                    }
                    if (name == "release" && !Equals(Get(row, "canRelease"), true)) continue;
                    if (name == "delay" && !Whole(Number(row, "maxDelay"), 1, 3)) continue;
                    if (name == "promote" && !Whole(Number(row, "maxBudget"), 1, UInt32.MaxValue)) continue;
                    choices.Add((uint)group.Key, row);
                }
                if (choices.Count == 0) return;
                targets.Add(name, choices);
                Map target = source == null ? Json.Obj("type", "integer", "enum", choices.Keys.ToArray()) : Integer(source, 1, UInt32.MaxValue);
                if (ShareTarget.Handles(name)) target["description"] = "Investment row id, never ticket number.";
                Map properties = Json.Obj("target", target);
                if (amount != null) properties.Add(name == "reprice" ? "priceDollars" : "amount", amount);
                if (name == "promote") properties.Add("product", Json.Obj("type", "string", "description", "Copy the campaign name exactly."));
                Add(name, description, properties);
            }

            public Map Check(string name, string arguments)
            {
                Map schema;
                if (name == null || !fields.TryGetValue(name, out schema)) throw new CodexFault("Unavailable executive tool");
                if (arguments == null) throw new CodexFault("Missing tool arguments");
                Map args;
                try { args = Json.Read(arguments) as Map; }
                catch (FormatException) { throw new CodexFault("Invalid JSON in tool arguments"); }
                catch (EncoderFallbackException) { throw new CodexFault("Invalid text in tool arguments"); }
                if (args == null || args.Count != schema.Count) throw new CodexFault("Invalid tool arguments");
                if (schema.Count == 0) return null;
                Map order = Json.Obj("kind", name, "target", 0u, "amount", 0u);
                foreach (var field in schema)
                {
                    if (field.Key == "product") continue; // Verified against the chosen campaign below.
                    Map spec = (Map)field.Value;
                    if (Json.Text(spec, "type") == "string")
                        order[field.Key] = Fit(Json.Text(args, field.Key), (int)spec["minLength"], (int)spec["maxLength"]);
                    else
                    {
                        double n = Number(args, field.Key);
                        if (field.Key == "priceDollars")
                        {
                            double cents = Math.Round(n * 100);
                            if (!Whole(cents, 100, 150000000) || n != cents / 100) throw new CodexFault("Invalid release price");
                            order["amount"] = (uint)cents;
                            continue;
                        }
                        if (field.Key == "target")
                        {
                            if (!Whole(n, 1, UInt32.MaxValue)) throw new CodexFault("Invalid action target");
                        }
                        else if (!Whole(n, Number(spec, "minimum"), Number(spec, "maximum"))) throw new CodexFault("Invalid action amount");
                        order[field.Key] = (uint)n;
                    }
                }
                uint amount = (uint)order["amount"];
                if (name == "cut" && amount == cut) throw new CodexFault("Unchanged store fee");
                Dictionary<uint, Map> choices;
                if (!targets.TryGetValue(name, out choices)) return order;
                Map row;
                if (!choices.TryGetValue((uint)order["target"], out row)) throw new CodexFault("Invalid action target");
                if ((name == "counter" && (amount == Number(row, "total") || !Whole(Number(row, "maxTotal"), amount, UInt32.MaxValue))) ||
                    ((name == "buy" || name == "buy_private" || name == "sell") && !Whole(Number(row, "maxShares"), amount, UInt32.MaxValue)) ||
                    (name == "delay" && amount > Number(row, "maxDelay")) || (name == "promote" && amount > Number(row, "maxBudget")))
                    throw new CodexFault("Action exceeds offer");
                if (name == "promote" && (!(Get(args, "product") is string) || !Equals(Get(args, "product"), Get(row, "name"))))
                    throw new CodexFault("Campaign product mismatch");
                if (name == "reprice")
                {
                    if (!Whole(Number(row, "minimum"), 0, amount) || !Whole(Number(row, "maximum"), amount, UInt32.MaxValue))
                        throw new CodexFault("Price outside release range");
                    if (!ExecutiveEconomics.ChangesPrice(Number(row, "price"), amount)) throw new CodexFault("Unchanged release price");
                }
                return order;
            }
        }

        public static Map Decide(Briefing brief, CompleteTurn complete, Action<string> progress, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            List<string> seen = new List<string>();
            foreach (object report in Rows(Get(brief.Opening, "resume") as Map, "reports"))
            {
                string name = Json.Text(report as Map, "name");
                if (name == null || !brief.Reports.ContainsKey(name)) throw new CodexFault("Invalid resumed report");
                if (!seen.Contains(name)) seen.Add(name);
            }
            string instructions = ExecutivePrompt.Compose(Rows((Map)brief.Opening["actor"], "traits"));
            HashSet<string> ids = new HashSet<string>();
            List<object> input = new List<object> { Json.Obj("role", "user", "content", Json.Write(ExecutiveEconomics.ForModel(brief.Opening))) };
            // No call budget: each non-decision must consume at least one new report.
            while (true)
            {
                cancel.ThrowIfCancellationRequested();
                Menu menu = new Menu(brief, seen);
                List<Map> output = complete(instructions, input, menu.Tools, cancel);
                cancel.ThrowIfCancellationRequested();
                if (output == null) throw new CodexFault("Invalid executive response");
                List<Map> calls = new List<Map>();
                Map order = null;
                foreach (Map item in output)
                {
                    cancel.ThrowIfCancellationRequested();
                    string type = Get(item, "type") as string;
                    if (Get(item, "status") != null && Json.Text(item, "status") != "completed") throw new CodexFault("Incomplete executive response");
                    if (type == "reasoning" || (type == "message" && Json.Text(item, "role") == "assistant")) continue;
                    if (type != "function_call" || item.ContainsKey("argumentsError"))
                        throw new CodexFault("Invalid executive response");
                    string id = Json.Text(item, "call_id");
                    if (String.IsNullOrEmpty(id) || id.Trim() == "" || !ids.Add(id)) throw new CodexFault("Invalid tool call id");
                    Map result = menu.Check(Json.Text(item, "name"), Json.Text(item, "arguments"));
                    calls.Add(item);
                    if (result != null) order = result;
                    if (order != null && calls.Count != 1) throw new CodexFault("Executive must call one action alone");
                }
                if (calls.Count == 0) throw new CodexFault("Executive made no tool call");
                cancel.ThrowIfCancellationRequested();
                if (order != null) return order;
                // Preserve reasoning and every call, then answer even parallel duplicates by call_id.
                input = new List<object>(input);
                input.AddRange(output);
                Dictionary<string, string> reports = new Dictionary<string, string>();
                foreach (Map call in calls)
                {
                    cancel.ThrowIfCancellationRequested();
                    string name = Json.Text(call, "name");
                    if (!reports.ContainsKey(name))
                    {
                        seen.Add(name);
                        reports.Add(name, Json.Write(ExecutiveEconomics.ForModel(brief.Reports[name])));
                    }
                    input.Add(Json.Obj("type", "function_call_output", "call_id", call["call_id"], "output", reports[name]));
                }
                if (progress != null) progress(String.Join(",", seen.ToArray()));
            }
        }
    }
}
