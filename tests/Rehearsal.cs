using System;
using System.Collections.Generic;
using QoLInc;

partial class IntrigueTests
{
    public static void Rehearse()
    {
        new IntrigueTests().Boardroom(Environment.GetEnvironmentVariable("QOLINC_SCRIPTED") == "1");
    }

    // Synthetic closed months, not Software Inc.'s economy. Let the next meeting
    // see changes in fees, prices and promotion as well as a moving baseline.
    static void CloseBooks(SimulatedCompany firm, string category, float income, float payroll)
    {
        if (!firm.Cashflow.ContainsKey(category))
        {
            firm.Cashflow[category] = new List<float>();
            firm.Cashflow["Salaries"] = new List<float>();
        }
        firm.Cashflow[category].Add(income);
        firm.Cashflow["Salaries"].Add(-payroll);
        firm.Money += income - payroll;
    }

    void Boardroom(bool scripted)
    {
        SimulatedCompany retailer = Rival(2, 12, "Stubborn", "Cocky");
        retailer.Name = "Quay";
        retailer.LeadDesigner.Name = "Sam West";
        retailer.BusinessSavy = .85f;
        DistributionPlatform shop = Store(retailer, .15f, .4f);
        DistributionPlatform competitor = Store(game.MyCompany, .16f, .6f);
        SimulatedCompany studio = Rival(3, 6, "Creative");
        studio.Name = "Tandem Audio";
        studio.LeadDesigner.Name = "Jo Reed";
        studio.LeadDesigner.Creativity = .9f;
        SoftwareProduct echo = Catalog(studio);
        Unlock(studio, echo.Type);
        council.Selected.Add(retailer, retailer.LeadDesigner);
        council.Selected.Add(studio, studio.LeadDesigner);

        // The Node rehearsal exchanges one line per request or acknowledgement.
        for (int month = 0; month < 12; month++)
        {
            string greeting = Console.ReadLine();
            if (greeting == null) return;
            string session = greeting.Split(':')[0];
            SDateTime now = Date(month);
            if (month == 0) council.Start(game, now);
            else council.Begin(game, now);
            Check(council.Pending != null, council.Status);
            Console.WriteLine(RequestLine(session, council.Pending));
            string reply = Console.ReadLine();
            if (reply == null) return;
            // Another writer moves the fee after the February snapshot. Only
            // the scripted run deliberately invalidates an executive's order.
            if (scripted && month == 1) shop.SetCut(.145f, false);
            string receipt = ApplyReply(council, now, session, reply);
            Check(council.History.Count == 2 * (month + 1), council.Status);
            Console.WriteLine(greeting.EndsWith(":record") ? receipt : "idle");
            if (reply.Contains(":last:") || !council.Enabled()) return;

            shop.MarketShare += .01f * Math.Sign(competitor.Cut - shop.Cut);
            competitor.MarketShare = 1 - shop.MarketShare;
            CloseBooks(retailer, "Distribution", (float)Math.Round(2000000 * shop.MarketShare * shop.Cut), 85000);
            echo.Awareness += echo.Marketing;
            echo.Marketing = 0;
            int units = 1500 + 100 * month + (int)(10 * (100 - echo.Price + echo.Awareness));
            echo.Userbase += units;
            echo.UnitSum += (uint)units;
            studio.Fans += (uint)(units / 10);
            CloseBooks(studio, "Sales", units * echo.Price, studio.SpecResearch == null ? 110000 : 140000);
            if (studio.SpecResearch != null && !(studio.SpecResearch.ETA > Date(month + 1)))
            {
                game.simulation.TechLevels[studio.SpecResearch.Spec].Add(new TechLevel { Year = studio.SpecResearch.Year });
                studio.SpecResearch = null;
            }
        }
    }
}
