using System;
using System.Collections.Generic;
using System.Text;
using QoLInc;

partial class IntrigueTests
{
    static string ReadField(string field)
    {
        return Encoding.UTF8.GetString(Convert.FromBase64String(field));
    }

    string[] Continuity()
    {
        foreach (string row in Report().Split('\n'))
            if (row.StartsWith("continuity\t")) return row.Split('\t');
        throw new Exception("No continuity record");
    }

    void LongTermPlans()
    {
        SimulatedCompany owner = Rival(2, 100);
        DistributionPlatform shop = Store(owner, .15f, .3f);
        Start(owner);
        Check(!Report().Contains("continuity\t"), "Invented past strategy");
        string strategy = "Outlast Inc Inc through lower commissions until 1995.";
        string checkpoint = "Reach 35% by Q4.";
        string lessons = "Inc Inc raised commissions after reaching 60%.";
        council.Receive(game, Date(0), Reply(Plan("2 cut 0 1400", strategy, checkpoint, lessons)));
        for (int month = 1; month <= 120; month++)
        {
            council.Begin(game, Date(month));
            string[] fields = Continuity();
            Check(ReadField(fields[2]) == strategy && ReadField(fields[3]) == checkpoint && ReadField(fields[4]) == lessons &&
                fields[5] == "01/1990" && ReadField(fields[7]).Contains("01/1990 · Fee"), "Waiting erased plan or action history");
            if (month == 60)
            {
                WriteDictionary snapshot = new WriteDictionary();
                council.Save(snapshot);
                council.Load(snapshot);
                council.Selected.Add(owner, owner.LeadDesigner);
                council.Start(game, Date(month), Greeting);
                Check(ReadField(Continuity()[2]) == strategy, "Plan did not survive reload");
            }
            council.Receive(game, Date(month), Reply(Plan("2 hold 0 0", "", "", "")));
        }
        Check(shop.Changes == 1 && council.History.Count == 64, "History bound or repeated order");
        council.Begin(game, Date(121));
        string[] waited = Continuity();
        Check(ReadField(waited[6]).Contains("01/2000 · Held"), "Last result lost");
        council.Receive(game, Date(121), Reply(Plan("2 hold 0 0", "", "Revisit in May", "")));
        council.Begin(game, Date(122));
        string[] update = Continuity();
        Check(ReadField(update[3]) == "Revisit in May" && update[5] == "01/1990", "Checkpoint changed strategy date");
        council.Receive(game, Date(122), Reply(Plan("2 hold 0 0", "Expand into audio", "Watch unit sales", "Store matured")));
        for (int month = 123; month <= 130; month++)
        {
            council.Begin(game, Date(month));
            string action = month % 2 == 0 ? "2 cut 0 1400" : "2 cut 0 1500";
            council.Receive(game, Date(month), Reply(Plan(action, "", "", "")));
        }
        council.Begin(game, Date(131));
        string[] revised = Continuity();
        string[] events = ReadField(revised[7]).Split('\n');
        Check(ReadField(revised[2]) == "Expand into audio" && revised[5] == "03/2000" && ReadField(revised[4]) == "Store matured" &&
            events.Length == 6 && events[0].StartsWith("11/2000") && events[5].StartsWith("06/2000"), "Wrong revisions or action ordering");
    }

    void MemorySafety()
    {
        SimulatedCompany owner = Rival(2, 100);
        DistributionPlatform shop = Store(owner, .15f, .3f);
        Start(owner);
        string keep = Plan("2 hold 0 0", "", "", "");
        Check(council.Pending.Parse(Meeting.Encode(keep)) == null, "Missing initial plan");
        Check(council.Pending.Parse("!") == null && council.Pending.Parse("/w==") == null &&
            council.Pending.Parse(Meeting.Encode(Order("2 hold 0 0") + "/w==")) == null, "Malformed base64 or UTF-8 plan");
        council.Receive(game, Date(0), Reply(Order("2 hold 0 0")));
        council.Begin(game, Date(1));
        shop.Cut = .17f;
        string wrong = Plan("2 cut 0 1400", "False win", "Buy our rival", "Trade completed");
        council.Receive(game, Date(1), Reply(wrong));
        owner.Money += 100;
        council.Begin(game, Date(2));
        string[] stale = Continuity();
        Check(!ReadField(stale[2]).Contains("False win") && ReadField(stale[4]) == "" && ReadField(stale[6]).Contains("Rejected cut") &&
            ReadField(stale[7]) == "" && Report().Contains("financial\t2\t100\t2"), "Rejected order changed saved plan or cash baseline");
        council.Receive(game, Date(2), Reply(Order("2 error 0 0")));
        council.Start(game, Date(3), Greeting);
        Check(Continuity()[6] == stale[6], "Provider failure erased outcome");
        WriteDictionary snapshot = new WriteDictionary();
        council.Save(snapshot);
        council.Receive(game, Date(3), Reply(Plan("2 hold 0 0", "New direction", "New checkpoint", "")));
        council.Load(snapshot);
        Start(owner);
        council.Begin(game, Date(4));
        Check(Continuity()[2] == stale[2], "Rewinding a save retained future plans");
        council.Stop("Test");
        owner.LeadDesigner = new Employee { Name = "Successor" };
        Start(owner);
        council.Begin(game, Date(4));
        Check(!Report().Contains("continuity\t") && Report().Contains("financial\t2\t0\t0"), "Leaked predecessor plan");
        council.Stop("Test");
        council.Selected.Clear();
        game.simulation.Companies.Remove(owner.ID);
        SimulatedCompany[] rivals = new SimulatedCompany[25];
        List<string> orders = new List<string>();
        for (int i = 0; i < rivals.Length; i++)
        {
            rivals[i] = Rival((uint)(i + 3), 30);
            orders.Add(Plan((i + 3) + " hold 0 0", new String('東', 360), new String('月', 180), new String('年', 240)));
        }
        Start(rivals);
        council.Begin(game, Date(4));
        string valid = String.Join("\n", orders.ToArray());
        Check(Meeting.Encode(valid).Length > 32768 && council.Pending.Parse(Meeting.Encode(valid)) != null,
            "Large roster of maximum Unicode plans rejected");
        foreach (string invalid in new string[] { new String('a', 361), "bad\nplan", "bad\u2028plan", "\u200b", " x", "\t", "" })
        {
            orders[5] = Plan("8 hold 0 0", invalid, "Review", "");
            Check(council.Pending.Parse(Meeting.Encode(String.Join("\n", orders.ToArray()))) == null, "Invalid plan accepted");
        }
        council.Receive(game, Date(4), Reply(valid));
        council.Save(snapshot);
        Check(snapshot.Get<Dictionary<uint, WriteDictionary>>("IntrigueRecords", null).Count == rivals.Length,
            "Left records for a defunct company");
    }

    void RecordIsolation()
    {
        SimulatedCompany owner = Rival(2, 100);
        SimulatedCompany other = Rival(3, 100);
        Start(owner, other);
        council.Receive(game, Date(0), Reply(Order("2 hold 0 0") + "\n" + Order("3 hold 0 0")));
        WriteDictionary snapshot = new WriteDictionary();
        council.Save(snapshot);
        Employee lead = owner.LeadDesigner;
        owner.LeadDesigner = new Employee { Name = lead.Name, BirthDate = lead.BirthDate };
        Executive successor = new Executive(owner, game.simulation);
        Check(council.RecordFor(successor).Strategy == "", "Reused plan for a different live employee");
        owner.LeadDesigner.Hired = Date(1);
        council.Load(snapshot);
        Check(council.RecordFor(successor).Strategy == "", "Matched same-name successor after load");
        owner.LeadDesigner = lead;
        Dictionary<uint, WriteDictionary> saved = snapshot.Get<Dictionary<uint, WriteDictionary>>("IntrigueRecords", null);
        saved[2]["Revised"] = "01/1990\nactor\tforged";
        saved[2]["LastAttempt"] = "Bad\nentry";
        saved[2]["Actions"] = new List<string> { "Bad\nentry", null };
        council.Load(snapshot);
        council.Selected.Add(owner, lead);
        council.Selected.Add(other, other.LeadDesigner);
        council.Start(game, Date(1), Greeting);
        Check(!Report().Contains("forged") && !Report().Contains("continuity\t2\t") && Report().Contains("continuity\t3\t") &&
            council.RecordFor(new Executive(owner, game.simulation)).Minute.Contains("grow"), "Malformed record contaminated other leaders");
    }

    void LegacyMinute()
    {
        SimulatedCompany owner = Rival(2, 100);
        Executive actor = new Executive(owner, game.simulation);
        WriteDictionary old = new WriteDictionary();
        old["IntrigueMonth"] = January;
        old["IntrigueLeaders"] = new Dictionary<uint, string> { { 2, actor.Identity } };
        old["IntrigueNotes"] = new Dictionary<uint, string> { { 2, "Original minute" } };
        old["IntrigueCash"] = new Dictionary<uint, double> { { 2, 99999900 } };
        old["IntrigueObserved"] = new Dictionary<uint, int> { { 2, January } };
        council.Load(old);
        Start(owner);
        council.Begin(game, Date(2));
        Check(!Report().Contains("continuity\t") && Report().Contains(Meeting.Encode("Original minute")) &&
            Report().Contains("financial\t2\t100\t2"), "Lost old minute or cash snapshot");
        council.Receive(game, Date(2), Reply(Order("2 hold 0 0")));
        council.Save(old);
        council.Load(old);
        Check(council.RecordFor(actor).Strategy != "" && !council.Enabled(), "Failed to migrate legacy save");
    }
}
