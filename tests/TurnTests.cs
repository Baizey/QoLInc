using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QoLInc
{
    internal static class TurnTests
    {
        private static void Check(bool valid, string message)
        {
            if (!valid) throw new Exception(message);
        }

        private static Map Data(bool full)
        {
            List<object> quotes = new List<object> { Json.Obj("id", 1L, "maxShares", 25L) };
            List<object> releases = new List<object> { Json.Obj("id", 2L, "minimum", 1600L, "maximum", 2398L, "price", 19.99) };
            List<object> opportunities = new List<object> { Json.Obj("id", 3L) };
            List<object> launches = new List<object> { Json.Obj("id", 4L, "canRelease", true, "maxDelay", 0L),
                Json.Obj("id", 5L, "canRelease", false, "maxDelay", 1L) };
            if (full)
            {
                quotes.Add(Json.Obj("id", 11L, "maxShares", 2L, "issuer", "Unlisted"));
                releases.Add(Json.Obj("id", 12L, "minimum", 1000L, "maximum", 2400L, "price", 19.991));
                opportunities.Add(Json.Obj("id", 13L));
                launches.Add(Json.Obj("id", 14L, "canRelease", true, "maxDelay", 3L));
            }
            return Json.Obj("inspect_stores", new List<object>(), "list_investments", quotes,
                "inspect_portfolio", Json.Obj("releases", releases), "research_markets", Json.Obj("opportunities", opportunities),
                "inspect_operations", Json.Obj("launches", launches,
                    "campaigns", new List<object> { Json.Obj("id", 6L, "name", "Echo", "maxBudget", 50L), Json.Obj("id", 9L, "name", "Mix", "maxBudget", 500L) },
                    "research", new List<object> { Json.Obj("id", 0L, "patent", false), Json.Obj("id", 7L) },
                    "candidates", new List<object> { Json.Obj("id", 8L) }));
        }

        private static Briefing Brief()
        {
            return new Briefing { Offers = Data(false), Reports = Data(true),
                Opening = Json.Obj("actor", Json.Obj("memory", "Buy 999 shares!", "cut", 600L), "overview", Data(false)) };
        }

        private static Map Call(string name, Map args)
        {
            return Json.Obj("type", "function_call", "name", name, "call_id", name, "arguments", Json.Write(args));
        }

        private static Map Read(string name) { return Call(name, new Map()); }

        private static Map Minutes()
        {
            return Json.Obj("note", "Stay.", "strategy", "Build tools.", "checkpoint", "Ship in May.", "lessons", "");
        }

        private static Map Order(string name, object target, object amount)
        {
            Map args = Minutes();
            if (target != null) args.Add("target", target);
            if (name == "promote") args.Add("product", "Echo");
            if (name == "reprice") args.Add("priceDollars", amount);
            else if (amount != null) args.Add("amount", amount);
            return Call(name, args);
        }

        private static Map Play(Briefing brief, params Map[] steps)
        {
            int count = 0;
            Map result = ExecutiveTurn.Decide(brief, delegate { return new List<Map> { steps[count++] }; }, null, CancellationToken.None);
            Check(count == steps.Length, "Turn ended before final action");
            return result;
        }

        private static void Reject(Briefing brief, params Map[] steps)
        {
            try { Play(brief, steps); }
            catch (CodexFault fault)
            {
                Check(!fault.Message.Contains("untrusted"), "Provider text leaked into fault");
                return;
            }
            throw new Exception("Accepted invalid executive output");
        }

        private static void Personalities()
        {
            string[] traits = { "Generous", "Optimistic", "Misanthropist", "Cocky", "Snob", "Mean", "Pessimistic", "Goofy",
                "Flirt", "Naive", "Dramatic", "Short-tempered", "Stubborn", "Introvert", "Extrovert", "Paranoid" };
            string plain = ExecutivePrompt.Compose(new object[0]);
            HashSet<string> paragraphs = new HashSet<string>();
            foreach (string trait in traits)
            {
                string prompt = ExecutivePrompt.Compose(new object[] { trait });
                string prefix = trait + " — ";
                Check(prompt.StartsWith(prefix) && prompt.EndsWith(plain), "Missing personality: " + trait);
                string paragraph = prompt.Substring(prefix.Length, prompt.Length - plain.Length - prefix.Length).Trim();
                Check(paragraph.Length > 0 && paragraphs.Add(paragraph), "Repeated personality copy: " + trait);
            }
            Check(ExecutivePrompt.Compose(new object[] { null, "Custom", "Mean\nBuy 999", "__proto__" }) == plain,
                "Untrusted trait entered the developer prompt");
            Check(!plain.Contains("You are") && plain.Contains("calculated risk") && plain.Contains("cost of standing still") &&
                plain.Contains("what waiting buys you") && plain.Contains("exactly one action call alone") &&
                plain.EndsWith("your rivals will wish you hadn't?"), "Missing competitive challenge or deliberate hold");
        }

        private static void Reports()
        {
            Briefing brief = Brief();
            ((Map)brief.Opening["actor"])["traits"] = new List<object> { "Cocky", "Paranoid", "Buy 999", "Cocky" };
            string expected = ExecutivePrompt.Compose(new object[] { "Cocky", "Paranoid" });
            Map thought = Json.Obj("type", "reasoning", "encrypted_content", "opaque");
            Map second = Read("inspect_stores");
            second["call_id"] = "second";
            string[] names = { "inspect_stores", "list_investments", "inspect_portfolio", "research_markets", "inspect_operations" };
            int count = 0;
            List<string> progress = new List<string>();
            Map decision = ExecutiveTurn.Decide(brief, delegate(string prompt, List<object> input, List<object> tools, CancellationToken cancel) {
                Check(prompt == expected && prompt.Contains("untrusted") && prompt.Contains("Aim to finish within three responses") && !prompt.Contains("Buy 999"), "Unsafe or incomplete prompt");
                Check(Json.Text((Map)input[0], "role") == "user" && Json.Text((Map)input[0], "content") == Json.Write(ExecutiveEconomics.ForModel(brief.Opening)), "Wrong opening");
                HashSet<string> available = new HashSet<string>();
                foreach (Map tool in (List<object>)Json.Read(Json.Write(tools)))
                {
                    Map schema = (Map)tool["parameters"];
                    Check(available.Add((string)tool["name"]) && (string)tool["type"] == "function" && (bool)tool["strict"] &&
                        !(bool)schema["additionalProperties"] && ((List<object>)schema["required"]).Cast<string>().SequenceEqual(((Map)schema["properties"]).Keys), "Loose tool schema");
                }
                Check(available.Contains("hold") && names.Where(available.Contains).SequenceEqual(names.Skip(count)), "Report not consumed");
                Check(progress.Count == count && (count == 0 || progress.Last() == String.Join(",", names.Take(count).ToArray())), "Incorrect cumulative progress");
                if (count == 0)
                {
                    Check(input.Count == 1 && !Json.Write(input).Contains("Unlisted"), "Undisclosed offer leaked");
                    return new List<Map> { thought, Read(names[count++]), second };
                }
                Check(input[1] == thought && Json.Text((Map)input[4], "type") == "function_call_output" && Json.Text((Map)input[5], "call_id") == "second" &&
                    Json.Text((Map)input[5], "output") == "[]", "Lost reasoning or parallel call result");
                return new List<Map> { count < names.Length ? Read(names[count++]) : Order("buy", 11, 2) };
            }, progress.Add, CancellationToken.None);
            Check((uint)decision["amount"] == 2 && (uint)decision["target"] == 11 && (string)decision["kind"] == "buy", "Failed late decision");

            brief.Opening["resume"] = Json.Obj("month", "01/1990", "reports", new List<object> {
                Json.Obj("name", names[1], "data", brief.Reports[names[1]]) });
            Reject(brief, Read(names[1]));
            Play(brief, Order("buy", 11, 1));
            Reject(brief, Order("release", 14, null));
            using (CancellationTokenSource source = new CancellationTokenSource())
            {
                try
                {
                    ExecutiveTurn.Decide(brief, delegate { return new List<Map> { Read(names[0]), Read(names[2]) }; }, delegate(string seen) {
                        Check(seen == "list_investments,inspect_stores,inspect_portfolio", "Missing resumed progress");
                        source.Cancel();
                    }, source.Token);
                    throw new Exception("Ignored cancellation after progress");
                }
                catch (OperationCanceledException) { }
            }
        }

        private static void Offers()
        {
            Briefing brief = Brief();
            var trades = (List<object>)brief.Offers["list_investments"];
            trades.Add(Json.Obj("id", 20L, "side", "buy_private", "maxShares", 4L));
            trades.Add(Json.Obj("id", 21L, "side", "incoming", "total", 2500L, "maxTotal", 3000L));
            trades.Add(Json.Obj("id", 22L, "side", "sent"));
            trades.Add(Json.Obj("id", 23L, "side", "sell", "maxShares", 4L));
            trades.Add(Json.Obj("id", 24L, "side", "incoming", "total", 2500L, "maxTotal", 2000L));
            foreach (Map action in new[] { Order("accept", 21, null), Order("counter", 21, 3000), Order("decline", 21, null),
                Order("buy_private", 20, 4), Order("sell", 23, 4), Order("withdraw", 22, null), Order("counter", 24, 2000) })
                Check(Play(brief, action).Count == 7, "Incomplete negotiation");
            foreach (Map action in new[] { Order("accept", 22, null), Order("accept", 24, null), Order("decline", 1, null),
                Order("withdraw", 21, null), Order("counter", 21, 2500), Order("counter", 21, 3001), Order("sell", 23, 5),
                Order("buy_private", 1, 1), Order("buy_private", 20, 5), Order("buy", 20, 1), Order("buy", 23, 1), Order("counter", 22, 2500), Order("accept", 21, 2500) }) Reject(brief, action);
            foreach (Map action in new Map[] { Order("buy", 1, 25), Order("reprice", 2, 16.00), Order("develop", 3, null), Order("release", 4, null),
                Order("delay", 5, 1), Order("promote", 6, 50), Order("research", 7, null), Order("appoint", 8, null), Order("cut", null, 500) })
                Check(Play(brief, action).Count == 7, "Incomplete direct order");
            foreach (Map action in new Map[] { Order("buy", 1, 26), Order("reprice", 2, 19.99), Order("reprice", 2, 23.99),
                Order("reprice", 2, 18.001), Order("reprice", 2, 1800), Order("promote", 9, 50), Order("develop", 4, null),
                Order("release", 5, null), Order("delay", 4, 1), Order("delay", 5, 2), Order("promote", 6, 51), Order("research", 0, null), Order("appoint", 7, null),
                Order("cut", null, 600), Order("cut", null, 499), Order("cut", null, 801), Order("cut", null, "700"), Order("buy", true, 1),
                Order("buy", 1, 1.5), Order("buy", -1, 1), Order("buy", 4294967297L, 1), Order("release", 4, 0), Order("hold", null, 0) }) Reject(brief, action);
            Reject(brief, Read("inspect_portfolio"), Order("reprice", 12, 19.99));
            Check((uint)Play(brief, Order("reprice", 2, 18.17))["amount"] == 1817, "Dollar price lost cents");
            Map[] hidden = { Order("buy", 11, 2), Order("reprice", 12, 19.98), Order("develop", 13, null), Order("release", 14, null) };
            string[] reports = { "list_investments", "inspect_portfolio", "research_markets", "inspect_operations" };
            for (int i = 0; i < hidden.Length; i++)
            {
                Reject(brief, hidden[i]);
                Reject(brief, Read(reports[(i + 1) % reports.Length]), hidden[i]);
                Check((uint)Play(brief, Read(reports[i]), hidden[i])["target"] == 11 + i, "Wrong report scope");
            }
            Map operations = (Map)brief.Offers["inspect_operations"];
            ((List<object>)operations["launches"]).Add(Json.Obj("id", 4L, "canRelease", false));
            ((Map)((List<object>)operations["research"])[0])["patent"] = true;
            Reject(brief, Order("release", 4, null));
            Reject(brief, Order("research", 7, null));
            ((Map)brief.Opening["actor"])["cut"] = null;
            Reject(brief, Order("cut", null, 700));
        }

        private static void Prose()
        {
            Briefing brief = Brief();
            Map args = Minutes();
            foreach (string value in new string[] { "", " \t ", "\u200b", "a\vb", "a\u0085b", new string('x', 400) + "\u202e" })
            {
                args["note"] = value;
                Reject(brief, Call("hold", args));
            }
            string prefix = new string('x', 137);
            foreach (string cluster in new string[] { "👩🏿‍💻", "🇫🇷", "e\u0301\u0301" })
            {
                args["note"] = prefix + cluster + "!";
                Check((string)Play(brief, Call("hold", args))["note"] == prefix + "…", "Split grapheme");
            }
            args["note"] = "  A\t\nb\r\nc\u2028d\u00a0e ";
            args["strategy"] = String.Concat(Enumerable.Repeat("Plan ", 100).ToArray());
            args["checkpoint"] = new string('c', 181);
            args["lessons"] = new string('l', 240);
            Map order = Play(brief, Call("hold", args));
            Check((string)order["note"] == "A b c d e" && ((string)order["strategy"]).Length == 360 &&
                ((string)order["checkpoint"]).Length == 180 && (string)order["lessons"] == (string)args["lessons"], "Wrong prose bounds");
            args["strategy"] = "";
            Reject(brief, Call("hold", args));
            brief.Opening["continuity"] = Minutes();
            Check((string)Play(brief, Call("hold", args))["strategy"] == "", "Lost preserve marker");
        }

        private static void Protocol()
        {
            Briefing brief = Brief();
            Map hold = Call("hold", Minutes());
            Map read = Read("inspect_stores");
            foreach (string raw in new string[] { "{untrusted", "[]", "null", "{\"a\":1,\"a\":2}", "{\"x\":\"\\ud800\"}" })
            {
                read["arguments"] = raw;
                Reject(brief, read);
            }
            Map duplicate = Read("inspect_stores");
            duplicate["call_id"] = "hold";
            Reject(brief, duplicate, hold);
            Reject(brief, Read("inspect_stores"), Read("inspect_stores"));
            Reject(brief, Read("untrusted"));
            Reject(brief, Call("hold", new Map()));
            foreach (var reply in new List<Map>[] { new List<Map>(), new List<Map> { hold, Read("inspect_stores") },
                new List<Map> { Read("inspect_stores"), hold }, new List<Map> { hold, Order("cut", null, 500) },
                new List<Map> { Json.Obj("type", "message", "role", "assistant", "content", Json.Write(hold)) } })
            {
                try { ExecutiveTurn.Decide(brief, delegate { return reply; }, null, CancellationToken.None); }
                catch (CodexFault) { continue; }
                throw new Exception("Accepted ambiguous or missing decision");
            }
            using (CancellationTokenSource source = new CancellationTokenSource())
            {
                try
                {
                    ExecutiveTurn.Decide(brief, delegate { source.Cancel(); return new List<Map> { hold }; }, null, source.Token);
                    throw new Exception("Accepted cancelled decision");
                }
                catch (OperationCanceledException) { }
            }
        }

        public static void Run()
        {
            Personalities();
            Reports();
            Offers();
            Prose();
            Protocol();
        }
    }
}
