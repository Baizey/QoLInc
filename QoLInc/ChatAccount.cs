using System;
using System.Threading;

namespace QoLInc
{
    // The UI never waits for the keyring, browser callback or token exchange.
    internal sealed class ChatAccount
    {
        public readonly CodexLogin Login;
        private CancellationTokenSource job;
        private volatile bool finished;
        private volatile string pendingUrl;
        private string error;
        private bool checkedVault, signingIn;
        public string Link { get; private set; }
        public string Message { get; private set; }
        public bool Busy { get { return job != null; } }
        public bool Ready { get { return !Busy && Login.SignedIn; } }
        public bool CanCancel { get { return Busy && signingIn && !job.IsCancellationRequested; } }
        public bool RemovalFailed { get { return !Busy && !Login.SignedIn && Login.RemovalPending; } }

        public ChatAccount(CodexLogin login) { Login = login; }

        public void Open()
        {
            if (checkedVault || Busy) return;
            checkedVault = true;
            Run("Checking keyring…", delegate(CancellationToken cancel) { Login.Restore(cancel); });
        }

        public void Click()
        {
            if (Busy) { Cancel(); return; }
            if (Ready || RemovalFailed)
            {
                Run("Signing out…", delegate { Login.SignOut(); });
            }
            else
            {
                signingIn = true;
                Run("Sign in in your browser", delegate(CancellationToken cancel) {
                    Login.SignIn(delegate(string url) { pendingUrl = url; }, cancel);
                });
            }
        }

        public void Cancel()
        {
            if (!CanCancel) return;
            Link = null;
            job.Cancel();
        }

        private void Run(string status, Action<CancellationToken> work)
        {
            Message = status;
            error = pendingUrl = Link = null;
            job = new CancellationTokenSource();
            CancellationToken cancel = job.Token;
            finished = false;
            ThreadPool.QueueUserWorkItem(delegate {
                try { work(cancel); }
                catch (OperationCanceledException) { }
                catch (CodexFault fault) { error = fault.Message; }
                catch (Exception) { error = "ChatGPT sign-in unavailable"; }
                finally { finished = true; }
            });
        }

        public void Update(Action<string> open)
        {
            if (!Busy) return;
            if (finished)
            {
                signingIn = false;
                // The window derives keyring status from the current login. A
                // later token rotation can resolve an uncertain browser save.
                Message = error;
                pendingUrl = Link = null;
                job.Dispose();
                job = null;
                return;
            }
            if (CanCancel && Link == null && pendingUrl != null)
            {
                Link = pendingUrl;
                try { open(Link); }
                catch (Exception) { Message = "Copy the sign-in link into your browser"; }
            }
        }
    }
}
