using System;
using System.Collections.Generic;
using System.Text;

namespace QoLInc
{
    // Simulated firms have one real employee. FindNewLead updates the native
    // search cooldown, but can poach another rival if no free agent matches.
    // Only offer the exact first qualified free agent, even if a later one is cheaper.
    internal class Appointment : ExecutiveOrder
    {
        private readonly GameSettings game;
        private readonly Employee incumbent, candidate;
        private readonly float creativity, salary, cost;

        private Appointment(GameSettings game, SimulatedCompany company, Employee candidate) : base(company)
        {
            this.game = game;
            incumbent = company.LeadDesigner;
            this.candidate = candidate;
            creativity = candidate.Creativity;
            salary = candidate.GetMonthlySalary(null);
            cost = Cost();
        }

        private float Cost()
        {
            // RefreshUpfrontDemand mutates the employee. Preview its free-agent branch only.
            return candidate.GetDemandPrices(false) + (candidate.PreviousEmployment ? salary * 12f : 0f);
        }

        private static bool CanReplace(GameSettings game, SimulatedCompany company, Employee lead, SDateTime now)
        {
            return company.LeadDesigner == lead && lead.MyEmployer == company && !company.LeadBidHappening &&
                !game.MyCompany.LeadBidHappening && !lead.Retired && !lead.Dismissed &&
                !lead.HasDemanded(LeadDesignDemands.Demand.GoldenHandshake) &&
                SDateTime.GetMonths(lead.Hired, now) > (lead.Creativity >= .85f ? 24 : 6) &&
                company.ProjectQueue.Count == 0 && company.Releases.Count == 0;
        }

        // FindNewLead uses LookForEmployee(.85f, GetDistinctTypes(now), ...).
        // Mirror EvaluateCandidate before any money, dismissal or search side effect.
        private static Employee FirstQualified(MarketSimulation market, SimulatedCompany company, SDateTime now)
        {
            SoftwareType[] types = company.Type.GetDistinctTypes(now);
            if (types.Length == 0) return null;
            foreach (Employee free in market.FreeLeads)
            {
                if (free.GetAge(now) > Employee.RetirementAge - 2 || free.CreativityKnown < 1 || free.Creativity <= .85f) continue;
                bool qualified = true;
                foreach (SoftwareType type in types)
                {
                    float skill;
                    if (!free.LeadSpecializationFix.TryGetValue(type.Name, out skill) || skill < 1) { qualified = false; break; }
                }
                if (qualified) return free;
            }
            return null;
        }

        private bool Affordable()
        {
            return candidate.MyEmployer == null && !candidate.Retired && candidate.Creativity == creativity &&
                creativity > incumbent.Creativity && candidate.GetMonthlySalary(null) == salary && salary > 0 &&
                Cost() == cost && cost >= 0 && cost + salary <= Company.Money * .1 && Company.CanMakeTransaction(-(double)cost);
        }

        public static void Report(StringBuilder output, List<ExecutiveOrder> orders, GameSettings game,
            SimulatedCompany company, SDateTime now)
        {
            Employee lead = company.LeadDesigner;
            Meeting.Row(output, "staff", company.ID, lead.GetAgeFlat(now), lead.GetMonthlySalary(null), company.FocusLeft);
            if (!CanReplace(game, company, lead, now)) return;
            Employee free = FirstQualified(game.simulation, company, now);
            if (free == null) return;
            Appointment hire = new Appointment(game, company, free);
            if (!hire.Affordable()) return;
            orders.Add(hire);
            Meeting.Row(output, "candidate", company.ID, orders.Count, free.GetAgeFlat(now), hire.creativity, hire.salary, hire.cost);
        }

        public override bool Accepts(string kind, uint amount)
        {
            return kind == "appoint" && amount == 0;
        }

        public override string Execute(MarketSimulation market, SDateTime now, uint amount)
        {
            if (amount != 0 || market != game.simulation || market != MarketSimulation.Active ||
                !CanReplace(game, Company, incumbent, now) || FirstQualified(market, Company, now) != candidate || !Affordable()) return null;
            // Keep the search pool and budget unchanged between the check and
            // FindNewLead. Return the outgoing lead only after the new signing.
            Company.FindNewLead(now, false);
            incumbent.Dismiss(false);
            incumbent.CleanUp();
            incumbent.MyEmployer = null;
            if (incumbent.Creativity >= .85f) market.FreeLeads.Add(incumbent);
            return "Appointed " + Company.LeadDesigner.FullName;
        }
    }
}
