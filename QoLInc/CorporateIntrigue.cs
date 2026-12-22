using System;

namespace QoLInc
{
    public class CorporateIntrigue : ModBehaviour
    {
        private RivalCouncil council = new RivalCouncil();
        private MarketTool tool;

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

        private void Detach()
        {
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

        private void MonthPassed(object sender, EventArgs args)
        {
            if (council.Enabled && QoLMeta.Playing()) council.Meet(GameSettings.Instance, SDateTime.Now());
        }

        private void LateUpdate()
        {
            if (!QoLMeta.Playing() || HUD.Instance == null || !RivalCouncil.Available(GameSettings.Instance))
            {
                Detach();
                return;
            }
            if (tool == null)
                tool = new MarketTool("Corporate Intrigue", "Inspect rival executives and their monthly decisions.",
                    delegate { return new IntrigueWindow(council); });
            tool.Update(HUD.Instance);
        }
    }
}
