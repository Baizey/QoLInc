using System;
using UnityEngine;
using UnityEngine.UI;

namespace QoLInc
{
    // Never invoke selection-based handlers or change either native product list.
    internal class ReleaseActions
    {
        private class Command
        {
            private readonly Button button;
            private readonly ReleasePress press;
            private readonly Func<ReleaseRow, bool> available;
            private readonly Action<ReleaseRow> open;

            public Command(GameObject parent, Portfolio book, string title,
                Func<ReleaseRow, bool> available, Action<ReleaseRow> open)
            {
                this.available = available;
                this.open = open;
                button = ManagerUI.Button(parent, title, delegate { Run(book.Selected); });
                press = button.gameObject.AddComponent<ReleasePress>();
            }

            public void Bind(ReleaseRow row, float x, float y, float width)
            {
                press.Target = row;
                button.gameObject.SetActive(row != null);
                button.interactable = row != null && available(row);
                ManagerUI.Place(button, x, y, width, 27);
            }

            private void Run(ReleaseRow row)
            {
                if (!press.Accept(row) || !QoLMeta.Playing() || WindowManager.HasModal)
                    return;
                MarketSimulation simulation = GameSettings.Instance.simulation;
                bool current = row.Platform == null ?
                    simulation.GetProduct(row.Product.ID, false, false, false) == row.Product :
                    simulation.GetDistributionPlatform(row.Product.ID) == row.Platform && row.Platform.Software == row.Product;
                if (current && available(row))
                    open(row);
            }
        }

        private readonly Command details;
        private readonly Command[] actions;
        private readonly Command storeUpdate;
        public readonly Button Distribution;
        private readonly MainBottomButton nativeDistribution;

        public ReleaseActions(GameObject parent, Portfolio book)
        {
            foreach (MainBottomButton entry in HUD.Instance.BottomButtons)
            {
                if (entry == null) continue;
                GUIToolTipper tip = entry.GetComponent<GUIToolTipper>();
                if (tip != null && tip.ToolTipValue == "Digitaldistribution")
                    nativeDistribution = entry;
            }
            Distribution = ManagerUI.Button(parent, "Digital distribution", delegate {
                if (QoLMeta.Playing() && !WindowManager.HasModal && CanDistribute())
                    HUD.Instance.digitalDistributionWindow.Show(true);
            });
            details = new Command(parent, book, "Details",
                r => r.Platform == null ? !r.Product.IsMock : CanDistribute(), Inspect);
            actions = new Command[] {
                ProductAction(parent, book, "Update", FindRule("CreateUpdate"), CanUpdate,
                    p => HUD.Instance.updateWindow.Show(p)),
                ProductAction(parent, book, "Port", FindRule("PortClick"), p => p.Type.OSSpecific, ProductWindow.StartPort),
                ProductAction(parent, book, "Marketing", FindRule("MarketClick"),
                    p => p.IsMarketable() && !HUD.Instance.marketingWindow.Window.Shown,
                    p => ProductWindow.StartMarketing(new IMarketable[] { p })),
                ProductAction(parent, book, "Price", FindRule("ChangePrice"), p => p.Price >= 1f,
                    p => ProductWindow.ChangeSoftwarePrice(p, null)),
                ProductAction(parent, book, "Make sequel", FindRule("MakeSequel"), CanMakeSequel, ProductWindow.CreateSequel),
                ProductAction(parent, book, "Develop add-on", HUD.Instance.PlayerProductWindow.AddonButton,
                    CanDevelopAddon, ProductWindow.DevelopAddons)
            };
            storeUpdate = new Command(parent, book, "Update platform",
                r => r.Platform != null && r.CanManage(GameSettings.Instance.MyCompany) && CanDistribute() && CanUpdate(r.Product),
                r => HUD.Instance.digitalDistributionWindow.UpdateStore());
        }

        private bool CanDistribute()
        {
            return HUD.Instance.digitalDistributionWindow != null && (!GameSettings.Instance.CampaignMode ||
                (nativeDistribution != null && (string.IsNullOrEmpty(nativeDistribution.UnlockMission) ||
                GameSettings.HasCompletedOrInMission(nativeDistribution.UnlockMission))));
        }

        private static void Inspect(ReleaseRow row)
        {
            if (row.Platform != null)
                HUD.Instance.digitalDistributionWindow.Show(true, row.Platform);
            else
                HUD.Instance.PlayerProductWindow.ShowProductDetails(row.Product);
        }

        private static bool CanUpdate(SoftwareProduct p)
        {
            return !HUD.Instance.updateWindow.Window.Shown && PatchQueue.FindUpdate(GameSettings.Instance.MyCompany, p) == null;
        }

        private static bool CanMakeSequel(SoftwareProduct p)
        {
            if (HUD.Instance.docWindow.Window.Shown) return false;
            // ShowSequel follows the series before checking for work in progress.
            // Still pass the selected release to CreateSequel for its native IP prompt.
            while (p.HasSequel)
                p = p.Sequel;
            return GameSettings.Instance.MyCompany.CanMakeSequel(p);
        }

        private static bool CanDevelopAddon(SoftwareProduct p)
        {
            if (HUD.Instance.addonDesignWindow.Window.Shown) return false;
            return System.Linq.Enumerable.Any(p.Type.GetValidAddons(p.Category, p.TechLevels, p.Features, SDateTime.Now()));
        }

        // The add-on rule is a separate field, not necessarily in Buttons.
        private static ProductWindowButton FindRule(string handler)
        {
            foreach (ProductWindowButton candidate in HUD.Instance.PlayerProductWindow.Buttons)
            {
                if (candidate == null) continue;
                foreach (Button control in candidate.GetComponentsInChildren<Button>(true))
                    for (int i = 0; i < control.onClick.GetPersistentEventCount(); i++)
                        if (control.onClick.GetPersistentMethodName(i) == handler)
                            return candidate;
            }
            return null;
        }

        private static Command ProductAction(GameObject parent, Portfolio book, string title, ProductWindowButton rule,
            Func<SoftwareProduct, bool> available, Action<SoftwareProduct> open)
        {
            return new Command(parent, book, title, delegate(ReleaseRow row) {
                SoftwareProduct p = row.Product;
                return row.Platform == null && row.CanManage(GameSettings.Instance.MyCompany) && rule != null &&
                    rule.Check(false, p.Publishing != null, p.Archived, 1, 0, !p.Category.Hardware) && available(p);
            }, r => open(r.Product));
        }

        public void Bind(ReleaseRow row, float x, float top, float bottom, float width, bool stacked)
        {
            Distribution.interactable = CanDistribute();
            details.Bind(row, x + width - 72, top, 72);
            ReleaseRow own = row != null && !row.Rival ? row : null;
            bool store = own != null && own.Platform != null;
            storeUpdate.Bind(store ? own : null, x, bottom - 30, stacked ? width : 160);
            int across = stacked ? 2 : actions.Length;
            float slot = width / across;
            for (int i = 0; i < actions.Length; i++)
                actions[i].Bind(store ? null : own, x + slot * (i % across),
                    bottom - 32 * ((actions.Length - 1 - i) / across + 1), slot - 3);
        }
    }
}
