using System;
using System.Collections.Generic;
using System.Threading;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QoLInc
{
    // All game objects, authorizations and effects stay on the Unity thread.
    // Each worker sees one immutable briefing and returns only a proposed order.
    internal sealed class BoardSession
    {
        private sealed class Turn
        {
            public readonly CancellationTokenSource Stop = new CancellationTokenSource();
            public readonly Briefing Brief;
            private readonly CompleteTurn complete;
            private readonly BoardJournal.CallTimes times;
            public volatile string Reports;
            public volatile bool Done;
            public Map Order;
            public string Failure;

            public Turn(Briefing brief, CompleteTurn complete, BoardJournal.CallTimes times)
            {
                Brief = brief;
                this.complete = complete;
                this.times = times;
                object resume;
                List<string> names = new List<string>();
                if (brief.Opening.TryGetValue("resume", out resume) && resume != null)
                    foreach (Map row in (List<object>)((Map)resume)["reports"]) names.Add((string)row["name"]);
                Reports = String.Join(",", names.ToArray());
            }

            private List<Map> Ask(string instructions, List<object> input, List<object> tools, CancellationToken cancel)
            {
                cancel.ThrowIfCancellationRequested();
                if (times == null) return complete(instructions, input, tools, cancel);
                times.Begin();
                try { return complete(instructions, input, tools, cancel); }
                catch (OperationCanceledException) { times.Interrupt(); throw; }
                finally { times.End(); }
            }

            public void Cancel()
            {
                // Freeze the partial duration before cancellation can wake the worker.
                if (times != null) times.Interrupt();
                try { Stop.Cancel(); }
                catch (AggregateException) { } // A throwing callback must not strand the other workers.
            }

            public void Run(object unused)
            {
                try { Order = ExecutiveTurn.Decide(Brief, Ask, delegate(string names) { Reports = names; }, Stop.Token); }
                catch (CodexFault fault) { Failure = BoardJournal.FailureLabel(fault); }
                catch (Exception) { Failure = "Could not complete turn"; }
                finally { Done = true; }
            }
        }

        private readonly RivalCouncil council;
        private readonly Func<CompleteTurn> connect;
        private readonly BoardJournal journal;
        private readonly Dictionary<uint, Turn> active = new Dictionary<uint, Turn>();
        private readonly Dictionary<uint, string> reports = new Dictionary<uint, string>();
        private readonly Dictionary<uint, BoardJournal.CallTimes> calls = new Dictionary<uint, BoardJournal.CallTimes>();
        private readonly Dictionary<uint, Map> orders = new Dictionary<uint, Map>();
        private readonly Queue<uint> queue = new Queue<uint>();
        private Dictionary<uint, Briefing> briefs;
        private Meeting meeting;
        private readonly List<uint> activeIds = new List<uint>(CodexHttp.ConcurrentExecutives);
        private readonly List<uint> unfinished = new List<uint>();

        public BoardSession(RivalCouncil council, Func<CompleteTurn> connect, BoardJournal journal)
        {
            this.council = council;
            this.connect = connect;
            this.journal = journal;
        }

        public bool LogFailed { get { return journal != null && journal.Failed; } }

        private void Snapshot()
        {
            meeting = council.Pending;
            briefs = Briefing.Build(meeting.Snapshot);
            // Queued first, then interrupted, then those who got a full turn.
            HashSet<uint> remaining = new HashSet<uint>(meeting.Participants);
            foreach (uint id in unfinished) if (remaining.Remove(id)) queue.Enqueue(id);
            foreach (uint id in meeting.Participants) if (remaining.Remove(id)) queue.Enqueue(id);
            unfinished.Clear();
        }

        private void Checkpoint(GameSettings game, uint id, Turn turn)
        {
            string previous, names = turn.Reports;
            if (!reports.TryGetValue(id, out previous) || previous != names)
            {
                reports[id] = names;
                council.Progress(game, meeting, id, names);
            }
        }

        private void Close(GameSettings game)
        {
            if (meeting == null) return;
            foreach (Turn turn in active.Values) turn.Cancel();
            foreach (KeyValuePair<uint, Turn> pair in active) Checkpoint(game, pair.Key, pair.Value);
            if (journal != null && briefs != null) journal.Record(meeting, briefs, orders, reports, calls);
            unfinished.AddRange(queue);
            unfinished.AddRange(active.Keys);
            active.Clear(); queue.Clear(); reports.Clear(); calls.Clear(); orders.Clear();
            meeting = null;
            briefs = null;
        }

        public void Stop(GameSettings game, string reason)
        {
            try { Close(game); }
            finally { council.Stop(reason); }
        }

        public void Update(GameSettings game, SDateTime now)
        {
            if (!council.Enabled() || !RivalCouncil.Available(game)) { Stop(game, "Codex off"); return; }
            if (meeting != null && (meeting != council.Pending || RivalCouncil.Month(now) != meeting.Month)) Close(game);
            council.Shares.Refresh(game, now);
            council.Begin(game, now);
            if (council.Pending == null) return;
            if (meeting == null) Snapshot();
            // Finish removes entries as we go. Reuse the key buffer across frames.
            activeIds.Clear();
            activeIds.AddRange(active.Keys);
            foreach (uint id in activeIds)
            {
                Turn turn = active[id];
                bool done = turn.Done;
                Checkpoint(game, id, turn);
                if (!council.Authorized(game, meeting, id)) turn.Cancel();
                else if (!done) continue;
                active.Remove(id);
                Map order = done && !turn.Stop.IsCancellationRequested ? turn.Order : null;
                Decision decision = council.Finish(game, now, meeting, id, order, done ? turn.Failure : null);
                if (decision != null && decision.Kind != "error") orders[id] = order;
            }
            // Even while all slots are occupied, retire stale turns before a firm can
            // regain eligibility. One pass keeps the remaining queue in FIFO order.
            for (int remaining = queue.Count; remaining > 0; remaining--)
            {
                uint id = queue.Dequeue();
                if (!council.Authorized(game, meeting, id))
                {
                    council.Finish(game, now, meeting, id, null, "Executive changed");
                    continue;
                }
                if (active.Count >= CodexHttp.ConcurrentExecutives)
                {
                    queue.Enqueue(id);
                    continue;
                }
                BoardJournal.CallTimes times = journal == null || journal.Failed ? null : new BoardJournal.CallTimes();
                Turn turn = new Turn(briefs[id], connect(), times);
                if (times != null) calls.Add(id, times);
                active.Add(id, turn);
                ThreadPool.QueueUserWorkItem(turn.Run);
            }
            if (council.Pending != meeting) Close(game);
        }
    }
}
