using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QoLInc
{
    internal sealed class BoardJournal
    {
        public bool Failed { get; private set; }
        private readonly string directory;
        private string path;
        private int meetings;
        private FileIdentity original;

        public BoardJournal() : this(null) { }

        internal BoardJournal(string folder)
        {
            try
            {
                directory = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "QoLInc");
                if (!Path.IsPathRooted(directory)) throw new IOException();
                Directory.CreateDirectory(directory);
                NewFile();
            }
            catch (Exception) { Failed = true; }
        }

        // Linux: create privately in one syscall. No process-wide umask change,
        // open handle between meetings, or following a replacement on append.
        private const int WriteOnly = 1, CreateExclusive = 0xc0, Append = 0x400, NonBlock = 0x800,
            NoFollow = 0x20000, CloseOnExec = 0x80000, Private = 0x180; // 0600
        [DllImport("libc.so.6")] private static extern int open(string path, int flags, int mode);
        [DllImport("libc.so.6")] private static extern int statx(int fd, string path, int flags, int mask, out FileIdentity info);
        [DllImport("libc.so.6")] private static extern IntPtr write(int fd, byte[] bytes, IntPtr size);
        [DllImport("libc.so.6")] private static extern int close(int fd);

        // Stable Linux statx layout (not the architecture-specific struct stat).
        [StructLayout(LayoutKind.Explicit, Size = 256)]
        private struct FileIdentity
        {
            [FieldOffset(16)] public uint Links;
            [FieldOffset(28)] public ushort Mode;
            [FieldOffset(32)] public ulong Inode;
            [FieldOffset(136)] public ulong Device;
        }

        private void NewFile()
        {
            path = Path.Combine(directory, "board-" + Guid.NewGuid().ToString("N") + ".jsonl");
            Store();
            meetings = 0;
        }

        private void Store(params byte[][] lines)
        {
            bool create = lines.Length == 0;
            int fd = open(path, WriteOnly | NoFollow | NonBlock | CloseOnExec | (create ? CreateExclusive : Append), Private);
            if (fd < 0) throw new IOException();
            try
            {
                FileIdentity file;
                const int EmptyPath = 0x1000, BasicStats = 0x7ff, RegularFile = 0x8000;
                if (statx(fd, "", EmptyPath, BasicStats, out file) != 0 || file.Mode != (RegularFile | Private) || file.Links != 1)
                    throw new IOException();
                if (create) original = file;
                else if (file.Device != original.Device || file.Inode != original.Inode) throw new IOException();
                foreach (byte[] line in lines)
                    if (write(fd, line, (IntPtr)line.Length) != (IntPtr)line.Length) throw new IOException();
            }
            finally { if (close(fd) != 0) Failed = true; }
        }

        private static byte[] Line(Map data)
        {
            byte[] line = Encoding.UTF8.GetBytes(Json.Write(data) + "\n");
            if (line.Length - 1 > 64 * 1024 * 1024) throw new IOException();
            return line;
        }

        // One worker starts/ends calls. The game thread can freeze the last one
        // without waiting for the provider. Never hold the lock across a call.
        internal sealed class CallTimes
        {
            private readonly Stopwatch clock = new Stopwatch();
            private readonly List<long> finished = new List<long>();
            private long? interrupted;
            private bool closed;

            public void Begin()
            {
                lock (clock)
                {
                    if (closed) throw new OperationCanceledException();
                    clock.Restart();
                }
            }

            public void End()
            {
                lock (clock)
                {
                    if (closed) return;
                    clock.Stop();
                    finished.Add(clock.ElapsedMilliseconds);
                }
            }

            public void Interrupt()
            {
                lock (clock)
                {
                    closed = true;
                    if (!clock.IsRunning) return;
                    clock.Stop();
                    interrupted = clock.ElapsedMilliseconds;
                }
            }

            // Read only after the worker published Done or Interrupt froze the list.
            public void WriteTo(Map turn)
            {
                int attempts = finished.Count + (interrupted.HasValue ? 1 : 0);
                if (attempts == 0) return;
                turn.Add("calls", attempts);
                turn.Add("callMs", finished);
                if (interrupted.HasValue) turn.Add("interruptedCallMs", interrupted.Value);
            }
        }

        // Exact local labels only. The broader issue codes are understood by
        // companion/replay.mjs; the receipt preserves the specific failure.
        private static readonly Dictionary<string, string[]> Labels = new Dictionary<string, string[]> {
            { "access", new[] { "Sign in again", "ChatGPT access denied" } },
            { "rate", new[] { "ChatGPT usage limit" } },
            { "provider", new[] { "Could not reach ChatGPT", "Codex request failed.", "ChatGPT server error",
                "Sign in to ChatGPT first.", "ChatGPT sign-in expired. Sign in again.", "Invalid Codex account.",
                "ChatGPT sign-in failed.", "ChatGPT sign-in exchange timed out.", "Invalid ChatGPT sign-in response.",
                "Invalid ChatGPT token lifetime.", "ChatGPT HTTP 400", "ChatGPT HTTP 404", "ChatGPT HTTP 408",
                "ChatGPT HTTP 413", "ChatGPT HTTP 422", "ChatGPT HTTP 500", "ChatGPT HTTP 502", "ChatGPT HTTP 503",
                "ChatGPT HTTP 504" } },
            { "response", new[] { "Invalid response size", "Invalid Codex response.", "Incomplete Codex response.",
                "Invalid executive response", "Incomplete executive response" } },
            { "missing", new[] { "Missing Codex tool call.", "Executive made no tool call" } },
            { "mixed", new[] { "Executive must call one action alone" } },
            { "tool", new[] { "Unavailable executive tool" } },
            { "id", new[] { "Invalid tool call id" } },
            { "json", new[] { "Invalid JSON in tool arguments" } },
            { "target", new[] { "Invalid action target", "Campaign product mismatch" } },
            { "amount", new[] { "Invalid action amount", "Action exceeds offer", "Unchanged store fee", "Invalid release price",
                "Price outside release range", "Unchanged release price" } },
            { "arguments", new[] { "Missing tool arguments", "Invalid tool arguments", "Invalid text in tool arguments",
                "Missing board text", "Invalid board text" } },
            { "internal", new[] { "Invalid resumed report", "Invalid order" } }
        };

        private static string FailureLabel(string note, out string issue)
        {
            foreach (var group in Labels)
                foreach (string label in group.Value)
                    if (note == label) { issue = group.Key; return label; }
            issue = "internal";
            return "Could not complete turn";
        }

        internal static string FailureLabel(CodexFault fault)
        {
            if (fault.Status == 401) return "Sign in again";
            if (fault.Status == 403) return "ChatGPT access denied";
            if (fault.Status == 429) return "ChatGPT usage limit";
            string issue;
            if (fault.Status == 0) return FailureLabel(fault.Message, out issue);
            string http = FailureLabel("ChatGPT HTTP " + fault.Status, out issue);
            if (issue == "provider") return http;
            return fault.Status >= 500 && fault.Status < 600 ? "ChatGPT server error" : "Codex request failed.";
        }

        private static Map Turn(Briefing brief, Map order, string consulted, CallTimes calls)
        {
            // Briefing.Build constructs these fields solely from game rows. Omit
            // overview and resume: their evidence belongs in reports, once only.
            Map b = brief.Opening;
            Map opening = Json.Obj("month", b["month"], "actor", b["actor"], "financial", b["financial"],
                "continuity", b["continuity"], "projects", b["projects"], "research", b["research"],
                "holdings", b["holdings"], "counts", b["counts"]);
            if (b.ContainsKey("tradeNews")) opening.Add("tradeNews", b["tradeNews"]);
            List<Map> reports = new List<Map>();
            HashSet<string> seen = new HashSet<string>();
            if (!String.IsNullOrEmpty(consulted))
                foreach (string name in consulted.Split(','))
                    if (seen.Add(name)) reports.Add(Json.Obj("name", name, "data", brief.Reports[name]));
            if (order != null && (uint)order["target"] != 0)
            {
                string kind = (string)order["kind"];
                string name = ShareTarget.Handles(kind) ? "list_investments" : kind == "develop" ? "research_markets" :
                    kind == "reprice" ? "inspect_portfolio" : "inspect_operations";
                if (!seen.Contains(name)) reports.Add(Json.Obj("name", name, "data", brief.Offers[name]));
            }
            Map turn = Json.Obj("briefing", opening, "reports", reports, "order", order);
            if (calls != null) calls.WriteTo(turn);
            return turn;
        }

        public void Record(Meeting meeting, Dictionary<uint, Briefing> briefs, Dictionary<uint, Map> orders,
            Dictionary<uint, string> consulted, Dictionary<uint, CallTimes> calls)
        {
            if (Failed) return;
            try
            {
                List<Map> turns = new List<Map>(), results = new List<Map>();
                foreach (uint id in meeting.Participants)
                {
                    Decision d;
                    Map fields, order = null;
                    string names;
                    CallTimes times;
                    meeting.Completed.TryGetValue(id, out d);
                    consulted.TryGetValue(id, out names);
                    calls.TryGetValue(id, out times);
                    // Only the validated public decision, never a provider payload.
                    if (d != null && d.Kind != "error" && orders.TryGetValue(id, out fields) && fields != null)
                        order = Json.Obj("kind", d.Kind, "target", fields["target"], "amount", d.Amount, "note", d.Note,
                            "strategy", d.Strategy, "checkpoint", d.Checkpoint, "lessons", d.Lessons);
                    Map turn = Turn(briefs[id], order, names, times);
                    turns.Add(turn);
                    bool received = d != null && (d.Kind == "error" || order != null) && !String.IsNullOrEmpty(d.Status) &&
                        d.Result != null && d.Actor != null && d.Actor.Company != null;
                    string status = received ? d.Status : "skipped";
                    string detail = received ? d.Result : "Meeting interrupted";
                    if (status == "error")
                    {
                        string issue;
                        detail = FailureLabel(d.Note, out issue);
                        turn.Add("issue", issue);
                    }
                    results.Add(Json.Obj("actorId", id, "status", status, "detail", detail,
                        "cash", status == "skipped" ? null : (object)d.Actor.Company.Money));
                }
                // The offline reader accepts up to twelve meetings per journal.
                if (meetings == 12) NewFile();
                if (Failed) return;
                Store(Line(Json.Obj("event", "proposals", "meetingId", meeting.Id, "source", "game", "model", CodexApi.Model, "turns", turns)),
                    Line(Json.Obj("event", "receipt", "meetingId", meeting.Id, "results", results)));
                meetings++;
            }
            catch (Exception) { Failed = true; }
        }
    }
}
