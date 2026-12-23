using System;
using System.Collections.Generic;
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

        private static Map Turn(Briefing brief, Map order, string consulted, int calls)
        {
            // Briefing.Build constructs these fields solely from game rows. Omit
            // overview and resume: their evidence belongs in reports, once only.
            Map b = brief.Opening;
            Map opening = Json.Obj("month", b["month"], "actor", b["actor"], "financial", b["financial"],
                "continuity", b["continuity"], "projects", b["projects"], "research", b["research"],
                "holdings", b["holdings"], "counts", b["counts"]);
            List<Map> reports = new List<Map>();
            HashSet<string> seen = new HashSet<string>();
            if (!String.IsNullOrEmpty(consulted))
                foreach (string name in consulted.Split(','))
                    if (seen.Add(name)) reports.Add(Json.Obj("name", name, "data", brief.Reports[name]));
            if (order != null && (uint)order["target"] != 0)
            {
                string kind = (string)order["kind"];
                string name = kind == "buy" ? "list_investments" : kind == "develop" ? "research_markets" :
                    kind == "reprice" ? "inspect_portfolio" : "inspect_operations";
                if (!seen.Contains(name)) reports.Add(Json.Obj("name", name, "data", brief.Offers[name]));
            }
            Map turn = Json.Obj("briefing", opening, "reports", reports, "order", order);
            if (calls > 0) turn.Add("calls", calls);
            return turn;
        }

        public void Record(Meeting meeting, Dictionary<uint, Briefing> briefs, Dictionary<uint, Map> orders,
            Dictionary<uint, string> consulted, Dictionary<uint, int> calls)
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
                    int count;
                    meeting.Completed.TryGetValue(id, out d);
                    consulted.TryGetValue(id, out names);
                    calls.TryGetValue(id, out count);
                    // Only the validated public decision, never a failure note or provider payload.
                    if (d != null && d.Kind != "error" && orders.TryGetValue(id, out fields) && fields != null)
                        order = Json.Obj("kind", d.Kind, "target", fields["target"], "amount", d.Amount, "note", d.Note,
                            "strategy", d.Strategy, "checkpoint", d.Checkpoint, "lessons", d.Lessons);
                    turns.Add(Turn(briefs[id], order, names, count));
                    bool received = d != null && (d.Kind == "error" || order != null) && !String.IsNullOrEmpty(d.Status) &&
                        d.Result != null && d.Actor != null && d.Actor.Company != null;
                    string status = received ? d.Status : "skipped";
                    results.Add(Json.Obj("actorId", id, "status", status, "detail", received ? d.Result : "Meeting interrupted",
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
