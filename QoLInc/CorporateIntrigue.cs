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
            if (board != null) board.Stop(GameSettings.Instance, reason);
            board = null;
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

        private void Toggle(bool record)
        {
            if (board != null) { Stop("Codex off"); return; }
            if (!account.Ready || !QoLMeta.Playing() || !RivalCouncil.Available(GameSettings.Instance)) return;
            BoardJournal journal = record ? new BoardJournal() : null;
            if (journal != null && journal.Failed) { council.Status = "Could not create private log"; return; }
            board = new BoardSession(council, delegate { return new CodexApi(account.Login).Complete; }, journal);
            council.Start(GameSettings.Instance, SDateTime.Now());
            Advance();
        }

        private void Advance()
        {
            if (board == null) return;
            if (!account.Ready) { Stop("Sign in again"); return; }
            try
            {
                board.Update(GameSettings.Instance, SDateTime.Now());
                if (board.LogFailed) council.Status = "Recording failed · See Activity";
                if (!council.Enabled()) board = null;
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
            account.Update(Application.OpenURL);
            Advance();
            if (tool == null)
                tool = new MarketTool("Corporate Intrigue", "Choose rival executives for Codex.",
                    delegate { return new IntrigueWindow(council, account, Toggle); });
            tool.Update(HUD.Instance);
        }
    }
}
