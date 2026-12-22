using System;
using UnityEngine;
using UnityEngine.UI;

namespace QoLInc
{
    // Use the serialized button rules (including mission unlocks), but never
    // invoke the selection-based handlers or change either native product list.
    internal class ReleaseActions
    {
        private class Command
        {
            public readonly Button Button;
            public readonly ReleasePress Press;
            private readonly ProductWindowButton rule;
            private readonly Func<SoftwareProduct, bool> available;
            private readonly Action<SoftwareProduct> open;

            public Command(GameObject parent, string title, string handler,
                Func<SoftwareProduct, bool> available, Action<SoftwareProduct> open, Portfolio book)
            {
                this.available = available;
                this.open = open;
                rule = FindRule(handler);
                Button = ManagerUI.Button(parent, title, delegate { Run(book.Selected); });
                Press = Button.gameObject.AddComponent<ReleasePress>();
            }

            private static ProductWindowButton FindRule(string handler)
            {
                ProductWindow source = HUD.Instance.PlayerProductWindow;
                foreach (ProductWindowButton candidate in source.Buttons)
                {
                    if (candidate == null)
                        continue;
                    foreach (Button control in candidate.GetComponentsInChildren<Button>(true))
                        for (int i = 0; i < control.onClick.GetPersistentEventCount(); i++)
                            if (control.onClick.GetPersistentMethodName(i) == handler)
                                return candidate;
                }
                return null;
            }

            public bool Allowed(ReleaseRow row)
            {
                if (row == null || row.Rival || rule == null)
                    return false;
                SoftwareProduct product = row.Product;
                return Portfolio.Owned(product, GameSettings.Instance.MyCompany) &&
                    rule.Check(false, product.Publishing != null, product.Archived, 1, 0, !product.Category.Hardware) &&
                    available(product);
            }

            private void Run(ReleaseRow row)
            {
                if (!Press.Accept(row) || !QoLMeta.Playing() || WindowManager.HasModal || !Allowed(row))
                    return;
                SoftwareProduct p = row.Product;
                if (GameSettings.Instance.simulation.GetProduct(p.ID, false, false, false) == p)
                    open(p);
            }
        }

        private readonly Command[] actions;

        public ReleaseActions(GameObject parent, Portfolio book)
        {
            actions = new Command[] {
                new Command(parent, "Update", "CreateUpdate",
                    p => !HUD.Instance.updateWindow.Window.Shown && PatchQueue.FindUpdate(GameSettings.Instance.MyCompany, p) == null,
                    p => HUD.Instance.updateWindow.Show(p), book),
                new Command(parent, "Port", "PortClick", p => p.Type.OSSpecific, ProductWindow.StartPort, book),
                new Command(parent, "Marketing", "MarketClick",
                    p => p.IsMarketable() && !HUD.Instance.marketingWindow.Window.Shown,
                    p => ProductWindow.StartMarketing(new IMarketable[] { p }), book),
                new Command(parent, "Price", "ChangePrice", p => p.Price >= 1f,
                    p => ProductWindow.ChangeSoftwarePrice(p, null), book)
            };
        }

        public void Bind(ReleaseRow row, float x, float y, float width, bool stacked)
        {
            int across = stacked ? 2 : 4;
            float slot = width / across;
            for (int i = 0; i < actions.Length; i++)
            {
                Command action = actions[i];
                action.Press.Target = row;
                action.Button.gameObject.SetActive(row != null && !row.Rival);
                action.Button.interactable = action.Allowed(row);
                ManagerUI.Place(action.Button, x + slot * (i % across), y + 32 * (i / across), slot - 3, 29);
            }
        }
    }
}
