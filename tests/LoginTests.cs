using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using QoLInc;
using Map = System.Collections.Generic.Dictionary<string, object>;

internal static class LoginTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    private static void Fault(Action run)
    {
        try { run(); }
        catch (CodexFault e) { Check(!e.Message.Contains("private"), "Leaked sign-in data"); return; }
        throw new Exception("Expected sign-in failure");
    }

    private static void Cancelled(Action run)
    {
        try { run(); }
        catch (OperationCanceledException) { return; }
        throw new Exception("Expected cancelled sign-in");
    }

    private class Fake : ITokenVault
    {
        public string Saved, Body, State;
        public int Calls, Status;
        public bool Unavailable, CannotClear;
        public Action DuringLoad, DuringSave, DuringPost;
        public string Reply = "{\"access_token\":\"access1\",\"refresh_token\":\"refresh1\",\"expires_in\":3600}";
        public string Load()
        {
            string value = Saved;
            if (DuringLoad != null) DuringLoad();
            return value;
        }
        public void Clear()
        {
            if (CannotClear) throw new Exception("private");
            Saved = null;
        }
        public void Save(string value)
        {
            if (Unavailable) throw new Exception("private");
            Saved = value;
            if (DuringSave != null) DuringSave();
        }

        public string Post(string url, string type, string body, Map headers, CancellationToken cancel)
        {
            Interlocked.Increment(ref Calls);
            Check(url == "https://auth.openai.com/oauth/token" && type == "application/x-www-form-urlencoded" && headers == null,
                "Wrong OAuth endpoint or headers");
            Body = body;
            if (DuringPost != null) DuringPost();
            cancel.ThrowIfCancellationRequested();
            if (Status != 0) throw new CodexFault("Test error.", Status);
            return Reply;
        }

        public string Browser(Action<string> open, string url, string state, CancellationToken cancel)
        {
            State = state;
            open(url);
            return CodexLogin.CallbackCode("GET /auth/callback?state=" + state + "&code=a%26b%2Bc HTTP/1.1\r\nHost: localhost:1455", state);
        }
    }

    public static void Run()
    {
        const string suffix = " HTTP/1.1\r\nHost: localhost:1455";
        foreach (string request in new string[] { "POST /auth/callback?state=s&code=c", "GET /other?state=s&code=c",
            "GET /auth/callback?code=c", "GET /auth/callback?state=bad&code=c", "GET /auth/callback?state=bad&error=private",
            "GET /auth/callback?state=s&state=s&code=c", "GET /auth/callback?state=s&code=c&code=d", "GET /auth/callback?state=s&code=" })
            Check(CodexLogin.CallbackCode(request + suffix, "s") == null, "Accepted invalid OAuth callback");
        Check(CodexLogin.CallbackCode("GET /auth/callback?state=s&error=private" + suffix, "s") == "", "Ignored valid denial");
        Check(CodexLogin.CallbackCode("GET /auth/callback?state=s&code=c HTTP/1.1\r\nHost: other", "s") == null, "Accepted foreign host");

        Fake fake = new Fake();
        CodexLogin login = new CodexLogin(fake, fake.Post, fake.Browser);
        Check(!login.Restore(None) && !login.SignedIn && !login.Persistent && fake.Calls == 0, "Empty vault signed in");
        string url = null, previous = null;
        for (int i = 0; i < 2; i++)
        {
            login.SignIn(delegate(string address) { url = address; }, None);
            string verifier = fake.Body.Split(new string[] { "code_verifier=" }, StringSplitOptions.None)[1].Split('&')[0];
            string challenge;
            using (SHA256 hash = SHA256.Create())
                challenge = Convert.ToBase64String(hash.ComputeHash(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            Check(url.StartsWith("https://auth.openai.com/oauth/authorize?", StringComparison.Ordinal) &&
                url.Contains("redirect_uri=http%3A%2F%2Flocalhost%3A1455%2Fauth%2Fcallback") &&
                url.Contains("&code_challenge=" + challenge + "&code_challenge_method=S256") && !url.Contains(verifier) &&
                fake.State.Length >= 22 && fake.State != previous && url.Contains("&state=" + fake.State + "&") &&
                verifier.Length == 43 && fake.Body.Contains("grant_type=authorization_code&code=a%26b%2Bc&"), "Invalid PKCE flow");
            previous = fake.State;
        }
        Check(login.SignedIn && login.Access(None) == "access1" && fake.Calls == 2 && fake.Saved == "refresh1" && login.Persistent,
            "Didn't cache sign-in");
        fake.CannotClear = true;
        using (CancellationTokenSource original = login.Link(None))
        {
            Fault(login.SignOut);
            Check(original.IsCancellationRequested && login.RemovalPending, "Sign-out left old calls active or hid removal failure");
        }
        Fault(login.SignOut);
        Fault(delegate { login.Access(None); });
        Check(!login.SignedIn && !login.Persistent && !login.Restore(None), "Failed removal restored stale sign-in");
        fake.CannotClear = false;
        login.SignOut();
        Check(fake.Saved == null && !login.Persistent && !login.SignedIn, "Sign-out left credentials");
        fake.CannotClear = fake.Unavailable = true;
        login.SignIn(delegate { }, None);
        Check(login.SignedIn && !login.Persistent, "Unavailable keyring blocked session-only sign-in");
        login.SignOut();
        Check(!login.SignedIn, "Unavailable keyring blocked session-only sign-out");
        fake.Unavailable = false;
        fake.DuringSave = delegate { throw new UnconfirmedVaultWrite(); };
        login.SignIn(delegate { }, None);
        Check(login.RemovalPending && !login.Persistent, "Uncertain write silently retained credentials");
        Fault(login.SignOut);
        fake.CannotClear = false;
        login.SignOut();
        Check(!login.RemovalPending && fake.Saved == null, "Could not retry uncertain write cleanup");
        Refresh();
        Races();
    }

    private static void Refresh()
    {
        Fake fake = new Fake { Saved = "previous+&" };
        CodexLogin login = new CodexLogin(fake, fake.Post, fake.Browser);
        Check(login.Restore(None) && login.SignedIn && login.Persistent && fake.Calls == 0, "Restore made a network request");
        Check(login.Access(None) == "access1" && fake.Body.Contains("grant_type=refresh_token&refresh_token=previous%2B%26&") &&
            fake.Saved == "refresh1", "Refresh didn't rotate");
        login.Invalidate("access1");
        fake.Status = 503;
        Fault(delegate { login.Access(None); });
        fake.Status = 403;
        Fault(delegate { login.Access(None); });
        Check(fake.Saved == "refresh1" && login.Persistent, "Transient failure erased refresh token");
        fake.Status = 0;
        fake.Reply = "{\"access_token\":\"private\"}";
        Fault(delegate { login.Access(None); });
        fake.Reply = "{\"access_token\":\"access2\",\"refresh_token\":\"refresh2\",\"expires_in\":1}";
        Check(login.Access(None) == "access2" && fake.Body.Contains("refresh_token=refresh1&"), "Lost last valid refresh token");
        fake.Unavailable = true;
        fake.Reply = "{\"access_token\":\"access3\",\"refresh_token\":\"refresh3\",\"expires_in\":3600}";
        Check(login.Access(None) == "access3" && fake.Body.Contains("refresh_token=refresh2&") && !login.Persistent &&
            fake.Saved == null && login.SignedIn, "Expiry or session-only fallback failed");
        login.Invalidate("access2");
        fake.Status = 400;
        Check(login.Access(None) == "access3", "Stale 401 discarded new access token");
        login.Invalidate("access3");
        Fault(delegate { login.Access(None); });
        int calls = fake.Calls;
        Fault(delegate { login.Access(None); });
        Check(!login.SignedIn && !login.Restore(None) && fake.Calls == calls, "Retried rejected refresh token");
    }

    private static void Races()
    {
        Fake fake = new Fake { Saved = "initial" };
        CodexLogin login = new CodexLogin(fake, fake.Post, fake.Browser);
        using (CancellationTokenSource source = new CancellationTokenSource())
        {
            fake.DuringLoad = source.Cancel;
            Cancelled(delegate { login.Restore(source.Token); });
            Check(!login.SignedIn && !login.Persistent && fake.Calls == 0, "Cancelled restore changed session");
        }
        fake.DuringLoad = login.SignOut;
        Check(!login.Restore(None) && !login.SignedIn, "Late restore undid sign-out");
        fake.DuringLoad = null;
        using (CancellationTokenSource source = new CancellationTokenSource())
        {
            fake.DuringSave = source.Cancel;
            Cancelled(delegate { login.SignIn(delegate { }, source.Token); });
            Check(!login.SignedIn && !login.Persistent && fake.Saved == null, "Cancelled browser login kept credentials");
        }
        fake.DuringSave = null;
        fake.Saved = "initial";
        login.Restore(None);
        using (CancellationTokenSource source = new CancellationTokenSource())
        {
            fake.DuringPost = source.Cancel;
            Cancelled(delegate { login.Access(source.Token); });
            Check(fake.Saved == "refresh1", "Cancellation lost completed rotation");
            Cancelled(delegate { login.Access(source.Token); });
        }
        login.Invalidate("access1");
        fake.DuringPost = login.SignOut;
        Cancelled(delegate { login.Access(None); });
        Check(!login.Persistent && !login.Restore(None), "Late refresh undid sign-out");
        Cancelled(delegate { login.SignIn(delegate { }, None); });
        Check(!login.Persistent && !login.Restore(None), "Late code exchange undid sign-out");

        fake.Saved = "start";
        login.Restore(None);
        fake.Calls = 0;
        using (ManualResetEvent start = new ManualResetEvent(false))
        {
            fake.DuringPost = delegate { start.Set(); };
            string result = null;
            Thread worker = new Thread(delegate() { try { result = login.Access(None); } catch (Exception) { } });
            worker.Start();
            Check(start.WaitOne(3000) && login.Access(None) == "access1" && worker.Join(3000) && result == "access1" && fake.Calls == 1,
                "Parallel requests spent the same refresh token twice");
        }
    }
}
