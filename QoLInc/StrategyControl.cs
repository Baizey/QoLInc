using System;
using System.IO;
using System.Reflection;
using Policy = System.Func<SimulatedCompany, SimulatedCompany.ProductPrototype, bool>;

namespace QoLInc
{
    // Keep Harmony out of the game loader's type scan and the mod directory.
    // Only the confirmed board loads the two embedded, locally built resources.
    internal static class StrategyControl
    {
        private delegate Action Installer(Policy policy, Func<NewStock, uint, bool> route, Func<Company, bool> participant);
        private static Installer install;

        private static Assembly Embedded(string name)
        {
            using (Stream stream = typeof(StrategyControl).Assembly.GetManifestResourceStream(name))
            using (BinaryReader reader = new BinaryReader(stream))
                return Assembly.Load(reader.ReadBytes(checked((int)stream.Length)));
        }

        public static Action Attach(Policy policy, Func<NewStock, uint, bool> route, Func<Company, bool> participant)
        {
            if (install == null)
            {
                // Avoid binding to a different mod's copy or loading a second
                // copy into this Mono domain with ambiguous assembly identity.
                foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
                    if (loaded.GetName().Name == "0Harmony") throw new NotSupportedException();
                Embedded("QoLInc.0Harmony.dll");
                Type type = Embedded("QoLInc.Strategy.dll").GetType("QoLInc.Patches.Strategy", true);
                install = (Installer)Delegate.CreateDelegate(typeof(Installer), type.GetMethod("Install"));
            }
            return install(policy, route, participant);
        }
    }
}
