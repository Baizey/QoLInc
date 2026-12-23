using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace QoLInc.Patches
{
    public static partial class Strategy
    {
        // Optional: a different actor scheduler must never prevent meetings.
        private static void OptimizeActorScan()
        {
            MethodInfo update = null;
            try
            {
                update = Target(typeof(ActorManager), "DoUpdate", "98E52BFD0B4F51F2232CE2F140EDF0FE2D6DEFFBD5770967B64AF049932D05ED");
                if (!update.GetMethodBody().InitLocals) return;
                MethodInfo any = Target(typeof(Utilities), "Any", "E91DC863A664E1BFCACBE4D2325570CEBD9A44AAAA167D85C094303ED532DF74");
                PatchesFor(any.MakeGenericMethod(typeof(CarScript)));
                Transpile(update, "ActorScan");
            }
            catch (Exception)
            {
                // Even a failed emit can leave registration behind. If cleanup
                // itself fails, let Install roll back all our hooks as usual.
                if (update == null || !installed.Contains(update)) return;
                harmony.Unpatch(update, HarmonyPatchType.Transpiler, Owner);
                installed.Remove(update);
            }
        }

        // The compiler allocates an actor capture before even checking whether
        // each employee/staff member is active. The only consumers are direct
        // field reads and synchronous Utilities.Any(car => car.ContainsOccupant(actor)).
        // Reuse each loop's own zero-initialized local, never across calls. Keep
        // the actor assignment, checks, delegate and scheduling completely intact.
        private static IEnumerable<CodeInstruction> ActorScan(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = new List<CodeInstruction>(instructions);
            foreach (string name in new[] { "<>c__DisplayClass28_2", "<>c__DisplayClass28_3" })
            {
                Type capture = typeof(ActorManager).GetNestedType(name, BindingFlags.NonPublic);
                int i = code.FindIndex(c => c.opcode == OpCodes.Newobj && ((ConstructorInfo)c.operand).DeclaringType == capture);
                if (i < 0 || code[i].blocks.Count != 0 || !code[i + 1].IsStloc() || !code[i + 2].IsLdloc() ||
                    !Equals(code[i + 1].operand, code[i + 2].operand)) throw new NotSupportedException(name);
                Label ready = generator.DefineLabel();
                code[i + 2].labels.Add(ready);
                CodeInstruction load = code[i + 2].Clone().MoveLabelsFrom(code[i]);
                code.InsertRange(i, new[] { load, new CodeInstruction(OpCodes.Brtrue_S, ready) });
            }
            return code;
        }
    }
}
