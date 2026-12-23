using System;
using System.Collections.Generic;
using System.IO;
using Map = System.Collections.Generic.Dictionary<string, object>;
using Rows = System.Collections.Generic.List<object>;

namespace QoLInc
{
    static class BoardJournalTests
    {
        private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

        private static Map Find(Map batch, uint id)
        {
            bool turns = batch.ContainsKey("turns");
            foreach (Map row in (Rows)batch[turns ? "turns" : "results"])
                if ((long)(turns ? ((Map)((Map)row["briefing"])["actor"])["id"] : row["actorId"]) == id) return row;
            throw new Exception("Missing participant");
        }

        private static Map Buy(Briefing brief)
        {
            Map quote = (Map)((Rows)brief.Offers["list_investments"])[0];
            return Json.Obj("kind", "buy", "target", (uint)(long)quote["id"], "amount", 1u, "note", "Buy one share.",
                "strategy", "Build a stake.", "checkpoint", "Check dividends.", "lessons", "");
        }

        private static void Exercise(string directory)
        {
            BoardJournal journal = new BoardJournal(directory);
            Check(!journal.Failed, "Private journal creation failed");
            string path = Directory.GetFiles(directory, "*.jsonl")[0];
            GameSettings game = new GameSettings { MyCompany = new Company { ID = 9, Player = true } };
            var firms = game.simulation.Companies;
            for (uint id = 1; id <= 5; id++)
                firms[id] = new SimulatedCompany { ID = id, Name = "Firm " + id, Money = 100000000,
                    LeadDesigner = new Employee { Name = "Lead " + id } };
            // Same issuer twice: one overview offer but two rows in the full report.
            for (int i = 0; i < 2; i++) firms[3].NewStock.Add(new NewStock { Seller = firms[3], Buyer = firms[2], Shares = 50 });
            RivalCouncil council = new RivalCouncil();
            SDateTime now = new SDateTime(0, 0, 0, 0, 90);
            council.AddAll(game);
            council.Start(game, now);
            Meeting meeting = council.Pending;
            var briefs = Briefing.Build(meeting.Snapshot);
            var orders = new Dictionary<uint, Map> { { 1, Buy(briefs[1]) }, { 4, Buy(briefs[4]) } };
            council.Finish(game, now, meeting, 1, orders[1], null);
            council.Finish(game, now, meeting, 2, null, "not-for-journal");
            firms[4].Bankrupt = true;
            council.Finish(game, now, meeting, 4, orders[4], null);
            briefs[1].Opening["messages"] = "not-for-journal";
            orders[1]["messages"] = "not-for-journal";
            orders[2] = orders[1];
            var consulted = new Dictionary<uint, string> { { 1, "inspect_stores" }, { 4, "list_investments,inspect_operations" } };
            var calls = new Dictionary<uint, int> { { 1, 2 }, { 3, 0 } };
            journal.Record(meeting, briefs, orders, consulted, calls);
            Check(!journal.Failed && !File.ReadAllText(path).Contains("not-for-journal"), "Unexpected journal data");
            string[] lines = File.ReadAllLines(path);
            Map batch = (Map)Json.Read(lines[0]), receipt = (Map)Json.Read(lines[1]);
            Check(lines.Length == 2 && !batch.ContainsKey("version") && !receipt.ContainsKey("version") &&
                Json.Text(batch, "event") == "proposals" && Json.Text(receipt, "event") == "receipt" &&
                Json.Text(batch, "source") == "game" && Json.Text(batch, "model") == CodexApi.Model &&
                Json.Text(batch, "meetingId") == meeting.Id && Json.Text(receipt, "meetingId") == meeting.Id,
                "Invalid replay envelope");
            Rows direct = (Rows)Find(batch, 1)["reports"], full = (Rows)Find(batch, 4)["reports"];
            Check(direct.Count == 2 && ((Rows)((Map)direct[1])["data"]).Count == 1 &&
                full.Count == 2 && ((Rows)((Map)full[0])["data"]).Count == 2, "Wrong offer evidence");
            Check((long)Find(batch, 1)["calls"] == 2 && Json.Text(Find(receipt, 1), "status") == "applied" &&
                Convert.ToDouble(Find(receipt, 1)["cash"]) == firms[1].Money, "Missing completed outcome");
            Check(Find(batch, 2)["order"] == null && Json.Text(Find(receipt, 2), "status") == "error" &&
                !Find(batch, 3).ContainsKey("calls") && Find(batch, 3)["order"] == null, "Wrong missing proposal");
            foreach (uint id in new uint[] { 3, 4, 5 })
                Check(Json.Text(Find(receipt, id), "status") == "skipped" && Find(receipt, id)["cash"] == null, "Skipped cash");

            orders.Clear(); consulted.Clear(); calls.Clear();
            for (int i = 1; i <= 12; i++)
            {
                council.Begin(game, now + i);
                meeting = council.Pending;
                briefs = Briefing.Build(meeting.Snapshot);
                journal.Record(meeting, briefs, orders, consulted, calls);
            }
            Check(!journal.Failed && File.ReadAllLines(path).Length == 24, "Expected twelve meetings per replay file");
            File.Move(path, path + ".full");
            path = Directory.GetFiles(directory, "*.jsonl")[0];
            Check(File.ReadAllLines(path).Length == 2, "Missing rollover meeting");
            File.Move(path, path + ".saved");
            BoardJournal other = new BoardJournal(directory);
            string replacement = Directory.GetFiles(directory, "*.jsonl")[0];
            Check(!other.Failed && path != replacement, "Reused journal path");
            File.Move(replacement, path);
            journal.Record(meeting, briefs, orders, consulted, calls);
            Check(journal.Failed && new FileInfo(path).Length == 0, "Wrote to a replaced journal");
            Check(new BoardJournal(path).Failed, "Did not contain journal creation failure");
        }

        public static void Run()
        {
            string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "pi-tmp",
                "qolinc-journal-" + Guid.NewGuid().ToString("N"));
            try { Exercise(directory); }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
    }
}
