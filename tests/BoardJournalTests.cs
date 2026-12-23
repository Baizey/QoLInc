using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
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

        private static GameSettings Market()
        {
            GameSettings game = new GameSettings { MyCompany = new Company { ID = 9, Player = true } };
            var firms = game.simulation.Companies;
            for (uint id = 1; id <= 5; id++)
                firms[id] = new SimulatedCompany { ID = id, Name = "Firm " + id, Money = 100000000,
                    LeadDesigner = new Employee { Name = "Lead " + id } };
            return game;
        }

        private static void Diagnostics(string directory)
        {
            Check(BoardJournal.FailureLabel(new CodexFault("not-for-journal", 503)) == "ChatGPT HTTP 503" &&
                BoardJournal.FailureLabel(new CodexFault("Invalid action target")) == "Invalid action target" &&
                BoardJournal.FailureLabel(new CodexFault("Action exceeds offer")) == "Action exceeds offer",
                "Lost specific HTTP or action failure");
            GameSettings game = Market();
            RivalCouncil council = new RivalCouncil();
            SDateTime now = new SDateTime(0, 0, 0, 0, 90);
            council.Start(game, now);
            Meeting meeting = council.Pending;
            int waiting = 0, cancelled = 0;
            CompleteTurn answer = delegate(string prompt, Rows input, Rows tools, CancellationToken cancel) {
                Map opening = (Map)Json.Read((string)((Map)input[0])["content"]);
                long id = (long)((Map)opening["actor"])["id"];
                if (id == 4) throw new CodexFault("not-for-journal", 429);
                if (id == 5) throw new CodexFault("Invalid action target not-for-journal");
                if (input.Count == 1) return new List<Map> {
                    Json.Obj("type", "function_call", "name", "inspect_stores", "call_id", "read", "arguments", "{}") };
                if (id == 3)
                {
                    Interlocked.Increment(ref waiting);
                    cancel.WaitHandle.WaitOne();
                    Interlocked.Increment(ref cancelled);
                }
                Map args = Json.Obj("note", "OK", "strategy", "Build", "checkpoint", "June", "lessons", "");
                return new List<Map> { Json.Obj("type", "function_call", "name", id == 2 ? "not-for-journal" : "hold",
                    "call_id", "act", "arguments", Json.Write(args)) };
            };
            BoardJournal journal = new BoardJournal(directory);
            BoardSession session = new BoardSession(council, delegate { return answer; }, journal);
            try
            {
                NativeTests.Until(delegate {
                    session.Update(game, now);
                    return waiting == 1 && meeting.Completed.Count == 4;
                });
            }
            finally { session.Stop(game, "Test"); }
            NativeTests.Until(delegate { return cancelled == 1; });
            string path = Directory.GetFiles(directory, "*.jsonl")[0];
            Check(!journal.Failed && !File.ReadAllText(path).Contains("not-for-journal") &&
                !String.Join("", council.History.ToArray()).Contains("not-for-journal"), "Untrusted error text escaped");
            string[] lines = File.ReadAllLines(path);
            Map batch = (Map)Json.Read(lines[0]), receipt = (Map)Json.Read(lines[1]);
            for (uint id = 1; id <= 5; id++)
            {
                Map turn = Find(batch, id);
                Rows durations = (Rows)turn["callMs"];
                Check((long)turn["calls"] == (id <= 3 ? 2 : 1) && durations.Count == (id <= 2 ? 2 : 1) &&
                    turn.ContainsKey("interruptedCallMs") == (id == 3), "Mismatched call timing");
                foreach (long ms in durations) Check(ms >= 0, "Negative call duration");
            }
            Check(!Find(batch, 1).ContainsKey("issue") && Json.Text(Find(receipt, 1), "status") == "held" &&
                !Find(batch, 3).ContainsKey("issue") && (long)Find(batch, 3)["interruptedCallMs"] >= 0 &&
                Json.Text(Find(receipt, 3), "status") == "skipped", "Confused interruption and failure");
            Check(Json.Text(Find(batch, 2), "issue") == "tool" && Json.Text(Find(receipt, 2), "detail") == "Unavailable executive tool" &&
                Json.Text(Find(batch, 4), "issue") == "rate" && Json.Text(Find(receipt, 4), "detail") == "ChatGPT usage limit" &&
                Json.Text(Find(batch, 5), "issue") == "internal" && Json.Text(Find(receipt, 5), "detail") == "Could not complete turn",
                "Missing safe failure labels");
        }

        private static void Exercise(string directory)
        {
            BoardJournal journal = new BoardJournal(directory);
            Check(!journal.Failed, "Private journal creation failed");
            string path = Directory.GetFiles(directory, "*.jsonl")[0];
            GameSettings game = Market();
            var firms = game.simulation.Companies;
            // Same issuer twice: one overview offer but two rows in the full report.
            for (int i = 0; i < 2; i++) firms[3].NewStock.Add(new NewStock { Seller = firms[3], Buyer = firms[2], Shares = 50 });
            RivalCouncil council = new RivalCouncil();
            SDateTime now = new SDateTime(0, 0, 0, 0, 90);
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
            var calls = new Dictionary<uint, BoardJournal.CallTimes> { { 3, new BoardJournal.CallTimes() } };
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
            Check(Json.Text(Find(receipt, 1), "status") == "applied" &&
                Convert.ToDouble(Find(receipt, 1)["cash"]) == firms[1].Money, "Missing completed outcome");
            Check(Find(batch, 2)["order"] == null && Json.Text(Find(receipt, 2), "status") == "error" &&
                Json.Text(Find(receipt, 2), "detail") == "Could not complete turn" && !Find(batch, 3).ContainsKey("calls") &&
                !Find(batch, 3).ContainsKey("callMs") && Find(batch, 3)["order"] == null, "Wrong missing proposal");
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
            try { Exercise(directory); Diagnostics(Path.Combine(directory, "session")); }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
    }
}
