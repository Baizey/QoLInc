using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;

// No Unity player, saves, real participants or network. Exercise the installed
// game code and embedded resources rather than linking against a spare Harmony.
class Smoke
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new Exception(detail);
    }

    static Assembly Find(string name)
    {
        return AppDomain.CurrentDomain.GetAssemblies().SingleOrDefault(a => a.GetName().Name == name);
    }

    static T Blank<T>() { return (T)FormatterServices.GetUninitializedObject(typeof(T)); }

    static object Gate(string name, params object[] args)
    {
        Type patches = Find("QoLInc.Strategy").GetType("QoLInc.Patches.Strategy");
        return patches.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, args);
    }

    static void CheckPatches(bool active)
    {
        Type harmony = Find("0Harmony").GetType("HarmonyLib.Harmony");
        MethodInfo get = harmony.GetMethod("GetPatchInfo");
        foreach (string method in new[] { "Simulate", "SimulateTechResearch", "Marketing", "TradeStocks" })
        {
            object info = get.Invoke(null, new object[] { typeof(SimulatedCompany).GetMethod(method, Instance) });
            IEnumerable<string> owners = info == null ? new string[0] :
                (IEnumerable<string>)info.GetType().GetProperty("Owners").GetValue(info, null);
            Check(owners.Contains("Baizey.QoLInc.CorporateIntrigue") == active, method + " active=" + active);
        }
    }

    static int Main(string[] args)
    {
        try
        {
            Assembly mod = Assembly.Load(File.ReadAllBytes("QoLInc.dll"));
            Check(mod.GetTypes().Length > 0 && Find("0Harmony") == null && Find("QoLInc.Strategy") == null,
                "Mod discovery loaded patches");
            Check((bool)mod.GetType("QoLInc.DevelopmentOrder").GetProperty("FirstLaunchAvailable").GetValue(null, null),
                "Startup limiter not bound");
            MethodInfo attach = mod.GetType("QoLInc.StrategyControl").GetMethod("Attach");
            SimulatedCompany firm = Blank<SimulatedCompany>(), other = Blank<SimulatedCompany>();
            typeof(SimulatedCompany).GetField("_autonomous", Instance).SetValue(firm, true);
            Company investors = Blank<Company>();
            investors.ForceBuyStocksFrom = true;
            int checks = 0;
            Func<SimulatedCompany, SimulatedCompany.ProductPrototype, bool> policy =
                delegate(SimulatedCompany c, SimulatedCompany.ProductPrototype start) { checks++; return c == firm && start == null; };
            if (args.Length != 0)
            {
                using (BinaryReader reader = new BinaryReader(mod.GetManifestResourceStream("QoLInc.0Harmony.dll")))
                    Assembly.Load(reader.ReadBytes((int)reader.BaseStream.Length));
                try { attach.Invoke(null, new object[] { policy }); throw new Exception("Ignored existing Harmony"); }
                catch (TargetInvocationException e) { Check(e.InnerException is NotSupportedException, "Wrong conflict"); }
                Check(Find("QoLInc.Strategy") == null && checks == 0, "Partial activation on conflict");
                Console.WriteLine("Passed: refused conflicting Harmony before patching.");
                return 0;
            }
            for (int cycle = 0; cycle < 2; cycle++)
            {
                Action stop = (Action)attach.Invoke(null, new object[] { policy });
                CheckPatches(true);
                try { attach.Invoke(null, new object[] { policy }); throw new Exception("Double activation"); }
                catch (TargetInvocationException e) { Check(e.InnerException is InvalidOperationException, "Wrong failure"); }
                Check(!(bool)Gate("Autonomous", firm) && firm.Autonomous, "Changed saved autonomy");
                Check((int)Gate("OwnCount", 4, firm) == 0 && (int)Gate("OwnCount", 4, other) == 4, "Campaign filter");
                Check(Gate("Buyback", firm, other) == null && Gate("Buyback", other, firm) == null, "Company buyback");
                Check(!(bool)Gate("Accumulate", other, firm) && !(bool)Gate("Accumulate", firm, other) &&
                    (bool)Gate("Accumulate", investors, firm), "Private investors or company sale");
                MethodInfo research = typeof(SimulatedCompany).GetMethod("SimulateTechResearch", Instance);
                checks = 0;
                Check((bool)research.Invoke(firm, new object[] { default(SDateTime), new HashSet<string>() }) &&
                    checks == 1 && firm.SpecResearch == null, "Native research gate failed");
                stop();
                CheckPatches(false);
                Check((bool)Gate("Autonomous", firm) && (int)Gate("OwnCount", 4, firm) == 4 &&
                    (bool)Gate("Accumulate", other, firm), "Control survived Stop");
            }
            Console.WriteLine("Passed: bundled Mono discovery, startup binding, strategy guards, investor bypass, real research and two patch cycles.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
