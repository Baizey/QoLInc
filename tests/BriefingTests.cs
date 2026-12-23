using System;
using System.Text;
using Map = System.Collections.Generic.Dictionary<string, object>;
using Rows = System.Collections.Generic.List<object>;

namespace QoLInc
{
    static class BriefingTests
    {
        private const string Month = "month\t03/1990\n";
        private const string Actor = "actor\t8\tVGVybg==\t\t\t0.6\t0.9\t50000\t800\t-1\t\n";

        private static string Text(string value) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(value)); }
        private static Map Row(Map obj, string key, int index) { return (Map)((Rows)obj[key])[index]; }
        private static void Check(bool valid, string message) { if (!valid) throw new Exception(message); }

        private static void ScopeAndResume()
        {
            string name = "Écho\tPro\nactor\t99";
            string pause = "resume\t8\t02/1990\tinspect_portfolio,list_investments\n";
            string project = "project\t8\t\t" + Text(name) + "\t" + Text("queued") + "\t\n";
            string rival = Text("RivalOnly");
            string snapshot = Month + Actor + pause + project +
                "actor\t9\t" + rival + "\t\t\t0\t1\t10\t40\t1500\t\n" +
                "continuity\t9\t" + rival + "\t\t\t\t\t\n" +
                "project\t9\t\t" + rival + "\t\t12345\nquote\t8\t9\t" + rival + "\t\t30\t9\t100\t1\t0\n" +
                "continuity\t8\t" + Text("Grow") + "\t\t\t01/1990\t" + Text("Rejected") + "\t" + Text("New\nOld") + "\n" +
                "financial\t8\t-1.25E+2\t2\nquote\t7\t8\t\t\t25\t5\t100\t1\t0\n";
            var all = Briefing.Build(snapshot);
            Briefing own = all[8];
            Check(all.Count == 2 && ((Map)own.Opening["actor"])["cut"] == null && (long)((Map)all[9].Opening["actor"])["cut"] == 1500,
                "Wrong roster or store cut");
            Check(!Json.Write(own.Opening).Contains("RivalOnly") && !Json.Write(own.Reports).Contains("RivalOnly") &&
                !Json.Write(own.Offers).Contains("RivalOnly") && !all[9].Opening.ContainsKey("resume"), "Cross-actor disclosure");
            Map continuity = (Map)own.Opening["continuity"], resume = (Map)own.Opening["resume"];
            Check((string)continuity["lastAttempt"] == "Rejected" && (string)((Rows)continuity["actions"])[1] == "Old" &&
                (double)((Map)own.Opening["financial"])["delta"] == -125, "Lost board history");
            Check((string)resume["month"] == "02/1990" && (string)own.Opening["month"] == "03/1990" &&
                Row(resume, "reports", 0)["data"] == own.Reports["inspect_portfolio"] &&
                Row(resume, "reports", 1)["data"] == own.Reports["list_investments"] &&
                (string)Row(own.Opening, "projects", 0)["name"] == name, "Resume did not use this meeting's complete reports");
            Briefing later = Briefing.Build("month\t04/1990\n" + Actor + pause)[8];
            Check(((Rows)Row((Map)later.Opening["resume"], "reports", 1)["data"]).Count == 0 &&
                ((Map)later.Opening["overview"]).Count == 0 && later.Opening["continuity"] == null, "Stale resumed evidence");
        }

        private static void Ambiguity()
        {
            StringBuilder rows = new StringBuilder(Month + Actor + Actor.Replace("\t8\t", "\t9\t"));
            foreach (int id in new int[] { 1, 2, 3, 4, 5, 1 })
            {
                string target = "\t8\t" + id + "\t";
                rows.Append("release" + target + "\t\t1\t1\t1\t1\t2\t0\t\t\t0\n");
                rows.Append("opportunity" + target + "\t\nlaunch" + target + "\t" + Text("04/1990") + "\t1\t1\t1\t3\n");
                rows.Append("campaign" + target + "\t0\t1\nresearch" + target + "\t1990\t" + Text("06/1990") + "\t0\t10\n");
                rows.Append("candidate" + target + "30\t0.5\t100\t200\nquote\t" + id + "\t8\t" + Text("Issuer" + id) + "\t\t25\t1\t100\t1\t0\n");
            }
            rows.Append("release\t9\t2\t\t\t50\t1\t1\t1\t2\t0\t\t\t0\nquote\t2\t9\t\t\t25\t5\t100\t1\t0\n");
            Briefing b = Briefing.Build(rows.ToString())[8];
            Map ops = (Map)b.Offers["inspect_operations"];
            foreach (Rows section in new Rows[] { (Rows)b.Offers["list_investments"], (Rows)((Map)b.Offers["inspect_portfolio"])["releases"],
                (Rows)((Map)b.Offers["research_markets"])["opportunities"], (Rows)ops["launches"], (Rows)ops["campaigns"],
                (Rows)ops["research"], (Rows)ops["candidates"] })
                Check((long)((Map)section[0])["id"] == 2, "Count all duplicates within actor and section before limiting");
            Check(((Rows)b.Reports["list_investments"]).Count == 6 && (long)((Map)b.Opening["counts"])["releases"] == 6,
                "Full reports must preserve ambiguous rows");
        }

        private static void Summary()
        {
            string name = new string('A', 62) + "🎵 long";
            string snapshot = Month + Actor + "release\t8\t0\t\t" + Text(name) + "\t900\t1000\t19.99\t0\t0\t1\t0\t\t-425\n" +
                "store\t\t\t0.9\t1200\nstore\tVGVybg==\t\t0.1\t2000\n" +
                "quote\t7\t8\t\t\t25\t1\t100\t8\t0\nquote\t8\t8\t\t\t25\t5\t100\t8\t0\n" +
                "ledger\t8\t" + Text("Loans") + "\t-700\t0\t2\nledger\t8\t" + Text("Sales") + "\t0\t0\t1\n" +
                "research\t8\t0\t\t1989\t" + Text("04/1990") + "\t1\t100\n";
            for (int i = 1; i <= 10; i++)
            {
                string category = Text("Category " + i);
                snapshot += "holding\t8\t\t0.1\t25\t" + i + "\nresearch\t8\t" + i + "\t\t1990\t" + Text("06/1990") + "\t0\t10\n" +
                    "market\t8\t" + category + "\t0\t" + i + "\t\t\t0\t0\nopportunity\t8\t" + i + "\t" + category + "\t\n" +
                    "launch\t8\t" + i + "\t\t" + Text("04/1990") + "\t1\t" + (11 - i) + "\t1\t3\n" +
                    "campaign\t8\t" + i + "\t" + Text(i == 10 ? name : "Other") + "\t0\t10\n";
            }
            Briefing b = Briefing.Build(snapshot)[8];
            Map summary = (Map)b.Opening["overview"], ops = (Map)b.Offers["inspect_operations"];
            Map release = Row(summary, "releases", 0), full = Row((Map)b.Offers["inspect_portfolio"], "releases", 0);
            Check((string)full["name"] == name && full.ContainsKey("actorId") && !release.ContainsKey("actorId") &&
                ((string)release["name"]).Length <= 64 && Json.Write(summary).Contains("…"), "Unsafe or destructive compacting");
            Check((double)release["lastMonthUnits"] == 0 && !release.ContainsKey("priorMonthUnits") &&
                (double)release["lifetimeProfit"] == -425 && (string)Row(summary, "campaigns", 0)["name"] == name,
                "Lost zero, invented missing units, or clipped a campaign verification name");
            Check((string)Row(summary, "stores", 0)["owner"] == "Tern" && (long)Row(summary, "investments", 0)["id"] == 8 &&
                ((Rows)summary["investments"]).Count == 1 && (double)Row(b.Opening, "holdings", 7)["value"] == 3, "Wrong market ranking");
            Check((long)Row(summary, "opportunities", 0)["id"] == 10 && (long)Row(summary, "launches", 2)["id"] == 8 &&
                (long)Row(summary, "campaigns", 0)["id"] == 10, "Rank by audience, time to launch and full release names");
            Check(!Row(summary, "ledger", 0).ContainsKey("prior") && (double)Row(summary, "ledger", 1)["prior"] == 0 &&
                (long)Row(ops, "ledger", 0)["periods"] == 1, "Missing history confused with zero");
            Check(((Rows)summary["research"]).Count == 2 && ((Rows)ops["research"]).Count == 3 &&
                (bool)Row(ops, "research", 0)["patent"] && ((Rows)b.Opening["research"]).Count == 1, "Lost patent constraint");
        }

        public static void Run()
        {
            ScopeAndResume();
            Ambiguity();
            Summary();
            foreach (string row in new string[] { Actor, "resume\t8\t01/1990\tinspect_stores,inspect_stores", "previous\tbad",
                "financial\t8\tNaN\t0", "project\t9\t\t\t", "quote\t1\t9\t\t\t25\t1\t100\t1\t0", "project\t8\t/w==\t\t",
                "staff\t8\t1\t2\t3\nstaff\t8\t1\t2\t3", "opportunity\t8\t4294967296\t\t" })
            {
                try { Briefing.Build(Month + Actor + row); }
                catch (CodexFault) { continue; }
                throw new Exception("Accepted malformed meeting snapshot");
            }
        }
    }
}
