using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace QoLInc.Patches
{
    public static partial class Strategy
    {
        private static volatile Func<NewStock, uint, bool> routeOrder;
        private static volatile Func<Company, bool> participates;
        [ThreadStatic] private static NewStock forcedBlock;

        // BuySharesUI also handles partial sales. BuyShares is the common
        // continuation for confirmations that were already open at consent.
        private static bool StockOrder(NewStock stock, uint shares)
        {
            Func<NewStock, uint, bool> route = routeOrder;
            return route == null || stock == null || shares == 0 || !route(stock, shares);
        }

        private static bool SellBlock(NewStock stock)
        {
            return stock == null || StockOrder(stock, stock.Shares);
        }

        // For a placement the issuer offers new shares; for a resale it is
        // the existing holder (NewStock.Buyer), not the issuer, who sells.
        private static SimulatedCompany AutoBuyer(SimulatedCompany buyer, object offer)
        {
            Func<Company, bool> check = participates;
            if (buyer == null || check == null || Object.ReferenceEquals(offer, forcedBlock)) return buyer;
            NewStock block = offer as NewStock;
            Company seller = block == null ? (Company)offer : block.Buyer;
            return check(seller) || check(buyer) ? null : buyer;
        }

        private static bool SkipBuyer(SimulatedCompany buyer, object offer)
        {
            return buyer.IsSubsidiary() || AutoBuyer(buyer, offer) == null;
        }

        private static IEnumerable<CodeInstruction> MatchBuyers(IEnumerable<CodeInstruction> instructions)
        {
            // Both stock overloads try other shareholders, then the wider
            // market. Reject candidates before computing/subtracting shares;
            // leave notifications, private fallback and market events native.
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            MethodInfo subsidiary = AccessTools.Method(typeof(Company), "IsSubsidiary", Type.EmptyTypes);
            int holder = code.FindIndex(c => c.opcode == OpCodes.Isinst && c.operand as Type == typeof(SimulatedCompany));
            int market = code.FindIndex(c => c.Calls(subsidiary));
            if (holder < 0 || market <= holder || code[holder + 1].opcode != OpCodes.Dup ||
                (code[market + 1].opcode != OpCodes.Brtrue && code[market + 1].opcode != OpCodes.Brtrue_S))
                throw new NotSupportedException();
            code[market] = Call("SkipBuyer");
            code.Insert(market, new CodeInstruction(OpCodes.Ldarg_1));
            code.InsertRange(holder + 1, new[] { new CodeInstruction(OpCodes.Ldarg_1), Call("AutoBuyer") });
            return code;
        }

        // Bankruptcy and takeover/cleanup can liquidate the very same block
        // as a voluntary sale. Exempt only their FindBuyer calls, not every
        // sale made during the enclosing operation or by a distressed firm.
        private static void ForcedSale(MarketSimulation market, NewStock block, uint shares, SDateTime time)
        {
            NewStock previous = forcedBlock;
            forcedBlock = block;
            try { market.FindBuyer(block, shares, time); }
            finally { forcedBlock = previous; }
        }

        private static IEnumerable<CodeInstruction> ForcedSales(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            MethodInfo sale = AccessTools.Method(typeof(MarketSimulation), "FindBuyer",
                new[] { typeof(NewStock), typeof(uint), typeof(SDateTime) });
            int calls = 0;
            foreach (CodeInstruction step in code)
                if (step.Calls(sale))
                {
                    step.opcode = OpCodes.Call;
                    step.operand = AccessTools.DeclaredMethod(typeof(Strategy), "ForcedSale");
                    calls++;
                }
            if (calls != (original.DeclaringType == typeof(Company) ? 2 : 1)) throw new NotSupportedException();
            return code;
        }
    }
}
