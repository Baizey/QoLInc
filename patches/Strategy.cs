using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using HarmonyLib;
using Policy = System.Func<SimulatedCompany, SimulatedCompany.ProductPrototype, bool>;

namespace QoLInc.Patches
{
    // Loaded only after Confirm. The outer assembly has no dependency on
    // Harmony, so the mod loader can enumerate its types without a resolver.
    public static partial class Strategy
    {
        private const string Owner = "Baizey.QoLInc.CorporateIntrigue";
        private static volatile Policy controls;
        private static readonly List<MethodInfo> installed = new List<MethodInfo>();
        private static readonly Harmony harmony = new Harmony(Owner);

        private static MethodInfo Target(string name, string expected)
        {
            return Target(typeof(SimulatedCompany), name, expected);
        }

        private static MethodInfo Target(Type type, string name, string expected, params Type[] signature)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic |
                BindingFlags.Public | BindingFlags.DeclaredOnly;
            MethodInfo target = signature.Length == 0 ? type.GetMethod(name, flags) :
                type.GetMethod(name, flags, null, signature, null);
            if (target == null) throw new NotSupportedException(name);
            using (SHA256 hash = SHA256.Create())
                if (BitConverter.ToString(hash.ComputeHash(target.GetMethodBody().GetILAsByteArray())).Replace("-", "") != expected)
                    throw new NotSupportedException(name);
            PatchesFor(target);
            return target;
        }

        private static void PatchesFor(MethodInfo method)
        {
            HarmonyLib.Patches patches = Harmony.GetPatchInfo(method);
            if (patches != null && patches.Owners.Count != 0) throw new NotSupportedException(method.Name);
        }

        private static void Transpile(MethodInfo method, string name)
        {
            installed.Add(method);
            harmony.Patch(method, null, null, new HarmonyMethod(typeof(Strategy), name));
        }

        public static Action Install(Policy policy, Func<NewStock, uint, bool> route, Func<Company, bool> participant)
        {
            if (policy == null || route == null || participant == null || installed.Count != 0)
                throw new InvalidOperationException();
            // Validate the entire set before changing anything. These are IL
            // fingerprints of the reviewed Steam build, not offsets to patch.
            MethodInfo[] methods = {
                Target("Simulate", "3BD671E66C25A8039FD01750DA54342F1CB5FC318F57FC5A25FE2BFF14953189"),
                Target("SimulateTechResearch", "F0D12BC7D0D41339622095D04E384EAF29E3DF1B4CBAE3D873659F59708CC89F"),
                Target("Marketing", "533CEFC9ABB7F8777E0CA3F5281B5D371CE34AA7DDFA80554B1A746A99342EAD"),
                Target("TradeStocks", "4ED9158C6D3D9F563DC97DC56A85C6A756C6E4E1BA8742A8D5F27511435683D7")
            };
            MethodInfo[] markets = {
                Target(typeof(MarketSimulation), "FindBuyer", "633FA1FAA5B3569F43A8CBB5645D8EF066EB0528E17A54343E7C5DAD3F154B7F",
                    typeof(NewStock), typeof(uint), typeof(SDateTime)),
                Target(typeof(MarketSimulation), "FindBuyers", "1B3470661156CDD461B43C3281B7F271F5FD6805EF7682884E4E150C03B0D6D3")
            };
            MethodInfo[] compulsory = {
                Target(typeof(Company), "TransferStock", "0F10B6A4B2AF050A21309BC51CC69D834DB8079820049E4D8C1E1216E8EAA177"),
                Target(typeof(BankruptcyHandler), "StockAction", "A678932CD1CF6FDED3062EEDA23745DD3B459D52368D418F5244EFD6B9807156")
            };
            MethodInfo[] buttons = {
                Target(typeof(StockButton), "BuySharesUI", "98A8AB829BD29FEB904E9CBB1F6EA5FCA6ECE5CEBD66F1B5C73D1E1742755CBF"),
                Target(typeof(StockButton), "BuyShares", "582DCDBCB4544FA9EA0F2629FD876E96FD3EE6A7417A3740AD5C3A68CBD8A0EC"),
                Target(typeof(GUIListView), "SellStock", "C95C15D67A4C3CE955D7D5081639E5C29A4D85551E56DD03880B0FAA2CCA22F8")
            };
            try
            {
                foreach (MethodInfo method in methods) Transpile(method, method.Name);
                foreach (MethodInfo method in markets) Transpile(method, "MatchBuyers");
                foreach (MethodInfo method in compulsory) Transpile(method, "ForcedSales");
                foreach (MethodInfo method in buttons)
                {
                    installed.Add(method);
                    string prefix = method.DeclaringType == typeof(StockButton) ? "StockOrder" : "SellBlock";
                    harmony.Patch(method, new HarmonyMethod(typeof(Strategy), prefix));
                }
                OptimizeActorScan();
                routeOrder = route;
                participates = participant;
                controls = policy;
                return Remove;
            }
            catch { Remove(); throw; }
        }

        private static void Remove()
        {
            // Even a failure during unpatch must leave every gate inert.
            controls = null;
            participates = null;
            routeOrder = null;
            for (int i = installed.Count - 1; i >= 0; i--)
            {
                try
                {
                    harmony.Unpatch(installed[i], HarmonyPatchType.All, Owner);
                    installed.RemoveAt(i);
                }
                catch (Exception) { }
            }
        }

        private static bool Managed(SimulatedCompany company)
        {
            return Authorized(company, null);
        }

        private static bool Authorized(SimulatedCompany company, SimulatedCompany.ProductPrototype start)
        {
            Policy check = controls;
            return check != null && check(company, start);
        }

        private static CodeInstruction Call(string name)
        {
            return new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(Strategy), name));
        }

        // The existing branch skips the decision when its condition is true.
        private static void SkipWhenManaged(List<CodeInstruction> code, int condition)
        {
            if (code[condition + 1].opcode != OpCodes.Brtrue && code[condition + 1].opcode != OpCodes.Brtrue_S)
                throw new NotSupportedException();
            code.InsertRange(condition + 1, new[] {
                new CodeInstruction(OpCodes.Ldarg_0), Call("Managed"), new CodeInstruction(OpCodes.Or)
            });
        }

        private static bool Autonomous(SimulatedCompany company)
        {
            return company.Autonomous && !Managed(company);
        }

        // Managed designs enter through ProjectQueue. After StartDev succeeds,
        // rejoin the ordinary launch side effects (work offers and fans) using
        // that prototype, its features and scheduled term. Do not duplicate
        // StartDev, run design RNG or make deals at order/preview time.
        private static void ContinueLaunch(List<CodeInstruction> code, ILGenerator generator)
        {
            Type prototype = typeof(SimulatedCompany.ProductPrototype);
            MethodInfo start = AccessTools.Method(prototype, "StartDev");
            FieldInfo features = AccessTools.Field(prototype, "Features");
            MethodInfo months = AccessTools.Method(typeof(SDateTime), "GetMonthsFlat", new[] { typeof(SDateTime), typeof(SDateTime) });
            int queued = code.FindIndex(c => c.Calls(start));
            int designed = code.FindLastIndex(c => c.Calls(start));
            if (queued < 0 || designed <= queued) throw new NotSupportedException();
            CodeInstruction project = code[code.FindIndex(c => c.LoadsField(features)) - 1];
            CodeInstruction design = code[designed - 4];
            CodeInstruction term = code[code.FindIndex(c => c.Calls(months)) + 1];
            MethodInfo ratio = AccessTools.Method(typeof(SoftwareType), "CodeArtRatio", new[] { typeof(IList<FeatureBase>) });
            CodeInstruction specs = code[code.FindIndex(c => c.Calls(ratio)) - 1];
            if (project.opcode != OpCodes.Ldloc_S || design.opcode != OpCodes.Ldloc_S ||
                specs.opcode != OpCodes.Ldloc_S || term.opcode != OpCodes.Stloc_S) throw new NotSupportedException();
            Label vanilla = generator.DefineLabel(), effects = generator.DefineLabel();
            code[queued + 1].labels.Add(vanilla);
            code[designed + 1].labels.Add(effects);
            code.InsertRange(queued + 1, new[] {
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldloc, project.operand),
                Call("Authorized"), new CodeInstruction(OpCodes.Brfalse, vanilla),
                new CodeInstruction(OpCodes.Ldloc, project.operand), new CodeInstruction(OpCodes.Stloc, design.operand),
                new CodeInstruction(OpCodes.Ldloc, project.operand), new CodeInstruction(OpCodes.Ldfld, features),
                new CodeInstruction(OpCodes.Stloc, specs.operand), new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Ldloc, project.operand),
                new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(prototype, "ReleaseDate")),
                new CodeInstruction(OpCodes.Call, months), new CodeInstruction(OpCodes.Stloc, term.operand),
                new CodeInstruction(OpCodes.Br, effects)
            });
        }

        private static IEnumerable<CodeInstruction> Simulate(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            MethodInfo autonomous = AccessTools.PropertyGetter(typeof(SimulatedCompany), "Autonomous");
            int gates = 0;
            foreach (CodeInstruction step in code)
                if (step.Calls(autonomous))
                {
                    // Only the two local decisions: start an add-on and design
                    // a new title. ProjectQueue, UpdateReleases and pay run on.
                    step.opcode = OpCodes.Call;
                    step.operand = AccessTools.DeclaredMethod(typeof(Strategy), "Autonomous");
                    gates++;
                }
            if (gates != 2) throw new NotSupportedException();
            // The last campaign guard skips voluntary incumbent replacement,
            // retaining retirement, vacancy filling and annual salary refresh.
            int lead = code.FindLastIndex(c => c.LoadsField(AccessTools.Field(typeof(SimulatedCompany), "CampaignProtected")));
            SkipWhenManaged(code, lead);
            // The first Day test guards the store's anniversary fee reset.
            int fee = code.FindIndex(c => c.LoadsField(AccessTools.Field(typeof(SDateTime), "Day")));
            SkipWhenManaged(code, fee);
            ContinueLaunch(code, generator);
            return code;
        }

        private static IEnumerable<CodeInstruction> SimulateTechResearch(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            // Only the second subsidiary test guards a NEW research project.
            // Leave all existing research, patent completion and cleanup intact.
            MethodInfo subsidiary = AccessTools.Method(typeof(Company), "IsSubsidiary", Type.EmptyTypes);
            int start = code.FindLastIndex(c => c.Calls(subsidiary));
            if (start <= code.FindIndex(c => c.Calls(subsidiary))) throw new NotSupportedException();
            SkipWhenManaged(code, start);
            return code;
        }

        private static int OwnCount(int count, SimulatedCompany company)
        {
            return Managed(company) ? 0 : count;
        }

        private static IEnumerable<CodeInstruction> Marketing(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            // Skip populating the marketing cache from our own catalogue. The
            // separate Publishing loops still service contracted campaigns.
            foreach (string field in new[] { "Products", "AddOns" })
            {
                FieldInfo items = AccessTools.Field(typeof(Company), field);
                int loop = code.FindLastIndex(c => c.LoadsField(items));
                if (loop < 0 || !code[loop + 1].Calls(AccessTools.PropertyGetter(items.FieldType, "Count")))
                    throw new NotSupportedException();
                code.InsertRange(loop + 2, new[] { new CodeInstruction(OpCodes.Ldarg_0), Call("OwnCount") });
            }
            return code;
        }

        private static SimulatedCompany Buyback(SimulatedCompany holder, SimulatedCompany issuer)
        {
            return holder != null && (Managed(holder) || Managed(issuer)) ? null : holder;
        }

        private static bool Accumulate(Company holder, SimulatedCompany buyer)
        {
            // A player can also be the selling shareholder. ForceBuyStocksFrom
            // is not consent for an executive to take their block.
            Func<Company, bool> check = participates;
            if (check != null && check(holder)) return false;
            if (holder is SimulatedCompany && (Managed((SimulatedCompany)holder) || Managed(buyer))) return false;
            return holder.CanTakeStockFrom();
        }

        private static double Gain(NewStock block, SimulatedCompany holder)
        {
            return Managed(holder) ? 0 : block.Change;
        }

        private static IEnumerable<CodeInstruction> TradeStocks(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            // Filter before quantities are consumed. Leave the investor path,
            // control resolution, distress financing and forced transfers alone.
            int sale = code.FindIndex(c => c.Calls(AccessTools.PropertyGetter(typeof(NewStock), "Change")));
            int purchase = code.FindLastIndex(c => c.Calls(AccessTools.Method(typeof(Company), "CanTakeStockFrom")));
            int buyback = code.FindIndex(c => c.opcode == OpCodes.Isinst && c.operand as Type == typeof(SimulatedCompany));
            if (buyback < 0 || purchase <= buyback || sale <= purchase) throw new NotSupportedException();
            code[sale] = Call("Gain");
            code.Insert(sale, new CodeInstruction(OpCodes.Ldarg_0));
            code[purchase] = Call("Accumulate");
            code.Insert(purchase, new CodeInstruction(OpCodes.Ldarg_0));
            code.InsertRange(buyback + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0), Call("Buyback") });
            return code;
        }
    }
}
