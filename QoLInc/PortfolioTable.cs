using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace QoLInc
{
    // Only the visible slice has Unity controls, even with every market expanded.
    internal class PortfolioTable
    {
        private class Column
        {
            public readonly string Name;
            public readonly int Weight;
            public readonly Func<ReleaseRow, string> Format;
            public readonly Func<SoftwareProduct, double?> Sort;
            public Button Header;
            public Button Option;
            public float X;
            public float Width;

            public Column(string title, int weight, Func<ReleaseRow, string> format, Func<SoftwareProduct, double?> sort)
            {
                Name = title;
                Weight = weight;
                Format = format;
                Sort = sort;
            }
        }

        private const int RowHeight = 42;
        private const int HeaderHeight = 28;
        private const int BarWidth = 18;
        private const string SettingsKey = "ProductManagerColumns";
        private readonly AutoPatches mod;
        private readonly Portfolio book;
        private readonly PatchQueue patches;
        private readonly Action changed;
        private readonly ScrollRect scroll;
        private readonly RectTransform root;
        private readonly RectTransform options;
        private readonly List<RowView> pool = new List<RowView>();
        private readonly Column[] columns;
        private readonly Column trend;
        private readonly Column patch;
        private readonly Button name;
        private int mask;
        private int first = -1;
        private float nameWidth;
        private float width;
        private int visibleRows;
        private int sortIndex;
        private bool descending;

        public PortfolioTable(GameObject parent, AutoPatches mod, Portfolio book, PatchQueue patches, Action changed)
        {
            this.mod = mod;
            this.book = book;
            this.patches = patches;
            this.changed = changed;
            root = ManagerUI.Panel(parent, "Releases");
            options = ManagerUI.Panel(parent, "Columns");
            options.gameObject.SetActive(false);
            trend = new Column("Units / mo", 100, null, null);
            Column users = new Column("Users", 94, r => r.Product.Userbase.ToString("N0"), p => p.Userbase);
            patch = new Column("Auto patch", 80, null, null);
            columns = new Column[] {
                new Column("Review", 71, Score, book.ReviewOrReach),
                users,
                trend,
                new Column("Share", 68, r => r.Share.ToString("P1"), p => book.Share(p)),
                new Column("Price", 75, r => r.Platform == null ? r.Product.Price.Currency() : "",
                    p => book.IsPlatform(p) ? (double?)null : p.Price),
                new Column("Past day", 101, PastDay, book.PastDay),
                new Column("Bugs", 55, r => r.Rival ? "" : r.Product.FixableBugs.ToString(), p => p.FixableBugs),
                patch
            };
            mask = mod.LoadSetting<int>(SettingsKey, (1 << columns.Length) - 1);
            sortIndex = Array.IndexOf(columns, users);
            descending = (mask & (1 << sortIndex)) != 0;
            if (!descending)
                sortIndex = -1;
            book.Order = Compare;
            name = ManagerUI.Button(root.gameObject, "Product", delegate { Sort(-1); });
            for (int i = 0; i < columns.Length; i++)
                BuildColumn(i);

            RectTransform viewport = ManagerUI.Panel(root.gameObject, "Viewport");
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = RowHeight * 2;
            scroll.content = ManagerUI.Panel(viewport.gameObject, "Rows");
            ManagerUI.Place(scroll.content, 0, 0, 0, 0);
            Scrollbar bar = WindowManager.SpawnScrollBar();
            bar.transform.SetParent(root, false);
            bar.SetDirection(Scrollbar.Direction.BottomToTop, true);
            scroll.verticalScrollbar = bar;
        }

        private string Score(ReleaseRow row)
        {
            double? score = book.ReviewOrReach(row.Product);
            string label = row.Platform == null ? "" : "Reach\n";
            return label + (score.HasValue ? score.Value.ToString("P1") : "–");
        }

        private string PastDay(ReleaseRow row)
        {
            if (row.Rival) return "";
            double? amount = book.PastDay(row.Product);
            string label = row.Platform == null ? "" : "Net fees\n";
            return label + (amount.HasValue ? amount.Value.Currency() : "–");
        }

        private void BuildColumn(int index)
        {
            Column col = columns[index];
            col.Header = ManagerUI.Button(root.gameObject, col.Name, delegate { Sort(index); });
            col.Header.interactable = col.Sort != null;
            col.Option = ManagerUI.Button(options.gameObject, "", delegate {
                mask ^= 1 << index;
                mod.SaveSetting<int>(SettingsKey, mask);
                if (sortIndex == index)
                    Sort(-1);
                else
                    changed();
            });
        }

        private void Sort(int index)
        {
            descending = sortIndex == index ? !descending : index >= 0;
            sortIndex = index;
            book.Rebuild();
            Top();
            changed();
        }

        private int Compare(SoftwareProduct a, SoftwareProduct b)
        {
            int order;
            if (sortIndex < 0)
                order = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
            else
            {
                Column col = columns[sortIndex];
                double? left = col.Sort(a);
                double? right = col.Sort(b);
                if (left.HasValue != right.HasValue)
                    return left.HasValue ? -1 : 1;
                order = Nullable.Compare(left, right);
            }
            return descending ? -order : order;
        }

        public void Top()
        {
            scroll.StopMovement();
            scroll.content.anchoredPosition = Vector2.zero;
        }

        public void Layout(float available, float height, float top, bool edit, float fullWidth)
        {
            width = available - BarWidth;
            ManagerUI.Place(root, 10, top, available, height);
            ManagerUI.Place(options, 10, 43, fullWidth, 28);
            options.gameObject.SetActive(edit);
            int total = 186;
            for (int i = 0; i < columns.Length; i++)
                if ((mask & (1 << i)) != 0)
                    total += columns[i].Weight;
            float scale = width / total;
            nameWidth = 186 * scale;
            float x = nameWidth;
            ManagerUI.Place(name, 0, 0, x - 1, HeaderHeight);
            Caption(name, "Product", -1);
            for (int i = 0; i < columns.Length; i++)
            {
                Column col = columns[i];
                bool enabled = (mask & (1 << i)) != 0;
                float slot = fullWidth / columns.Length;
                ManagerUI.Place(col.Option, slot * i, 0, slot - 2, 26);
                col.Option.GetComponentInChildren<Text>(true).text = (enabled ? "− " : "+ ") + col.Name;
                col.Header.gameObject.SetActive(enabled);
                col.X = x;
                col.Width = enabled ? col.Weight * scale : 0;
                if (enabled)
                {
                    ManagerUI.Place(col.Header, x, 0, col.Width - 1, HeaderHeight);
                    Caption(col.Header, col.Name, i);
                    x += col.Width;
                }
            }
            float view = height - HeaderHeight;
            ManagerUI.Place(scroll, 0, HeaderHeight, width, view);
            ManagerUI.Place(scroll.verticalScrollbar, width, HeaderHeight, BarWidth, view);
            visibleRows = Mathf.CeilToInt(view / RowHeight) + 1;
            while (pool.Count < visibleRows)
                pool.Add(new RowView(this));
            scroll.content.sizeDelta = new Vector2(width, book.Rows.Count * RowHeight);
            float offset = Mathf.Clamp(scroll.content.anchoredPosition.y, 0, Math.Max(0, scroll.content.sizeDelta.y - view));
            scroll.content.anchoredPosition = new Vector2(0, offset);
            first = -1;
            Scroll();
        }

        private void Caption(Button button, string text, int index)
        {
            button.GetComponentInChildren<Text>().text = text + (sortIndex == index ? (descending ? " ↓" : " ↑") : "");
        }

        public void Scroll()
        {
            int start = Math.Max(0, Mathf.FloorToInt(scroll.content.anchoredPosition.y / RowHeight));
            if (first == start)
                return;
            first = start;
            for (int i = 0; i < pool.Count; i++)
                pool[i].Bind(i < visibleRows ? first + i : -1);
        }

        private class RowView
        {
            private readonly PortfolioTable table;
            private readonly Image background;
            private readonly Button expand;
            private readonly Text title;
            private readonly Text subtitle;
            private readonly Text[] values;
            private readonly SalesBars graph;
            private readonly Toggle toggle;
            private readonly ReleasePress selectPress;
            private readonly ReleasePress expandPress;
            private readonly ReleasePress patchPress;
            private ReleaseRow row;

            public RowView(PortfolioTable table)
            {
                this.table = table;
                GameObject obj = ManagerUI.Panel(table.scroll.content.gameObject, "Release").gameObject;
                background = obj.AddComponent<Image>();
                Button select = obj.AddComponent<Button>();
                select.targetGraphic = background;
                select.onClick.AddListener(Select);
                expand = ManagerUI.Button(obj, "+", Expand);
                title = ManagerUI.Label(obj, 15, TextAnchor.MiddleLeft);
                subtitle = ManagerUI.Label(obj, 12, TextAnchor.MiddleLeft);
                values = new Text[table.columns.Length];
                for (int i = 0; i < values.Length; i++)
                    if (table.columns[i].Format != null)
                        values[i] = ManagerUI.Label(obj, 14, TextAnchor.MiddleCenter);
                graph = new SalesBars(obj);
                toggle = ManagerUI.Check(obj, "");
                toggle.group = null;
                selectPress = obj.AddComponent<ReleasePress>();
                expandPress = expand.gameObject.AddComponent<ReleasePress>();
                patchPress = toggle.gameObject.AddComponent<ReleasePress>();
            }

            private void Select()
            {
                if (!selectPress.Accept(row))
                    return;
                table.book.Selected = row;
                table.changed();
            }

            private void Expand()
            {
                if (!expandPress.Accept(row) || !row.CanExpand)
                    return;
                table.book.Toggle(row.Owner);
                table.changed();
            }

            private void AutoPatch(bool enabled)
            {
                if (!QoLMeta.Playing())
                    return;
                Company player = GameSettings.Instance.MyCompany;
                if (patchPress.Accept(row) && row.CanManage(player))
                {
                    table.patches.Refresh(player);
                    table.patches.SetEnabled(row.Product, enabled);
                }
                table.changed();
            }

            public void Bind(int index)
            {
                row = index >= 0 && index < table.book.Rows.Count ? table.book.Rows[index] : null;
                selectPress.Target = expandPress.Target = patchPress.Target = row;
                background.gameObject.SetActive(row != null);
                if (row == null)
                    return;
                SoftwareProduct product = row.Product;
                ManagerUI.Place(background, 0, index * RowHeight, table.width, RowHeight - 1);
                background.color = row == table.book.Selected ? new Color(0.35f, 0.75f, 0.40f, 0.38f) :
                    row.Rival ? new Color(0.35f, 0.45f, 0.55f, 0.12f) : new Color(1, 1, 1, 0.16f);
                expand.gameObject.SetActive(row.CanExpand);
                if (row.CanExpand)
                {
                    ManagerUI.Place(expand, 4, 8, 24, 24);
                    expand.GetComponentInChildren<Text>().text = row.Expanded ? "−" : "+";
                }
                int indent = row.Rival ? 50 : 34;
                ManagerUI.Place(title, indent, 1, table.nameWidth - indent - 4, 21);
                ManagerUI.Place(subtitle, indent, 21, table.nameWidth - indent - 4, 17);
                title.text = product.Name;
                title.fontStyle = row.Rival ? FontStyle.Normal : FontStyle.Bold;
                subtitle.text = row.Platform == null ? (row.Rival ? product.DevCompany.Name : product.Category.GetPrettyName()) :
                    (row.Rival ? row.Platform.Owner.Name : "Store") + " · " + row.Platform.GetCut().ToString("P1") + " cut";
                for (int i = 0; i < values.Length; i++)
                {
                    Column col = table.columns[i];
                    if (col.Format == null)
                        continue;
                    bool visible = col.Width > 0;
                    values[i].gameObject.SetActive(visible);
                    if (visible)
                    {
                        ManagerUI.Place(values[i], col.X + 2, 0, col.Width - 4, RowHeight);
                        values[i].text = col.Format(row);
                    }
                }
                graph.Bind(product, row.Rival, table.trend.X + 7, 8, row.Platform == null ? table.trend.Width - 14 : 0, 25);
                bool show = !row.Rival && table.patch.Width > 0;
                toggle.gameObject.SetActive(show);
                if (show)
                {
                    ManagerUI.Place(toggle, table.patch.X + table.patch.Width / 2 - 11, 10, 22, 22);
                    toggle.interactable = table.patches.Available(product);
                    toggle.onValueChanged.RemoveListener(AutoPatch);
                    toggle.isOn = table.patches.Enabled(product);
                    toggle.onValueChanged.AddListener(AutoPatch);
                }
            }
        }
    }
}
