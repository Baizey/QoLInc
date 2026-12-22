using System;

namespace QoLInc
{
    public class AutoPatches : ModBehaviour
    {
        private PatchQueue queue = new PatchQueue();
        private PatchColumn column;
        private MarketTool manager;
        internal StoreAccounts Stores = new StoreAccounts();

        public override void OnActivate()
        {
            GameSettings.OnQuit += Quit;
            TimeOfDay.OnHourPassed += HourPassed;
            TimeOfDay.OnDayPassed += DayPassed;
        }

        public override void OnDeactivate()
        {
            GameSettings.OnQuit -= Quit;
            TimeOfDay.OnHourPassed -= HourPassed;
            TimeOfDay.OnDayPassed -= DayPassed;
            Quit(null, null);
        }

        private void Quit(object sender, EventArgs args)
        {
            if (manager != null)
                manager.Detach();
            manager = null;
            if (column != null)
                column.Detach();
            column = null;
            queue = new PatchQueue();
            Stores = new StoreAccounts();
        }

        public override void Serialize(WriteDictionary data, GameReader.LoadMode mode)
        {
            if (mode == GameReader.LoadMode.Full && QoLMeta.Playing())
                queue.Save(data);
        }

        public override void Deserialize(WriteDictionary data, GameReader.LoadMode mode)
        {
            if (mode == GameReader.LoadMode.Full)
            {
                Stores = new StoreAccounts();
                queue.Load(data);
            }
        }

        private void DayPassed(object sender, EventArgs args)
        {
            if (QoLMeta.Playing())
                Stores.CloseDay(GameSettings.Instance);
        }

        private void HourPassed(object sender, EventArgs args)
        {
            if (QoLMeta.Playing())
                queue.Tick(GameSettings.Instance.MyCompany);
        }

        private void LateUpdate()
        {
            if (!QoLMeta.Playing() || HUD.Instance == null)
                return;
            if (manager == null)
                manager = new MarketTool("Product Manager", "Compare releases and manage updates.",
                    delegate { return new ManagerWindow(this, queue); });
            manager.Update(HUD.Instance);
            ProductWindow window = HUD.Instance.PlayerProductWindow;
            if (window == null || !window.Window.Shown || window.Mode != 0)
                return;
            if (column == null)
                column = new PatchColumn(queue);
            queue.Refresh(GameSettings.Instance.MyCompany);
            column.Update(window.ProductList);
        }
    }
}
