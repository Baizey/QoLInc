using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;

// No Unity player, saves, real participants or network. Exercise the installed
// game code and embedded resources rather than linking against a spare Harmony.
class Smoke
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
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
        MethodInfo[] targets = {
            typeof(ActorManager).GetMethod("DoUpdate", Instance),
            typeof(SimulatedCompany).GetMethod("Simulate", Instance),
            typeof(SimulatedCompany).GetMethod("SimulateTechResearch", Instance),
            typeof(SimulatedCompany).GetMethod("Marketing", Instance),
            typeof(SimulatedCompany).GetMethod("TradeStocks", Instance),
            typeof(MarketSimulation).GetMethod("FindBuyer", new[] { typeof(NewStock), typeof(uint), typeof(SDateTime) }),
            typeof(MarketSimulation).GetMethod("FindBuyers", Instance),
            typeof(Company).GetMethod("TransferStock", Instance),
            typeof(BankruptcyHandler).GetMethod("StockAction", Static),
            typeof(StockButton).GetMethod("BuySharesUI", Static),
            typeof(StockButton).GetMethod("BuyShares", Static),
            typeof(GUIListView).GetMethod("SellStock", Static)
        };
        Check(get.Invoke(null, new object[] { typeof(Company).GetMethod("TradeStock", Instance) }) == null &&
            get.Invoke(null, new object[] { typeof(MarketSimulation).GetMethod("FindBuyer", new[] { typeof(IPDeal) }) }) == null,
            "Patched settlement or IP matching");
        foreach (MethodInfo method in targets)
        {
            object info = get.Invoke(null, new object[] { method });
            IEnumerable<string> owners = info == null ? new string[0] :
                (IEnumerable<string>)info.GetType().GetProperty("Owners").GetValue(info, null);
            Check(owners.Contains("Baizey.QoLInc.CorporateIntrigue") == active, method + " active=" + active);
        }
    }

    // Inspect the actual composed native body without statically linking Harmony
    // (the mod must still be discoverable before it loads its resources).
    static void CheckActorGuards(bool active)
    {
        Type processor = Find("0Harmony").GetType("HarmonyLib.PatchProcessor");
        MethodInfo read = processor.GetMethod("GetCurrentInstructions", new[] { typeof(MethodBase), typeof(int), typeof(ILGenerator) });
        var method = typeof(ActorManager).GetMethod("DoUpdate", Instance);
        var code = (System.Collections.IList)read.Invoke(null, new object[] { method, Int32.MaxValue, null });
        Type instruction = code[0].GetType();
        FieldInfo op = instruction.GetField("opcode"), operand = instruction.GetField("operand");
        int guards = 0;
        for (int i = 2; i < code.Count; i++)
        {
            ConstructorInfo ctor = operand.GetValue(code[i]) as ConstructorInfo;
            if (ctor == null || ctor.DeclaringType.DeclaringType != typeof(ActorManager) ||
                ctor.DeclaringType.GetField("actor", Instance) == null) continue;
            if ((OpCode)op.GetValue(code[i - 1]) == OpCodes.Brtrue_S &&
                (OpCode)op.GetValue(code[i - 2]) == OpCodes.Ldloc_S &&
                Equals(operand.GetValue(code[i - 2]), operand.GetValue(code[i + 1]))) guards++;
        }
        Check(guards == (active ? 2 : 0), "Missing or lingering actor allocation guards");
    }

    static Action OldConfirmation(NewStock stock, Company player)
    {
        Type type = typeof(StockButton).GetNestedType("<>c__DisplayClass24_0", BindingFlags.NonPublic);
        object dialog = Activator.CreateInstance(type, true);
        type.GetField("stock").SetValue(dialog, stock);
        type.GetField("shares").SetValue(dialog, 3u);
        type.GetField("player").SetValue(dialog, player);
        return (Action)Delegate.CreateDelegate(typeof(Action), dialog, type.GetMethod("<BuySharesUI>b__0", Instance));
    }

    static T Firm<T>(uint id, double money) where T : Company
    {
        T company = (T)Activator.CreateInstance(typeof(T), true);
        typeof(Company).GetField("ID").SetValue(company, id);
        typeof(Company).GetField("_money", Instance).SetValue(company, money);
        return company;
    }

    static NewStock Holding(Company issuer, Company holder, uint shares)
    {
        NewStock block = new NewStock(issuer, holder, shares, shares * 1000.0);
        issuer.NewStock.Add(block);
        holder.NewOwnedStock.Add(block);
        return block;
    }

    // Exercise native settlement, not just the guards. Give an incumbent and
    // the open market enough money to take the whole order without the patch.
    static void Market(bool active)
    {
        GameSettings game = GameSettings.Instance = Blank<GameSettings>();
        game.Insurance = Blank<InsuranceAccount>();
        game.Loans = new List<Loan>();
        game.PlayerPlots = new List<PlotArea>();
        game.Investments = new List<Investment>();
        MarketSimulation market = game.simulation = Blank<MarketSimulation>();
        market.PrivateInvestors = Firm<Company>(1, 0);
        market.PublicDomain = Blank<Company>();
        Company player = game.MyCompany = Firm<Company>(2, 10000000);
        player.Player = true;
        player.Shares = 10000;
        SimulatedCompany bidder = Firm<SimulatedCompany>(3, 1000000000);
        SimulatedCompany issuer = Firm<SimulatedCompany>(4, 10000000);
        issuer.Shares = 10000;
        market.Companies = new Dictionary<uint, SimulatedCompany> { { bidder.ID, bidder } };
        typeof(MarketSimulation).GetField("AllCompanyDict", Instance).SetValue(market,
            new Dictionary<uint, Company> { { player.ID, player }, { bidder.ID, bidder }, { issuer.ID, issuer } });
        NewStock incumbent = Holding(player, bidder, 500);
        CompanyDetailWindow window = Blank<CompanyDetailWindow>();
        window.company = player;
        window.SellStockSlider = Blank<UnityEngine.UI.Slider>();
        typeof(UnityEngine.UI.Slider).GetField("m_Value", Instance).SetValue(window.SellStockSlider, 10000f);
        window.SellStocks();
        Check(player.Money == 20000000 && player.Shares == 20000 && incumbent.Shares == (active ? 500 : 10500) &&
            (!active || player.NewStock.Any(s => s.Buyer == market.PrivateInvestors && s.Shares == 10000)), "Placement");

        NewStock rival = Holding(issuer, bidder, 500), sale = Holding(issuer, player, 500);
        market.FindBuyer(sale, 100, default(SDateTime));
        Check(player.Money == 20100000 && sale.Shares == 400 && rival.Shares == (active ? 500 : 600) &&
            (!active || issuer.NewStock.Any(s => s.Buyer == market.PrivateInvestors && s.Shares == 100)), "Resale");
        if (active)
        {
            typeof(BankruptcyHandler).GetMethod("StockAction", Static).Invoke(null, new object[] { 1000.0 });
            Check(rival.Shares == 501, "Bankruptcy sale filtered");
            market.FindBuyer(sale, 1, default(SDateTime));
            Check(rival.Shares == 501 && sale.Shares == 398, "Forced exemption leaked");
            typeof(Company).GetMethod("ClearStock", Instance).Invoke(player, new object[] { default(SDateTime) });
            Check(rival.Shares == 899 && sale.Shares == 0, "Compulsory disposal filtered");
            Negotiate(game, issuer, bidder, rival);
        }
        GameSettings.Instance = null;
    }

    static object Invoke(object target, string name, params object[] args)
    {
        return target.GetType().GetMethod(name, Instance).Invoke(target, args);
    }

    static void Negotiate(GameSettings game, SimulatedCompany issuer, SimulatedCompany holder, NewStock block)
    {
        UnityEngine.Debug.unityLogger.logEnabled = false;
        MarketSimulation market = game.simulation;
        Company player = game.MyCompany;
        market.Companies.Add(issuer.ID, issuer);
        typeof(MarketSimulation).GetField("SimulateCompanies").SetValue(market, true);
        foreach (Company party in new Company[] { player, issuer, holder })
        {
            typeof(Company).GetField("Name").SetValue(party, "Firm " + party.ID);
            if (party == player) continue;
            typeof(SimulatedCompany).GetField("_autonomous", Instance).SetValue(party, true);
            ((SimulatedCompany)party).LeadDesigner = Blank<Employee>();
        }
        object council = Activator.CreateInstance(Find("QoLInc").GetType("QoLInc.RivalCouncil"), true);
        council.GetType().GetField("enabled", Instance).SetValue(council, true);
        object desk = council.GetType().GetField("Shares").GetValue(council);
        Invoke(desk, "Start", game);
        SDateTime now = default(SDateTime);
        // Blank Unity objects compare equal to null. Only the liveness check
        // runs here; no engine functions are called with this fixture.
        typeof(UnityEngine.Object).GetField("m_CachedPtr", Instance).SetValue(game, new IntPtr(1));
        var quotes = (System.Collections.IList)Invoke(desk, "PlayerQuotes", game, now, true);
        object quote = quotes.Cast<object>().Single(q => q.GetType().GetField("Block").GetValue(q) == block);
        double cash = player.Money, proceeds = holder.Money;
        uint held = block.Shares;
        Check(Invoke(desk, "Propose", game, now, player, quote, 13u, 11999u) != null &&
            player.Money == cash && block.Shares == held, "Cash or stock moved on proposal");
        object first = ((System.Collections.IList)Invoke(desk, "Pending", holder))[0];
        Check(Invoke(desk, "Reply", game, now, holder, first, "counter", 12345u) != null &&
            Invoke(desk, "Reply", game, now, holder, first, "accept", 0u) == null, "Superseded bid");
        object counter = ((System.Collections.IList)Invoke(desk, "Pending", player))[0];
        Check(Invoke(desk, "Reply", game, now, player, counter, "accept", 0u) != null &&
            player.Money == cash - 12345 && holder.Money == proceeds + 12345 && block.Shares == held - 13 &&
            issuer.NewStock.Any(s => s.Buyer == player && s.Shares == 13) &&
            Invoke(desk, "Reply", game, now, player, counter, "accept", 0u) == null, "Negotiated native settlement");
        WriteDictionary root = new WriteDictionary();
        Invoke(desk, "Save", root);
        byte[] bytes = AltSerialize.Serializer.Serialize(new[] { root }, false);
        Invoke(desk, "Load", ((WriteDictionary[])AltSerialize.Serializer.Deserialize(bytes, 0))[0]);
        Check(((List<string>)Invoke(desk, "Recent", holder)).Single().Contains("12,345"), "Trade history round trip");
    }

    static Actor Commuter()
    {
        Actor actor = Blank<Actor>();
        typeof(Writeable).GetField("_isGOActive", Instance).SetValue(actor, true);
        typeof(Actor).GetField("_employee", Instance).SetValue(actor, Blank<Employee>());
        return actor;
    }

    static void CheckRoster()
    {
        UnityEngine.Debug.unityLogger.logEnabled = false;
        ActorManager manager = new ActorManager();
        TimeOfDay.Instance = Blank<TimeOfDay>();
        RoadManager.Instance = Blank<RoadManager>();
        CarScript car = Blank<CarScript>();
        CarSpawn seat = Blank<CarSpawn>();
        car.SpawnPoints = new[] { seat };
        RoadManager.Instance.Cars = new List<CarScript> { car };
        Actor first = Commuter(), second = Commuter(), third = Commuter(), fourth = Commuter();
        seat.Occupants = new HashSet<Actor> { first, fourth };
        manager.Actors.OnChange = manager.Staff.OnChange = null;
        manager.Actors.Add(first);
        manager.Actors.Add(second);
        manager.Staff.Add(third);
        manager.Staff.Add(fourth);
        manager.DoUpdate();
        Check(!manager.GetArriveTime(first).HasValue && manager.GetArriveTime(second).HasValue &&
            manager.GetArriveTime(third).HasValue && !manager.GetArriveTime(fourth).HasValue, "Car occupancy changed");
        RoadManager.Instance = null;
        TimeOfDay.Instance = null;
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
            Company local = Blank<Company>();
            local.ForceBuyStocksFrom = true;
            local.Player = local.LocalPlayer = true;
            NewStock block = new NewStock { Buyer = firm, Seller = other, Shares = 17 };
            Action confirm = OldConfirmation(block, local);
            Action<NewStock> sell = (Action<NewStock>)Delegate.CreateDelegate(typeof(Action<NewStock>),
                typeof(GUIListView).GetMethod("SellStock", Static));
            List<uint> orders = new List<uint>();
            bool authorized = true;
            Func<NewStock, uint, bool> route = delegate(NewStock stock, uint amount) {
                if (!authorized || stock != block) return false;
                orders.Add(amount);
                return true;
            };
            Func<Company, bool> participant = delegate(Company company) {
                return authorized && (company.IsLocalPlayer || company == firm);
            };
            object[] callbacks = { policy, route, participant };
            if (args.Length != 0)
            {
                using (BinaryReader reader = new BinaryReader(mod.GetManifestResourceStream("QoLInc.0Harmony.dll")))
                    Assembly.Load(reader.ReadBytes((int)reader.BaseStream.Length));
                try { attach.Invoke(null, callbacks); throw new Exception("Ignored existing Harmony"); }
                catch (TargetInvocationException e) { Check(e.InnerException is NotSupportedException, "Wrong conflict"); }
                Check(Find("QoLInc.Strategy") == null && checks == 0, "Partial activation on conflict");
                Console.WriteLine("Passed: refused conflicting Harmony before patching.");
                return 0;
            }
            CheckRoster();
            for (int cycle = 0; cycle < 2; cycle++)
            {
                Action stop = (Action)attach.Invoke(null, callbacks);
                CheckPatches(true);
                CheckActorGuards(true);
                CheckRoster();
                try { attach.Invoke(null, callbacks); throw new Exception("Double activation"); }
                catch (TargetInvocationException e) { Check(e.InnerException is InvalidOperationException, "Wrong failure"); }
                Check(!(bool)Gate("Autonomous", firm) && firm.Autonomous, "Changed saved autonomy");
                Check((int)Gate("OwnCount", 4, firm) == 0 && (int)Gate("OwnCount", 4, other) == 4, "Campaign filter");
                Check(Gate("Buyback", firm, other) == null && Gate("Buyback", other, firm) == null, "Company buyback");
                Check(!(bool)Gate("Accumulate", other, firm) && !(bool)Gate("Accumulate", firm, other) &&
                    !(bool)Gate("Accumulate", local, firm) && (bool)Gate("Accumulate", investors, firm), "Private investors or company sale");
                MethodInfo research = typeof(SimulatedCompany).GetMethod("SimulateTechResearch", Instance);
                checks = 0;
                Check((bool)research.Invoke(firm, new object[] { default(SDateTime), new HashSet<string>() }) &&
                    checks == 1 && firm.SpecResearch == null, "Native research gate failed");
                orders.Clear();
                StockButton.BuySharesUI(block, 7);
                confirm();
                block.Buyer = local;
                StockButton.BuySharesUI(block, 4);
                sell(block);
                block.Buyer = firm;
                Check(orders.SequenceEqual(new uint[] { 7, 3, 4, 17 }) && block.Shares == 17, "Stock UI routing");
                Check((bool)Gate("StockOrder", new NewStock { Buyer = investors }, 1u), "Private order blocked");
                Check(Gate("AutoBuyer", firm, other) == null && Gate("AutoBuyer", other, block) == null &&
                    Gate("AutoBuyer", other, other) == other, "Participant filter");
                Market(true);
                authorized = false;
                Check((bool)Gate("StockOrder", block, 2u), "Unauthorized order redirected");
                Market(false);
                authorized = true;
                stop();
                CheckPatches(false);
                CheckActorGuards(false);
                CheckRoster();
                Check((bool)Gate("StockOrder", block, 2u) && Gate("AutoBuyer", other, block) == other,
                    "Market callbacks survived Stop");
                Market(false);
                Check((bool)Gate("Autonomous", firm) && (int)Gate("OwnCount", 4, firm) == 4 &&
                    (bool)Gate("Accumulate", other, firm), "Control survived Stop");
            }
            Console.WriteLine("Passed: bundled Mono discovery, startup binding, actor allocations and car occupancy, strategy guards, stock UI, negotiated/private/compulsory transfers, saved outcomes, real research and two patch cycles.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
