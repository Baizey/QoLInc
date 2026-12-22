using System;
using UnityEngine.UI;

namespace QoLInc
{
    // Use the native checkbox and click routing. Rows are pooled, so resolve
    // their subjects again after sorting, filtering and scrolling.
    // The game's Mono runtime rejects access to the private cell array on
    // a generic base class. Only the native column registration needs T.
    internal abstract class ToggleColumn
    {
        private GUIListView list;
        private GUIColumn column;
        private Cell[] cells = new Cell[0];

        public void Update(GUIListView table)
        {
            if (list != table || column == null)
            {
                Detach();
                list = table;
                Attach(table);
            }
            if (!column.isActiveAndEnabled || !column.ContentPanel.activeInHierarchy)
                return;
            if (cells.Length != column.Items.Count)
                cells = new Cell[column.Items.Count];
            int scroll = list.Scroll;
            for (int i = 0; i < cells.Length && scroll + i < list.ActualItems.Count; i++)
            {
                GUIListItem item = column.Items[i];
                object row = list.ActualItems[scroll + i];
                if (!item.gameObject.activeSelf || row == null)
                    continue;
                if (cells[i] == null || cells[i].Item != item)
                    cells[i] = CreateCell(item);
                cells[i].Bind(row);
            }
        }

        protected abstract void Attach(GUIListView table);
        protected abstract Cell CreateCell(GUIListItem item);

        protected void Add<T>(string key, string header, float width, GUIColumn after,
            Func<T, bool> read, Action<T, bool> write, string title, string description) where T : class
        {
            list.AddColumn(new GUIListView.ColumnDefinition<T>(header, read, true, width, write));
            column = list.GUIColumns[list.GUIColumns.Count - 1];
            column.name = key;
            column.Header.text = header;
            SetTip(column.TipPanel, title, description);
            if (after != null)
            {
                list.GUIColumns.Remove(column);
                list.GUIColumns.Insert(list.GUIColumns.IndexOf(after) + 1, column);
                column.transform.SetSiblingIndex(after.transform.GetSiblingIndex() + 1);
            }
            if (Options.GetColumnWidth(list.SpecialID + key, out width))
                column.layoutElement.preferredWidth = width;
            column.LoadActiveState();
            list.LoadOrder();
            LayoutRebuilder.ForceRebuildLayoutImmediate(list.ContentRect);
            list.UpdateElements(false);
        }

        public virtual void Detach()
        {
            if (list != null && column != null)
            {
                if (list.LastSort == column)
                    list.LastSort = null;
                column.DeactivateFilter();
                list.GUIColumns.Remove(column);
                column.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(column.gameObject);
            }
            list = null;
            column = null;
            cells = new Cell[0];
        }

        private static void SetTip(GUIToolTipper tip, string title, string description)
        {
            tip.Localize = false;
            tip.OnlyLocalizeDescription = false;
            tip.ToolTipValue = title;
            tip.TooltipDescription = description;
            tip.UpdateTip();
        }

        protected abstract class Cell
        {
            public readonly GUIListItem Item;
            private readonly GUIToolTipper tip;
            private readonly Toggle toggle;

            protected Cell(GUIListItem item)
            {
                Item = item;
                tip = item.GetComponent<GUIToolTipper>();
                toggle = item.GetComponentInChildren<Toggle>();
            }

            public abstract void Bind(object row);

            protected void Show(bool value, bool allowed, string title, string description)
            {
                Item.SetValue(value);
                if (toggle != null)
                    toggle.interactable = allowed;
                SetTip(tip, title, description);
            }
        }
    }
}
