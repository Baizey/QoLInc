using System;
using UnityEngine;
using UnityEngine.UI;

namespace QoLInc
{
    internal class ManagerWindow
    {
        private const float Side = 254;
        private readonly AutoPatches mod;
        private readonly PatchQueue patches;
        private readonly Portfolio book = new Portfolio();
        private GUIWindow window;
        private RectTransform panel;
        private PortfolioTable table;
        private Button expand;
        private Button rivals;
        private InputField search;
        private Text count;
        private Text empty;
        private Text details;
        private Text heading;
        private ReleaseActions actions;
        private Vector2 lastSize;
        private float refreshAt;
        private bool edit;

        public ManagerWindow(AutoPatches mod, PatchQueue patches)
        {
            this.mod = mod;
            this.patches = patches;
        }

        public bool Visible()
        {
            return window != null && window.Shown;
        }

        public void Close()
        {
            if (window != null)
                window.Close();
            window = null;
        }

        public void Open()
        {
            window = WindowManager.SpawnWindow();
            window.StartHidden = false;
            window.OnlyHide = false;
            window.ShowCentered = true;
            window.SavePosition = false;
            window.NonLocTitle = "Product Manager";
            window.MinSize = new Vector2(840, 480);
            Vector2 space = WindowManager.Instance.Canvas.GetComponent<RectTransform>().rect.size;
            window.GetComponent<RectTransform>().sizeDelta = new Vector2(
                Mathf.Clamp(space.x - 64, window.MinSize.x, 1450),
                Mathf.Clamp(space.y - 100, window.MinSize.y, 800));
            window.gameObject.SetActive(true);
            panel = window.MainPanel.GetComponent<RectTransform>();
            GameObject parent = panel.gameObject;
            count = ManagerUI.Label(parent, 16, TextAnchor.MiddleLeft);
            ManagerUI.Place(count, 12, 9, 146, 28);
            expand = ManagerUI.Button(parent, "", ToggleAll);
            ManagerUI.Place(expand, 162, 9, 106, 28);
            rivals = ManagerUI.Button(parent, "", ToggleRivals);
            ManagerUI.Place(rivals, 274, 9, 130, 28);
            Button columns = ManagerUI.Button(parent, "Columns", delegate { edit = !edit; Layout(); });
            ManagerUI.Place(columns, 410, 9, 94, 28);
            Text find = ManagerUI.Label(parent, 14, TextAnchor.MiddleRight);
            ManagerUI.Place(find, 661, 9, 34, 28);
            find.text = "Find";
            search = WindowManager.SpawnInputbox();
            search.transform.SetParent(panel, false);
            search.contentType = InputField.ContentType.Standard;
            search.text = "";
            search.onValueChanged.AddListener(Search);
            table = new PortfolioTable(parent, mod, book, patches, Layout);
            empty = ManagerUI.Label(parent, 16, TextAnchor.MiddleCenter);
            heading = ManagerUI.Label(parent, 17, TextAnchor.MiddleLeft);
            heading.fontStyle = FontStyle.Bold;
            details = ManagerUI.Label(parent, 14, TextAnchor.UpperLeft);
            actions = new ReleaseActions(parent, book);
            ManagerUI.Place(actions.Distribution, 510, 9, 148, 28);
            Refresh();
        }

        public void Update()
        {
            if (window.IsCollapsed)
                return;
            if (Time.unscaledTime >= refreshAt)
                Refresh();
            else if (panel.rect.size != lastSize)
                Layout();
            else
                table.Scroll();
        }

        private void Refresh()
        {
            refreshAt = Time.unscaledTime + 2f;
            GameSettings game = GameSettings.Instance;
            patches.Refresh(game.MyCompany);
            book.Refresh(game.simulation.GetAllProducts(false), game.MyCompany, game.simulation.DistributionPlatforms,
                MarketSimulation.Population, mod.Stores.PastDay(game));
            Layout();
        }

        private void Search(string query)
        {
            book.Query = query.Trim();
            book.Rebuild();
            table.Top();
            Layout();
        }

        private void ToggleRivals()
        {
            book.AllRivals = !book.AllRivals;
            book.Rebuild();
            table.Top();
            Layout();
        }

        private void ToggleAll()
        {
            book.ToggleAll();
            table.Top();
            Layout();
        }

        private void Layout()
        {
            lastSize = panel.rect.size;
            if (lastSize.x < 400 || lastSize.y < 240)
                return;
            ManagerUI.Place(search, 702, 9, Mathf.Clamp(lastSize.x - 714, 84, 220), 28);
            float top = edit ? 76 : 45;
            float width = lastSize.x - 20;
            float height = lastSize.y - top - 12;
            bool wide = width >= 1080;
            float listWidth = wide ? width - Side - 14 : width;
            float listHeight = wide ? height : height - 122;
            count.text = "My releases (" + book.Count + ")";
            expand.GetComponentInChildren<Text>().text = book.AllExpanded() ? "Collapse all" : "Expand all";
            expand.interactable = book.Count > 0;
            rivals.GetComponentInChildren<Text>(true).text = book.AllRivals ? "Show top 3" : "Show all rivals";
            rivals.interactable = book.Query.Length == 0;
            table.Layout(listWidth, listHeight, top, edit, width);
            empty.text = book.Count == 0 ? (book.Query.Length == 0 ? "No active releases" : "No matching products") : "";
            ManagerUI.Place(empty, 10, top + 36, listWidth, 42);

            float x = wide ? lastSize.x - Side - 10 : 10;
            float y = wide ? top : top + listHeight + 6;
            float infoWidth = wide ? Side : width;
            ManagerUI.Place(heading, x, y, infoWidth - 78, 27);
            ManagerUI.Place(details, x, y + 30, infoWidth, wide ? height - 130 : 48);
            ReleaseRow row = book.Selected;
            actions.Bind(row, x, y, top + height, infoWidth, wide);
            heading.text = row == null ? "" : row.Rival ? row.Product.Name + " vs " + row.Owner.Name :
                row.Product.Name + "   v" + row.Product.Version;
            details.text = row == null ? "" : Summary(row, wide);
        }

        private static string StoreSummary(DistributionPlatform platform, string gap)
        {
            return (platform.Open ? "Open" : "Closed") + gap + "Cut  " + platform.GetCut().ToString("P1") +
                gap + "Founded  " + platform.Founded;
        }

        private static string StoreIncome(bool wide, string gap)
        {
            GameSettings game = GameSettings.Instance;
            StoreStatement month = new StoreStatement(game.BillsNext);
            StoreStatement last = new StoreStatement(game.BillsCurrent);
            string prior = "Last month  " + last.Net.Currency();
            if (!wide) return "Company net fees this month  " + month.Net.Currency() + gap + prior;
            return "\nCompany store fees this month\nCommissions  " + month.Commissions.Currency() + "\nExclusivity  " +
                month.Exclusives.Currency() + "\nNet fees  " + month.Net.Currency() + "\n" + prior + "\n";
        }

        private string Summary(ReleaseRow row, bool wide)
        {
            SoftwareProduct p = row.Product;
            string gap = wide ? "\n" : "     ";
            if (row.Rival)
            {
                SoftwareProduct own = row.Owner;
                string users = (p.Userbase - (long)own.Userbase).ToString("+#,0;-#,0;0") + " users";
                double? difference = book.ReviewOrReach(p) - book.ReviewOrReach(own);
                string metric = row.Platform == null ? "review" : "reach";
                string comparison = difference.HasValue ? (difference.Value * 100).ToString("+0.0;-0.0;0") +
                    " pts " + metric : "No " + metric + " comparison";
                if (row.Platform != null)
                    return row.Platform.Owner.Name + gap + StoreSummary(row.Platform, gap) + "\n" + users + gap +
                        comparison + gap + ((row.Share - book.Share(own)) * 100).ToString("+0.0;-0.0;0") + " pts share";
                return p.DevCompany.Name + "\n" + (wide ? "\n" : "") + users + gap + comparison + gap +
                    (p.Price == own.Price ? "Same price" : Math.Abs(p.Price - own.Price).Currency() +
                    (p.Price > own.Price ? " more" : " less"));
            }
            SoftwareUpdate patch = PatchQueue.FindUpdate(GameSettings.Instance.MyCompany, p);
            SupportWork support = patches.SupportFor(p);
            string status = support == null ? "No independent support" :
                support.Paused ? "Support paused" : support.DevTeams.Count == 0 ? "Support unassigned" :
                "Support: " + string.Join(", ", new System.Collections.Generic.List<string>(support.DevTeams).ToArray());
            if (patch != null)
                status += gap + (patch.Paused ? "Update paused" : "Update in progress") +
                    (patch.FixBugs ? ": " + (int)patch.FixedBugs + " fixed" : "");
            if (row.Platform != null)
                return StoreSummary(row.Platform, gap) + gap + StoreIncome(wide, gap) + "\n" + status;
            string sales = "Profit  " + (p.Sum - p.Loss).Currency() + gap + "Units sold  " + Portfolio.Units(p).ToString("N0") +
                gap + "Digital units  " + Portfolio.DigitalUnits(p).ToString("N0") + gap + "Refunds  " + p.RefundSum.ToString("N0");
            if (!wide)
                return sales + "\n" + status;
            return p.Category.GetPrettyName() + "\nReleased  " + p.Release + "\n\n" + sales +
                "\nIn stock  " + p.PhysicalCopies.ToString("N0") + "\nMarketing  " +
                SoftwareType.GetAwarenessLabel(p.GetAwareness()) + "\n\n" + status;
        }
    }
}
