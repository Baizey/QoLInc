namespace QoLInc
{
    internal class PatchColumn : ToggleColumn
    {
        private const string Description = "Use the support teams to fix verified bugs and release patches.";
        private readonly PatchQueue queue;

        public PatchColumn(PatchQueue queue)
        {
            this.queue = queue;
        }

        protected override void Attach(GUIListView table)
        {
            // ProductWindow switches tabs by column name prefix.
            Add<SoftwareProduct>("ProductQoLIncPatches", "Auto patch", 94f, table["ProductName"],
                queue.Enabled, queue.SetEnabled, "Auto patch", Description);
        }

        protected override Cell CreateCell(GUIListItem item)
        {
            return new PatchCell(item, queue);
        }

        private class PatchCell : Cell
        {
            private readonly PatchQueue queue;
            private bool enabled;
            private bool? available;

            public PatchCell(GUIListItem item, PatchQueue queue) : base(item)
            {
                this.queue = queue;
            }

            public override void Bind(object row)
            {
                SoftwareProduct product = row as SoftwareProduct;
                if (product == null)
                    return;
                bool allowed = queue.Available(product);
                bool value = queue.Enabled(product);
                if (available == allowed && enabled == value)
                    return;
                available = allowed;
                enabled = value;
                Show(value, allowed, "Auto patch", allowed ? Description :
                    "Requires your own support task outside Project Management.");
            }
        }
    }
}
