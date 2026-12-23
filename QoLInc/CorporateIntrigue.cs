using System;
using UnityEngine;

namespace QoLInc
{
    public class CorporateIntrigue : ModBehaviour
    {
        private RivalCouncil council = new RivalCouncil();
        private readonly ChatAccount account = new ChatAccount(new CodexLogin(TokenVault.Desktop()));
        private MarketTool tool;
        private BoardSession board;
        private ShareWindow offers;
        private Action restore;

        public override void OnActivate()
        {
            GameSettings.OnQuit += Quit;
            TimeOfDay.OnMonthPassed += MonthPassed;
        }

        public override void OnDeactivate()
        {
            GameSettings.OnQuit -= Quit;
            TimeOfDay.OnMonthPassed -= MonthPassed;
            Quit(null, null);
        }

        private void Stop(string reason)
        {
            try
            {
                if (board != null) board.Stop(GameSettings.Instance, reason);
                else council.Stop(reason);
            }
            finally
            {
                board = null;
                try { if (offers != null) offers.Close(); }
                finally
                {
                    offers = null;
                    if (restore != null) restore();
                    restore = null;
                }
            }
        }

        private void Detach()
        {
            Stop("Codex off");
            account.Cancel();
            if (tool != null) tool.Detach();
            tool = null;
        }

        private void Quit(object sender, EventArgs args)
        {
            Detach();
            council = new RivalCouncil();
        }

        public override void Serialize(WriteDictionary data, GameReader.LoadMode mode)
        {
            if (mode == GameReader.LoadMode.Full && QoLMeta.Playing()) council.Save(data);
        }

        public override void Deserialize(WriteDictionary data, GameReader.LoadMode mode)
        {
            if (mode == GameReader.LoadMode.Full)
            {
                Quit(null, null);
                council.Load(data);
            }
        }

        private void OpenShares(NewStock block, uint shares)
        {
            if (board == null || !council.Enabled() || !QoLMeta.Playing()) return;
            if (offers != null) offers.Close();
            offers = new ShareWindow(council, block, shares);
            offers.Open();
        }

        private void Toggle(bool record)
        {
            if (board != null) { Stop("Codex off"); return; }
            if (!account.Ready || !QoLMeta.Playing() || !RivalCouncil.Available(GameSettings.Instance)) return;
            if (!DevelopmentOrder.FirstLaunchAvailable) { council.Status = "Incompatible launch rules"; return; }
            GameSettings game = GameSettings.Instance;
            RivalCouncil session = council;
            try
            {
                restore = StrategyControl.Attach(delegate(SimulatedCompany company, SimulatedCompany.ProductPrototype start) {
                    return System.Object.ReferenceEquals(GameSettings.Instance, game) && session.Controls(game, company) &&
                        (start == null || session.ClaimStart(company, start));
                }, delegate(NewStock block, uint quantity) {
                    if (!session.Shares.Route(GameSettings.Instance, block)) return false;
                    OpenShares(block, quantity);
                    return true;
                }, delegate(Company company) {
                    return System.Object.ReferenceEquals(GameSettings.Instance, game) && session.Shares.Participant(game, company);
                });
            }
            catch (Exception) { Stop("Strategy hooks unavailable · Check build or mods"); return; }
            try
            {
                BoardJournal journal = record ? new BoardJournal() : null;
                if (journal != null && journal.Failed) { Stop("Could not create private log"); return; }
                board = new BoardSession(session, delegate { return new CodexApi(account.Login).Complete; }, journal);
                session.Start(game, SDateTime.Now());
                Advance();
            }
            catch (Exception) { Stop("Board unavailable · Check game state"); }
        }

        private void Advance()
        {
            if (board == null) return;
            if (!account.Ready) { Stop("Sign in again"); return; }
            try
            {
                board.Update(GameSettings.Instance, SDateTime.Now());
                if (board.LogFailed) council.Status = "Recording failed · See Activity";
                if (!council.Enabled()) Stop(council.Status);
            }
            catch (Exception) { Stop("Board unavailable · Check game state"); }
        }

        private void MonthPassed(object sender, EventArgs args)
        {
            if (QoLMeta.Playing()) Advance();
        }

        private void LateUpdate()
        {
            if (!QoLMeta.Playing() || HUD.Instance == null || !RivalCouncil.Available(GameSettings.Instance))
            {
                if (tool != null || board != null) Detach();
                return;
            }
            if (account.Busy) account.Update(Application.OpenURL);
            Advance();
            if (offers != null && offers.Visible()) offers.Update();
            else offers = null;
            if (tool == null)
                tool = new MarketTool("Corporate Intrigue", "Run Codex for all eligible rivals.",
                    delegate { return new IntrigueWindow(council, account, Toggle, delegate { OpenShares(null, 0); }); });
            tool.Update(HUD.Instance);
        }
    }
}
