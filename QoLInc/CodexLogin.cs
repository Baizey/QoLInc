using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QoLInc
{
    internal class CodexLogin
    {
        private const string Client = "app_EMoamEEZ73f0CkXaXp7hrann";
        private const string Redirect = "http://localhost:1455/auth/callback";
        private const string Authorize = "https://auth.openai.com/oauth/authorize";
        private const string Token = "https://auth.openai.com/oauth/token";
        internal delegate string Post(string url, string type, string body, Map headers, CancellationToken cancel);
        internal delegate string Browser(Action<string> open, string url, string state, CancellationToken cancel);
        private readonly Post post;
        private readonly Browser browser;
        private readonly ITokenVault vault;
        private readonly object gate = new object();
        private readonly SemaphoreSlim exchange = new SemaphoreSlim(1);
        private CancellationTokenSource session = new CancellationTokenSource();
        private string access;
        private DateTime expires;
        private volatile string refresh;
        private volatile bool persistent;
        private volatile bool removalPending;
        public bool RemovalPending { get { return removalPending; } }
        public bool SignedIn { get { return refresh != null; } }
        public bool Persistent { get { return persistent; } }

        public CodexLogin(ITokenVault vault) : this(vault, CodexHttp.Post, Listen) { }

        internal CodexLogin(ITokenVault vault, Post post, Browser browser)
        {
            this.vault = vault;
            this.post = post;
            this.browser = browser;
        }

        public bool Restore(CancellationToken cancel)
        {
            lock (gate)
            {
                cancel.ThrowIfCancellationRequested();
                if (SignedIn) return true;
                if (removalPending) return false;
                CancellationTokenSource owner = session;
                string saved;
                try { saved = vault.Load(); }
                catch (Exception) { saved = null; }
                cancel.ThrowIfCancellationRequested();
                if (owner != session || String.IsNullOrWhiteSpace(saved)) return false;
                persistent = true;
                refresh = saved;
                return true;
            }
        }

        public void SignIn(Action<string> open, CancellationToken cancel)
        {
            if (open == null) throw new CodexFault("Browser unavailable.");
            Obtain(open, cancel);
        }

        public string Access(CancellationToken cancel) { return Obtain(null, cancel); }

        public CancellationTokenSource Link(CancellationToken cancel)
        {
            lock (gate) return CancellationTokenSource.CreateLinkedTokenSource(cancel, session.Token);
        }

        public void Invalidate(string token)
        {
            lock (gate) if (access == token) access = null;
        }

        private void ClearVault()
        {
            // Retry failed removals of known credentials, but don't trap a
            // session-only user in a retry loop on a machine without a vault.
            removalPending |= persistent;
            persistent = false;
            if (!removalPending) return;
            try { vault.Clear(); removalPending = false; }
            catch (Exception) { }
        }

        private void Forget()
        {
            refresh = access = null;
            ClearVault();
            if (removalPending) throw new CodexFault("Could not remove saved ChatGPT sign-in.");
        }

        public void SignOut()
        {
            CancellationTokenSource old = null;
            try
            {
                lock (gate)
                {
                    old = session;
                    session = new CancellationTokenSource();
                    Forget();
                }
            }
            finally { if (old != null) { old.Cancel(); old.Dispose(); } }
        }

        // Only one worker may spend a rotating refresh token. Sign-out can still
        // cancel a pending browser or HTTP request and veto a late response.
        private string Obtain(Action<string> open, CancellationToken cancel)
        {
            CancellationTokenSource owner, linked;
            lock (gate)
            {
                owner = session;
                linked = CancellationTokenSource.CreateLinkedTokenSource(cancel, owner.Token);
            }
            using (linked)
            {
                CancellationToken request = linked.Token;
                exchange.Wait(request);
                try
                {
                    string saved;
                    lock (gate)
                    {
                        if (owner != session) throw new OperationCanceledException();
                        if (open == null && access != null && DateTime.UtcNow < expires) return access;
                        saved = refresh;
                    }
                    if (open == null && saved == null) throw new CodexFault("Sign in to ChatGPT first.");
                    string body = open == null ? "grant_type=refresh_token&refresh_token=" + Uri.EscapeDataString(saved)
                        : Authorization(open, request);
                    request.ThrowIfCancellationRequested();
                    // Once dispatched, a refresh can invalidate the saved credential.
                    // Finish that exchange across month/Stop, never across sign-out.
                    CancellationTokenSource auth;
                    lock (gate)
                    {
                        if (owner != session) throw new OperationCanceledException();
                        auth = CancellationTokenSource.CreateLinkedTokenSource(owner.Token, open == null ? CancellationToken.None : request);
                    }
                    string raw;
                    using (auth)
                    {
                        auth.CancelAfter(60000);
                        raw = post(Token, "application/x-www-form-urlencoded", body + "&client_id=" + Client, null, auth.Token);
                    }
                    return Remember(raw, open != null, owner, request);
                }
                catch (CodexFault fault)
                {
                    request.ThrowIfCancellationRequested();
                    if (open == null && (fault.Status == 400 || fault.Status == 401))
                    {
                        lock (gate) if (owner == session) Forget();
                        throw new CodexFault("ChatGPT sign-in expired. Sign in again.");
                    }
                    throw;
                }
                catch (OperationCanceledException)
                {
                    request.ThrowIfCancellationRequested();
                    throw new CodexFault("ChatGPT sign-in exchange timed out.");
                }
                catch (Exception)
                {
                    request.ThrowIfCancellationRequested();
                    throw new CodexFault("ChatGPT sign-in failed.");
                }
                finally { exchange.Release(); }
            }
        }

        private string Remember(string raw, bool signingIn, CancellationTokenSource owner, CancellationToken cancel)
        {
            Map data = Json.Read(raw) as Map;
            string next = Json.Text(data, "refresh_token"), bearer = Json.Text(data, "access_token");
            object lifetime;
            if (String.IsNullOrWhiteSpace(next) || String.IsNullOrWhiteSpace(bearer) ||
                !data.TryGetValue("expires_in", out lifetime) || !(lifetime is long || lifetime is double))
                throw new CodexFault("Invalid ChatGPT sign-in response.");
            double seconds = Convert.ToDouble(lifetime);
            if (!(seconds > 0 && seconds <= Int32.MaxValue)) throw new CodexFault("Invalid ChatGPT token lifetime.");
            lock (gate)
            {
                if (owner != session) throw new OperationCanceledException();
                // Keep completed rotations even when the caller cancelled its own
                // work. A new browser login, by contrast, must not be published.
                if (signingIn) cancel.ThrowIfCancellationRequested();
                try { vault.Save(next); persistent = true; removalPending = false; }
                catch (UnconfirmedVaultWrite) { removalPending = true; ClearVault(); }
                catch (Exception) { ClearVault(); }
                if (owner != session)
                {
                    ClearVault();
                    throw new OperationCanceledException();
                }
                if (signingIn && cancel.IsCancellationRequested)
                {
                    Forget();
                    cancel.ThrowIfCancellationRequested();
                }
                access = bearer;
                expires = DateTime.UtcNow.AddSeconds(seconds - 60);
                refresh = next;
                if (!signingIn) cancel.ThrowIfCancellationRequested();
                return access;
            }
        }

        private static string Url64(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static string RandomValue()
        {
            byte[] bytes = new byte[32];
            using (RandomNumberGenerator random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return Url64(bytes);
        }

        private string Authorization(Action<string> open, CancellationToken cancel)
        {
            string verifier = RandomValue(), state = RandomValue(), challenge;
            using (SHA256 hash = SHA256.Create()) challenge = Url64(hash.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
            string url = Authorize + "?response_type=code&client_id=" + Client + "&redirect_uri=" + Uri.EscapeDataString(Redirect)
                + "&scope=openid%20profile%20email%20offline_access&code_challenge=" + challenge
                + "&code_challenge_method=S256&state=" + state
                + "&id_token_add_organizations=true&codex_cli_simplified_flow=true&originator=qolinc";
            string code = browser(open, url, state, cancel);
            if (String.IsNullOrEmpty(code)) throw new CodexFault("ChatGPT sign-in declined.");
            return "grant_type=authorization_code&code=" + Uri.EscapeDataString(code) + "&code_verifier=" + verifier
                + "&redirect_uri=" + Uri.EscapeDataString(Redirect);
        }

        // Null ignores unrelated or forged requests. Only a matching state can
        // finish the flow, including a denial (empty string).
        internal static string CallbackCode(string request, string state)
        {
            const string prefix = "GET /auth/callback?";
            string[] lines = request.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            if (!lines[0].StartsWith(prefix, StringComparison.Ordinal)) return null;
            int end = lines[0].IndexOf(' ', prefix.Length);
            if (end < 0 || lines[0].Substring(end) != " HTTP/1.1") return null;
            bool host = false, denied = false;
            foreach (string line in lines)
            {
                if (!line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)) continue;
                if (host || !String.Equals(line.Substring(5).Trim(), "localhost:1455", StringComparison.OrdinalIgnoreCase)) return null;
                host = true;
            }
            string code = null, received = null;
            foreach (string pair in lines[0].Substring(prefix.Length, end - prefix.Length).Split('&'))
            {
                int equals = pair.IndexOf('=');
                if (equals < 0) return null;
                string key = Uri.UnescapeDataString(pair.Substring(0, equals));
                string value = Uri.UnescapeDataString(pair.Substring(equals + 1).Replace('+', ' '));
                if (key == "state") { if (received != null) return null; received = value; }
                if (key == "code") { if (code != null) return null; code = value; }
                if (key == "error") denied = true;
            }
            if (!host || received != state) return null;
            if (denied) return "";
            return String.IsNullOrWhiteSpace(code) ? null : code;
        }

        private static string Receive(TcpClient client, string state, CancellationToken cancel)
        {
            NetworkStream stream = client.GetStream();
            Stopwatch elapsed = Stopwatch.StartNew();
            byte[] bytes = new byte[16384];
            int count = 0;
            while (count < bytes.Length && elapsed.ElapsedMilliseconds < 2000)
            {
                cancel.ThrowIfCancellationRequested();
                if (!client.Client.Poll(100000, SelectMode.SelectRead)) continue;
                int read = stream.Read(bytes, count, bytes.Length - count);
                if (read == 0) break;
                int start = Math.Max(0, count - 3);
                count += read;
                for (int i = start; i <= count - 4; i++)
                    if (bytes[i] == 13 && bytes[i + 1] == 10 && bytes[i + 2] == 13 && bytes[i + 3] == 10)
                        return CallbackCode(Encoding.ASCII.GetString(bytes, 0, i), state);
            }
            return null;
        }

        private static string Listen(Action<string> open, string url, string state, CancellationToken cancel)
        {
            TcpListener server = new TcpListener(IPAddress.Loopback, 1455);
            try
            {
                try { server.Start(4); }
                catch (SocketException) { throw new CodexFault("ChatGPT sign-in needs local port 1455."); }
                cancel.ThrowIfCancellationRequested();
                open(url);
                Stopwatch elapsed = Stopwatch.StartNew();
                while (elapsed.ElapsedMilliseconds < LoginApproval.Milliseconds)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (!server.Server.Poll(100000, SelectMode.SelectRead)) continue;
                    string code = null;
                    using (TcpClient client = server.AcceptTcpClient())
                    {
                        try
                        {
                            code = Receive(client, state, cancel);
                            bool valid = !String.IsNullOrEmpty(code);
                            string status = valid ? "200 OK" : "400 Bad Request";
                            string text = valid ? "Return to Software Inc. to check sign-in." : "Sign-in not completed.";
                            byte[] reply = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nConnection: close\r\n"
                                + "Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nContent-Type: text/plain\r\n\r\n" + text);
                            client.SendTimeout = 500;
                            client.GetStream().Write(reply, 0, reply.Length);
                        }
                        catch (IOException) { }
                        catch (SocketException) { }
                    }
                    if (code != null) return code;
                }
                throw new CodexFault("ChatGPT sign-in timed out.");
            }
            finally { server.Stop(); }
        }
    }
}
