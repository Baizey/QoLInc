using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using QoLInc;
using Map = System.Collections.Generic.Dictionary<string, object>;

internal static class NativeTests
{
    private class Vault : ITokenVault
    {
        public string Value;
        public string Load() { return Value; }
        public bool Uncertain;
        public void Save(string value)
        {
            Value = value;
            if (Uncertain) throw new UnconfirmedVaultWrite();
        }
        public void Clear()
        {
            if (Uncertain) throw new Exception();
            Value = null;
        }
    }

    public static void Until(Func<bool> done)
    {
        for (int n = 0; n < 5000; n++)
        {
            if (done()) return;
            Thread.Sleep(2);
        }
        throw new Exception("Worker did not finish in the offline test");
    }

    private static void Account()
    {
        Vault vault = new Vault();
        int exchanges = 0, opened = 0;
        ManualResetEvent browser = new ManualResetEvent(false);
        CodexLogin.Post post = delegate {
            exchanges++;
            return Json.Write(Json.Obj("access_token", "session", "refresh_token", "renew", "expires_in", 3600));
        };
        CodexLogin.Browser login = delegate(Action<string> open, string url, string state, CancellationToken cancel) {
            open(url);
            browser.WaitOne(3000);
            return "code";
        };
        Action<string> show = delegate(string url) {
            if (!url.StartsWith("https://auth.openai.com/oauth/authorize?")) throw new Exception("Wrong sign-in site");
            opened++;
            browser.Set();
        };
        ChatAccount first = new ChatAccount(new CodexLogin(vault, post, login));
        first.Open();
        Until(delegate { first.Update(show); return !first.Busy; });
        if (first.Ready || exchanges != 0 || opened != 0) throw new Exception("Unexpected initial sign-in");
        first.Click();
        Until(delegate { first.Update(show); return !first.Busy; });
        if (!first.Ready || first.Link != null || vault.Value != "renew" || exchanges != 1 || opened != 1)
            throw new Exception("Sign-in did not persist");
        ChatAccount restart = new ChatAccount(new CodexLogin(vault, post, login));
        restart.Open();
        Until(delegate { restart.Update(show); return !restart.Busy; });
        if (!restart.Ready || !restart.Login.Persistent || opened != 1 || exchanges != 1)
            throw new Exception("Restore contacted the provider or required a browser");
        restart.Click();
        Until(delegate { restart.Update(show); return !restart.Busy; });
        if (restart.Ready || vault.Value != null) throw new Exception("Sign out did not clear the keyring");
        vault.Uncertain = true;
        restart.Click();
        Until(delegate { restart.Update(show); return !restart.Busy; });
        if (!restart.Ready || !restart.Login.RemovalPending || restart.RemovalFailed || restart.Message != null)
            throw new Exception("Unconfirmed save displayed a failed sign-out");
        restart.Click();
        Until(delegate { restart.Update(show); return !restart.Busy; });
        if (restart.Ready || !restart.RemovalFailed) throw new Exception("Missing retry after failed removal");
        vault.Uncertain = false;
        restart.Click();
        Until(delegate { restart.Update(show); return !restart.Busy; });
        if (restart.RemovalFailed || restart.Message != null || vault.Value != null) throw new Exception("Removal retry failed");
        browser.Close();
    }

    public static void Run()
    {
        foreach (string invalid in new string[] { "{\"a\":1,\"a\":2}", "01", "1.", "[] trailing", "false,", "[0,]", "1e9999" })
        {
            try { Json.Read(invalid); }
            catch (FormatException) { continue; }
            throw new Exception("Ambiguous tool JSON");
        }
        string unicode = "É\t\n\"🎙";
        if (Json.Text((Map)Json.Read(Json.Write(Json.Obj("name", unicode))), "name") != unicode)
            throw new Exception("Unicode JSON corrupted");
        Account();
        new IntrigueTests().NativeMeeting();
        new IntrigueTests().NativeSuccession();
        new IntrigueTests().NativeQueue();
        Console.WriteLine("Passed: native ChatGPT sign-in, secure restore, sign out, SSE, scoped decisions and rollover (offline doubles).");
    }
}

partial class IntrigueTests
{
    private static List<Map> Call(string name, Map args)
    {
        return new List<Map> { Json.Obj("type", "function_call", "name", name, "call_id", name, "arguments", Json.Write(args)) };
    }

    public void NativeQueue()
    {
        // One finishes while the rest are busy. Refill its slot immediately;
        // the last queued company gets priority after rollover.
        const int slots = CodexHttp.ConcurrentExecutives;
        for (uint id = 2; id < slots + 5; id++) Rival(id, 20);
        council.Start(game, Date(0));
        Meeting first = council.Pending;
        int started = 0, waiting = 0, next = 0, repeated = 0, promoted = 0, signalled = 0;
        uint queued = first.Participants.Last();
        uint acquired = first.Participants.Skip(slots + 1).First();
        CompleteTurn answer = delegate(string prompt, List<object> input, List<object> tools, CancellationToken cancel) {
            Map opening = (Map)Json.Read((string)((Map)input[0])["content"]);
            uint id = (uint)(long)((Map)opening["actor"])["id"];
            if ((string)opening["month"] == "01/1990")
            {
                if (Interlocked.Increment(ref started) > 1)
                {
                    cancel.Register(delegate {
                        if (Interlocked.Increment(ref signalled) == 1) throw new Exception("Synthetic callback failure");
                    });
                    Interlocked.Increment(ref waiting);
                    cancel.WaitHandle.WaitOne(9000);
                }
            }
            else
            {
                if (first.Completed.ContainsKey(id)) Interlocked.Increment(ref repeated);
                if (id == queued) Interlocked.Increment(ref promoted);
                Interlocked.Increment(ref next);
                cancel.WaitHandle.WaitOne(9000);
            }
            return Call("hold", Json.Obj("note", "OK", "strategy", "Build", "checkpoint", "June", "lessons", ""));
        };
        BoardSession session = new BoardSession(council, delegate { return answer; }, null);
        try
        {
            NativeTests.Until(delegate { session.Update(game, Date(0)); return waiting >= slots; });
            Check(started == slots + 1 && first.Completed.Count == 1, "Failed to refill one free slot or exceeded pool size");
            first.Actor(acquired).Company.TakeOver = Date(0);
            session.Update(game, Date(0));
            first.Actor(acquired).Company.TakeOver = null;
            Check(first.Completed[acquired].Status == "skipped" && started == slots + 1,
                "A full worker pool retained a queued takeover or dispatched it");
            session.Update(game, Date(1));
            Check(signalled == slots, "One failed cancellation stranded workers");
            Check(council.Pending.Actor(acquired) != null, "Cancelled takeover missed the fresh roster");
            NativeTests.Until(delegate { session.Update(game, Date(1)); return next >= slots; });
            Check(repeated == 0 && promoted == 1 && next == slots && council.History.Count == 1,
                "Queued and interrupted leaders lost priority");
        }
        finally { session.Stop(game, "Test"); }
    }

    public void NativeSuccession()
    {
        SimulatedCompany owner = Rival(2, 20, "Goofy");
        DistributionPlatform store = Store(owner, .15f, .22f);
        Start();
        Meeting january = council.Pending;
        int waiting = 0, cancelled = 0, fresh = 0, successorPrompts = 0;
        CompleteTurn answer = delegate(string prompt, List<object> input, List<object> tools, CancellationToken cancel) {
            Map opening = (Map)Json.Read((string)((Map)input[0])["content"]);
            Map actor = (Map)opening["actor"];
            Map args = Json.Obj("note", "OK", "strategy", "Build", "checkpoint", "June", "lessons", "");
            if ((string)opening["month"] == "01/1990")
            {
                if (input.Count == 1) return Call("inspect_stores", new Map());
                Interlocked.Increment(ref waiting);
                cancel.WaitHandle.WaitOne(5000);
                if (cancel.IsCancellationRequested) Interlocked.Increment(ref cancelled);
                args.Add("amount", 1400);
                return Call("cut", args);
            }
            if (prompt.StartsWith("Paranoid — ") && !prompt.Contains("Goofy — ")) Interlocked.Increment(ref successorPrompts);
            if ((string)actor["lead"] == "Successor" && (string)actor["memory"] == "" &&
                !opening.ContainsKey("resume") && opening["continuity"] == null) Interlocked.Increment(ref fresh);
            return Call("hold", args);
        };
        BoardSession session = new BoardSession(council, delegate { return answer; }, null);
        try
        {
            NativeTests.Until(delegate { session.Update(game, Date(0)); return waiting == 1; });
            owner.LeadDesigner = new Employee { Name = "Successor", Hired = Date(0), PersonalityTraits = new string[] { "Paranoid" } };
            NativeTests.Until(delegate { session.Update(game, Date(0)); return cancelled == 1 && council.Pending == null; });
            Check(january.Completed[owner.ID].Status == "skipped" && council.Enabled() && council.History.Count == 0,
                "Turnover replayed a cancelled turn or stopped the board");
            NativeTests.Until(delegate { session.Update(game, Date(1)); return council.Pending == null; });
            Check(fresh == 1 && successorPrompts == 1 && store.Changes == 0 && council.History.Count == 1 && council.History[0].Contains("Successor · Held"),
                "Worker reused the outgoing leader's briefing or order");
        }
        finally { session.Stop(game, "Test"); }
    }

    public void NativeMeeting()
    {
        SimulatedCompany owner = Rival(2, 20);
        DistributionPlatform store = Store(owner, .15f, .22f);
        Rival(3, 10);
        Rival(4, 10);
        Start();
        Meeting january = council.Pending;
        int blocked = 0, cancelled = 0, resumed = 0;
        CompleteTurn decide = delegate(string prompt, List<object> input, List<object> tools, CancellationToken cancel) {
            Map opening = (Map)Json.Read((string)((Map)input[0])["content"]);
            long id = (long)((Map)opening["actor"])["id"];
            Map args = Json.Obj("note", new string('x', 220), "strategy", "Improve", "checkpoint", "In June", "lessons", "");
            if ((string)opening["month"] == "01/1990")
            {
                if (id == 2) { args.Add("amount", 1400); return Call("cut", args); }
                if (id == 4) throw new Exception("private failure detail");
                if (input.Count == 1) return Call("inspect_stores", new Map());
                Interlocked.Increment(ref blocked);
                cancel.WaitHandle.WaitOne(5000);
                if (cancel.IsCancellationRequested) Interlocked.Increment(ref cancelled);
            }
            else if (id == 3 && Json.Write(opening["resume"]).Contains("Fresh storefront")) Interlocked.Increment(ref resumed);
            return Call("hold", args);
        };
        BoardSession session = new BoardSession(council, delegate { return decide; }, null);
        NativeTests.Until(delegate {
            session.Update(game, Date(0));
            return blocked == 1 && january.Completed.Count == 2;
        });
        Check(store.Changes == 1 && january.Completed[2].Note.Length == 140 && january.Completed[4].Status == "error" &&
            council.Enabled() && !String.Join("", council.History.ToArray()).Contains("private"), "Failed executive aborted others or leaked");
        store.Software.Name = "Fresh storefront";
        session.Update(game, Date(1));
        NativeTests.Until(delegate { session.Update(game, Date(1)); return council.Pending == null && cancelled == 1; });
        Check(resumed == 1 && council.Enabled() && council.History.Count == 5 && store.Changes == 1,
            "Rollover lost progress or replayed a decision");
        session.Update(game, Date(2));
        session.Stop(game, "Stopped");
        Check(!council.Enabled() && council.Pending == null && council.History.Count == 5, "Stop granted late work");
    }
}
