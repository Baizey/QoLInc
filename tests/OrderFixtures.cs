using System;
using System.Globalization;
using System.Text;
using QoLInc;
using Map = System.Collections.Generic.Dictionary<string, object>;

partial class IntrigueTests
{
    string Report() { return council.Pending.Snapshot; }

    static string ReadField(string field)
    {
        return Encoding.UTF8.GetString(Convert.FromBase64String(field));
    }

    static Map Order(string kind, uint target, uint amount)
    {
        return Plan(kind, target, amount, "Grow our audio business over two years.", "Check unit sales by June.", "");
    }

    static Map Plan(string kind, uint target, uint amount, string strategy, string checkpoint, string lessons)
    {
        return Json.Obj("kind", kind, "target", target, "amount", amount, "note", "Invest in R&D → grow.",
            "strategy", strategy, "checkpoint", checkpoint, "lessons", lessons);
    }

    bool Accepts(uint actor, Map order) { return council.Pending.Resolve(actor, order) != null; }

    Decision Finish(int month, uint actor, Map order)
    {
        Decision result = council.Finish(game, Date(month), council.Pending, actor, order, order == null ? "Turn failed" : null);
        Check(result != null && result.Actor.Company.ID == actor, "Missing or misdirected decision");
        Check((result.Status == "error") == (order == null), "Unexpected decision error state");
        return result;
    }

    // Only the offline Node fixtures use line framing. The council sees a
    // normal snapshot and one in-process decision per executive.
    static string RequestLine(string session, Meeting meeting)
    {
        return session + ":" + meeting.Id + ":" + Meeting.Encode(meeting.Snapshot);
    }

    string ApplyReply(RivalCouncil active, SDateTime now, string session, string reply)
    {
        Meeting meeting = active.Pending;
        string[] frame = reply.Split(':');
        Check(frame.Length == 4 && frame[0] == session && frame[1] == meeting.Id, "Unexpected fixture reply");
        foreach (string row in ReadField(frame[3]).Split('\n'))
        {
            string[] fields = row.Split('\t');
            Map order = null;
            if (fields[1] != "error")
            {
                order = Plan(fields[1], UInt32.Parse(fields[2]), UInt32.Parse(fields[3]),
                    ReadField(fields[5]), ReadField(fields[6]), ReadField(fields[7]));
                order["note"] = ReadField(fields[4]);
            }
            Check(active.Finish(game, now, meeting, UInt32.Parse(fields[0]), order, order == null ? "Turn failed" : null) != null,
                "Ignored fixture decision");
        }
        Check(active.Pending == null && meeting.Completed.Count == meeting.Count, "Incomplete fixture meeting");
        StringBuilder rows = new StringBuilder();
        foreach (Decision decision in meeting.Completed.Values)
        {
            SimulatedCompany company = decision.Actor.Company;
            string cash = decision.Status == "skipped" ? "" : company.Money.ToString("R", CultureInfo.InvariantCulture);
            rows.Append(company.ID).Append('\t').Append(decision.Status).Append('\t')
                .Append(Meeting.Encode(decision.Result)).Append('\t').Append(cash).Append('\n');
        }
        return session + ":" + meeting.Id + ":receipt:" + frame[2] + ":" + Meeting.Encode(rows.ToString());
    }
}
