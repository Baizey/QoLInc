using System;
using UnityEngine;

namespace QoLInc
{
    public class CorporateIntrigue : ModBehaviour
    {
        private const string Mailbox = "IntrigueRequest";
        private RivalCouncil council = new RivalCouncil();
        private MarketTool tool;
        private float pollAt, deadline, clearAt;
        private bool posted;

        public override void OnActivate()
        {
            GameSettings.OnQuit += Quit;
            TimeOfDay.OnMonthPassed += MonthPassed;
            // Clear abandoned settings, e.g. after a crash. Never resume a request.
            if (ParentMod != null && ParentMod.Settings.ContainsKey(Mailbox)) SaveSetting(Mailbox, "idle");
        }

        public override void OnDeactivate()
        {
            GameSettings.OnQuit -= Quit;
            TimeOfDay.OnMonthPassed -= MonthPassed;
            Quit(null, null);
        }

        private void Detach()
        {
            council.Stop("Codex off");
            SyncRequest(null);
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

        private string Reply()
        {
            try
            {
                XMLParser.XMLNode node = ParentMod.LoadXMLFile("Intrigue.xml");
                return node != null && node.Name == "Intrigue" ? node.Value : null;
            }
            catch (Exception) { return null; } // Companion absent or interrupted.
        }

        private void Toggle(string greeting)
        {
            if (council.Enabled()) council.Stop("Codex off");
            else if (Reply() != greeting) council.Stop("Companion changed · Confirm again");
            else council.Start(GameSettings.Instance, SDateTime.Now(), greeting);
            SyncRequest(null);
        }

        private void SyncRequest(string receipt)
        {
            bool pending = council.Pending != null;
            if (posted == pending && clearAt == 0) return;
            posted = pending;
            if (pending) deadline = Time.realtimeSinceStartup + council.Pending.TimeoutSeconds;
            clearAt = receipt == null ? 0 : Time.realtimeSinceStartup + 5f;
            SaveSetting(Mailbox, pending ? council.Pending.Request : receipt ?? "idle");
        }

        private void MonthPassed(object sender, EventArgs args)
        {
            if (!council.Enabled() || !QoLMeta.Playing()) return;
            council.Begin(GameSettings.Instance, SDateTime.Now());
            SyncRequest(null);
        }

        private void LateUpdate()
        {
            if (clearAt > 0 && Time.realtimeSinceStartup >= clearAt) SyncRequest(null);
            if (!QoLMeta.Playing() || HUD.Instance == null || !RivalCouncil.Available(GameSettings.Instance))
            {
                if (tool != null || council.Enabled()) Detach();
                return;
            }
            if (posted && Time.realtimeSinceStartup >= pollAt)
            {
                pollAt = Time.realtimeSinceStartup + .5f;
                string receipt = null;
                if (pollAt > deadline) council.Stop("Timed out · Check the companion");
                else receipt = council.Receive(GameSettings.Instance, SDateTime.Now(), Reply());
                SyncRequest(receipt);
            }
            if (tool == null)
                tool = new MarketTool("Corporate Intrigue", "Choose rival executives for Codex.",
                    delegate { return new IntrigueWindow(council, Reply, Toggle); });
            tool.Update(HUD.Instance);
        }
    }
}
