using System;
using System.Collections.Generic;
using System.Reflection;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QoLInc
{
    internal static class ExecutiveEconomics
    {
        public static double DisplayPrice(double dollars)
        {
            return Math.Round((double)(float)dollars, 2, MidpointRounding.AwayFromZero);
        }

        public static bool ChangesPrice(double current, uint cents)
        {
            double applied = DisplayPrice(cents / 100f);
            return Math.Round(applied * 100) == cents && DisplayPrice(current) != applied;
        }

        // Keep exact quote evidence and integer-cent validation internal. Every model-facing
        // release, including a resumed report, uses the same dollar amounts as its rivals.
        public static object ForModel(object value)
        {
            Map map = value as Map;
            if (map != null)
            {
                if (map.ContainsKey("price") && map.ContainsKey("minimum") && map.ContainsKey("maximum"))
                {
                    Map product = new Map(map);
                    product["price"] = DisplayPrice(Convert.ToDouble(map["price"]));
                    product.Remove("minimum");
                    product.Remove("maximum");
                    if (Convert.ToInt64(map["id"]) > 0)
                    {
                        product.Add("minPrice", Convert.ToDouble(map["minimum"]) / 100);
                        product.Add("maxPrice", Convert.ToDouble(map["maximum"]) / 100);
                    }
                    return product;
                }
                Map copy = new Map();
                foreach (var pair in map) copy.Add(pair.Key, ForModel(pair.Value));
                return copy;
            }
            List<object> rows = value as List<object>;
            if (rows != null) return rows.ConvertAll<object>(ForModel);
            return value;
        }

        public static long? Units(SoftwareProduct product, SDateTime now, int monthsAgo)
        {
            // The game indexes sales by month since release. Unknown isn't zero.
            int index = SDateTime.GetMonthsFlat(product.Release, now) - monthsAgo;
            if (index < 0) return null;
            List<int> digital = product.GetUnitSales(true);
            if (digital == null || index >= digital.Count) return null;
            // Subscriptions store subscriber counts, not additional sales, in the second series.
            if (product.SubscriptionBased) return digital[index];
            List<int> physical = product.GetUnitSales(false);
            if (physical == null || index >= physical.Count) return null;
            return (long)digital[index] + physical[index];
        }

        // The native helper is read-only and returns one simulation day's charge.
        // If it isn't available, omit the estimate rather than replicating the game's formula.
        private static readonly MethodInfo Cost = typeof(SimulatedCompany).GetMethod("GetProductMonthlyCost",
            BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(SimulatedCompany.ProductPrototype) }, null);

        public static double? MonthlyCost(SimulatedCompany company, SimulatedCompany.ProductPrototype project)
        {
            if (Cost == null || Cost.ReturnType != typeof(double) || GameSettings.DaysPerMonth < 1 ||
                !project.DevStarted || project.Released || project.IsInDeal()) return null;
            try
            {
                double value = (double)Cost.Invoke(company, new object[] { project }) * GameSettings.DaysPerMonth;
                if (value >= 0 && !Double.IsInfinity(value)) return Math.Round(value);
            }
            catch (TargetInvocationException) { }
            catch (MemberAccessException) { }
            return null;
        }
    }
}
