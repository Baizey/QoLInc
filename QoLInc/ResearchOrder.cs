using System;
using System.Collections.Generic;
using System.Text;

namespace QoLInc
{
    internal class ResearchOrder : ExecutiveOrder
    {
        private readonly GameSettings game;
        private readonly SimulatedCompany.TechResearch previous;
        private readonly string spec, previousSpec;
        private readonly int year, latest, duration, previousYear, previousETA;
        private readonly float payroll;

        private ResearchOrder(GameSettings game, SimulatedCompany company, string spec, int latest, SDateTime now)
            : base(company)
        {
            this.game = game;
            this.spec = spec;
            this.latest = latest;
            year = now.Year;
            previous = company.SpecResearch;
            if (previous != null)
            {
                previousSpec = previous.Spec;
                previousYear = previous.Year;
                previousETA = previous.ETA.ToInt();
            }
            int months = Months(game.simulation, spec);
            duration = Duration(company, months);
            payroll = Wages(months);
        }

        private static int Months(MarketSimulation market, string field)
        {
            return (int)Math.Ceiling(market.GetTechMonths(field));
        }

        private static float Wages(int months)
        {
            return Employee.AverageWage * GameData.GetOptimalEmployees(months);
        }

        // Same difficulty and business-savvy interpolation as SimulateTechResearch.
        // PayExpenses bills the researchers; completion and patents stay native.
        private static int Duration(SimulatedCompany company, int months)
        {
            float effort = GameData.ProjectDevTimeGeneric(months);
            float difficulty = DifficultyValues.Difficulty.ResearchAggressiveness;
            float slow = Utilities.MapRange(difficulty, 0f, 1f, effort + 6f, effort * .4f, false);
            float fast = effort * Utilities.MapRange(difficulty, 0f, 1f, .75f, .2f, false);
            return Math.Max(1, (int)Math.Ceiling(slow + (fast - slow) * Math.Max(0f, Math.Min(1f, company.BusinessSavy))));
        }

        private static Dictionary<string, int> Options(GameSettings game, SimulatedCompany company, SDateTime now)
        {
            Dictionary<string, int> options = new Dictionary<string, int>();
            SimulatedCompany.TechResearch current = company.SpecResearch;
            if (now.Day != 0 || company.IsSubsidiary() || (current != null && (current.Patent != null || !(current.ETA > now))))
                return options;
            MarketSimulation market = game.simulation;
            HashSet<string> unlocked = new HashSet<string>(game.GetUnlockedSpecializations(Employee.EmployeeRole.Designer));
            foreach (SoftwareType type in company.Type.GetDistinctTypes(now))
                foreach (FeatureBase feature in type.Features.Values)
                {
                    string field = feature.Spec;
                    List<TechLevel> levels;
                    if (String.IsNullOrEmpty(field) || !unlocked.Remove(field) || (current != null && current.Spec == field) ||
                        !market.TechComplexity.ContainsKey(field) || !market.TechLevels.TryGetValue(field, out levels) ||
                        levels.Count == 0 || market.GetAIResearching(field) >= 4) continue;
                    int last = levels[levels.Count - 1].Year;
                    if (last < now.Year && company.GetLocalLatestResearch(field, 0) < now.Year) options.Add(field, last);
                }
            return options;
        }

        public static void Report(StringBuilder output, List<ExecutiveOrder> orders, GameSettings game,
            SimulatedCompany company, SDateTime now)
        {
            SimulatedCompany.TechResearch current = company.SpecResearch;
            if (current != null)
                Meeting.Row(output, "research", company.ID, 0, Meeting.Encode(current.Spec), now.RealYear - now.Year + current.Year,
                    Meeting.Encode(Operations.Date(current.ETA)), current.Patent == null ? 0 : 1, Wages(Months(game.simulation, current.Spec)));
            foreach (KeyValuePair<string, int> option in Options(game, company, now))
            {
                ResearchOrder order = new ResearchOrder(game, company, option.Key, option.Value, now);
                if (!(order.payroll > 0 && order.payroll <= company.Money)) continue;
                orders.Add(order);
                Meeting.Row(output, "research", company.ID, orders.Count, Meeting.Encode(option.Key), now.RealYear,
                    Meeting.Encode(Operations.Date(now + order.duration)), 0, order.payroll);
            }
        }

        public override bool Accepts(string kind, uint amount)
        {
            return kind == "research" && amount == 0;
        }

        public override string Execute(MarketSimulation market, SDateTime now, uint amount)
        {
            int last;
            if (amount != 0 || game.simulation != market || now.Year != year || previous != Company.SpecResearch ||
                (previous != null && (previous.Spec != previousSpec || previous.Year != previousYear || previous.ETA.ToInt() != previousETA)) ||
                !Options(game, Company, now).TryGetValue(spec, out last) || last != latest) return null;
            int months = Months(market, spec);
            if (Wages(months) != payroll || payroll > Company.Money || Duration(Company, months) != duration) return null;
            Company.SpecResearch = new SimulatedCompany.TechResearch(spec, now + duration, year);
            return (previous == null ? "Researching " : "Switched from " + previousSpec + " to ") + spec + " " + now.RealYear;
        }
    }
}
