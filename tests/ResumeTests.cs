using System.Collections.Generic;
using System.Text;
using QoLInc;

partial class IntrigueTests
{
    static BoardRecord ReloadResume(WriteDictionary row)
    {
        WriteDictionary data = new WriteDictionary();
        data["IntrigueRecords"] = new Dictionary<uint, WriteDictionary> { { 2, row } };
        return BoardRecord.Load(data)[2];
    }

    static string ResumeBrief(BoardRecord record, Executive actor)
    {
        Check(record.Matches(actor), "Lost executive binding");
        StringBuilder output = new StringBuilder();
        record.Brief(output, actor, January + 2);
        return output.ToString();
    }

    public void ResumeRecords()
    {
        const string reports = "research_markets,inspect_stores,inspect_operations,list_investments,inspect_portfolio";
        Check(BoardRecord.ValidReports("") && BoardRecord.ValidReports(reports), "Rejected valid report set");
        foreach (string invalid in new string[] { null, ",", "inspect_stores,", "inspect_stores,inspect_stores",
            "Inspect_stores", "inspect_stores, research_markets", "inspect_portfolio:17", "research_markets\nactor\t2" })
            Check(!BoardRecord.ValidReports(invalid), "Accepted malformed reports");

        SimulatedCompany owner = Rival(2, 100);
        Executive actor = new Executive(owner, game.simulation);
        BoardRecord record = new BoardRecord(actor.Identity);
        record.Pause(actor, Date(0), "");
        WriteDictionary empty = record.Save();
        Check(ResumeBrief(ReloadResume(empty), actor) == "financial\t2\t0\t0\nresume\t2\t01/1990\t\n",
            "Empty pause invented evidence or required a plan");
        owner.LeadDesigner = new Employee { Name = actor.Lead.Name, BirthDate = actor.Lead.BirthDate };
        Check(!record.Current() && !record.Matches(new Executive(owner, game.simulation)), "Inherited live pause");
        owner.LeadDesigner.Hired = Date(1);
        Check(!ReloadResume(empty).Matches(new Executive(owner, game.simulation)), "Inherited saved pause");
        owner.LeadDesigner = actor.Lead;

        Decision order = new Decision { Actor = actor, Kind = "cut", Note = "Grow", Strategy = "Expand",
            Checkpoint = "Review sales", Lessons = "Watch fees" };
        record.Record(order, Date(0), "Fee reduced");
        owner.Money += 100;
        Executive next = new Executive(owner, game.simulation);
        string before = ResumeBrief(ReloadResume(record.Save()), next);
        Check(!before.Contains("resume\t") && before.Contains("financial\t2\t100\t2") && before.Contains("continuity\t"),
            "Completed order retained pause or old record invented one");
        record.Pause(next, Date(1), reports);
        BoardRecord loaded = ReloadResume(record.Save());
        string resume = "resume\t2\t02/1990\t" + reports + "\n";
        string after = ResumeBrief(loaded, next);
        Check(after.Contains(resume) && after.Replace(resume, "") == before && loaded.Minute == record.Minute,
            "Pause changed plan, evidence, minute or treasury baseline");
        foreach (object invalid in new object[] { null, 17, "inspect_stores,inspect_stores", "inspect_stores\nactor\t2" })
        {
            WriteDictionary bad = record.Save();
            bad["Reports"] = invalid;
            Check(ResumeBrief(ReloadResume(bad), next) == before, "Malformed reports contaminated record");
        }
        WriteDictionary malformed = record.Save();
        malformed["PauseDate"] = "13/1990";
        Check(ResumeBrief(ReloadResume(malformed), next) == before, "Accepted invalid pause date");
        WriteDictionary partialRow = record.Save();
        partialRow.Remove("Reports");
        Check(ResumeBrief(ReloadResume(partialRow), next) == before, "Missing reports treated as empty");
        order.Actor = next;
        loaded.Record(order, Date(2), null);
        Check(!ResumeBrief(ReloadResume(loaded.Save()), next).Contains("resume\t"), "Rejected order retained pause");
    }
}
