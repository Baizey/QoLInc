using System;

namespace QoLInc
{
    public class AutoPatches : ModBehaviour
    {
        private PatchQueue queue = new PatchQueue();
        private PatchColumn column;
        private ProductManager manager;

        public override void OnActivate()
        {
            GameSettings.OnQuit += Quit;
            TimeOfDay.OnHourPassed += HourPassed;
        }

        public override void OnDeactivate()
        {
            GameSettings.OnQuit -= Quit;
            TimeOfDay.OnHourPassed -= HourPassed;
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
        }

        public override void Serialize(WriteDictionary data, GameReader.LoadMode mode)
        {
            if (mode == GameReader.LoadMode.Full && QoLMeta.Playing())
                queue.Save(data);
        }

        public override void Deserialize(WriteDictionary data, GameReader.LoadMode mode)
        {
            if (mode == GameReader.LoadMode.Full)
                queue.Load(data);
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
                manager = new ProductManager(this, queue);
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
