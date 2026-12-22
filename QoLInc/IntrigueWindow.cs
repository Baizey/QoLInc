using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace QoLInc
{
    internal class IntrigueWindow : MarketWindow
    {
        private const int PageSize = 8;
        private readonly RivalCouncil council;
        private readonly Text[] people = new Text[PageSize];
        private readonly Text[] actions = new Text[PageSize];
        private readonly Image[] stripes = new Image[PageSize];
        private RectTransform panel;
        private Button mode, toggle, back, next;
        private Text status, pages;
        private bool history, confirm;
        private int page, month;
        private Vector2 size;
        private float refreshAt;

        public IntrigueWindow(RivalCouncil council)
        {
            this.council = council;
        }

        private Button Button(string label, UnityEngine.Events.UnityAction click, int x, int width)
        {
            Button b = ManagerUI.Button(panel.gameObject, label, click);
            ManagerUI.Place(b, x, 10, width, 28);
            return b;
        }

        public override void Open()
        {
            window = WindowManager.SpawnWindow();
            window.StartHidden = false;
            window.OnlyHide = false;
            window.ShowCentered = true;
            window.SavePosition = false;
            window.NonLocTitle = "Corporate Intrigue";
            window.MinSize = new Vector2(840, 500);
            window.GetComponent<RectTransform>().sizeDelta = new Vector2(990, 550);
            window.gameObject.SetActive(true);
            panel = window.MainPanel.GetComponent<RectTransform>();
            mode = Button("Activity", delegate {
                if (confirm) confirm = false;
                else { history = !history; page = 0; }
                Refresh();
            }, 10, 112);
            toggle = Button("Enable", Toggle, 130, 126);
            status = ManagerUI.Label(panel.gameObject, 14, TextAnchor.MiddleLeft);
            for (int i = 0; i < PageSize; i++)
            {
                GameObject row = ManagerUI.Panel(panel.gameObject, "Board").gameObject;
                stripes[i] = row.AddComponent<Image>();
                stripes[i].raycastTarget = false;
                people[i] = ManagerUI.Label(row, 14, TextAnchor.MiddleLeft);
                actions[i] = ManagerUI.Label(row, 14, TextAnchor.MiddleLeft);
            }
            back = Button("Previous", delegate { page--; Refresh(); }, 0, 100);
            next = Button("Next", delegate { page++; Refresh(); }, 0, 100);
            pages = ManagerUI.Label(panel.gameObject, 14, TextAnchor.MiddleCenter);
            Refresh();
        }

        private void Toggle()
        {
            if (!Visible() || !QoLMeta.Playing() || !RivalCouncil.Available(GameSettings.Instance)) return;
            if (confirm || council.Enabled)
            {
                council.Enabled = !council.Enabled;
                confirm = false;
            }
            else confirm = true;
            Refresh();
        }

        private static int Month()
        {
            SDateTime now = SDateTime.Now();
            return now.Year * 12 + now.Month;
        }

        public override void Update()
        {
            if (!window.IsCollapsed && (size != panel.rect.size || month != Month() ||
                (!history && Time.unscaledTime >= refreshAt))) Refresh();
        }

        private static int Compare(BoardPlan left, BoardPlan right)
        {
            int deals = (right.Deal != null).CompareTo(left.Deal != null);
            if (deals != 0) return deals;
            int stores = (right.Lead.Company.Distribution != null).CompareTo(left.Lead.Company.Distribution != null);
            if (stores != 0) return stores;
            return right.Lead.Company.Money.CompareTo(left.Lead.Company.Money);
        }

        private static string Decision(BoardPlan plan)
        {
            string action = plan.Pricing();
            if (plan.Deal != null) action += (action == "" ? "" : "\n") + "Buy " + plan.Purchase();
            if (action == "") action = "Hold · " + plan.Lead.Company.Money.Currency() + " cash";
            return action;
        }

        private void Refresh()
        {
            size = panel.rect.size;
            month = Month();
            refreshAt = Time.unscaledTime + 5f;
            mode.GetComponentInChildren<Text>().text = confirm ? "Cancel" : history ? "Executives" : "Activity";
            toggle.GetComponentInChildren<Text>().text = council.Enabled ? "Disable" : confirm ? "Confirm" : "Enable";
            ManagerUI.Place(status, 268, 10, size.x - 278, 28);
            status.text = confirm ? "Rivals may trade shares and change fees on your deals. Disabling won’t undo changes." :
                (council.Enabled ? "Active" : "Off") + (history ? "   ·   Recent decisions" : "   ·   Next month’s plans (preview)");
            List<BoardPlan> plans = history ? null : council.Preview(GameSettings.Instance, month + 1);
            if (!history) plans.Sort(Compare);
            int count = history ? council.History.Count : plans.Count;
            int total = Math.Max(1, (count + PageSize - 1) / PageSize);
            page = Math.Max(0, Math.Min(page, total - 1));
            float height = (size.y - 90) / PageSize;
            for (int i = 0; i < PageSize; i++)
            {
                int index = page * PageSize + i;
                bool empty = index == 0 && count == 0;
                bool visible = empty || index < count;
                stripes[i].gameObject.SetActive(visible);
                if (!visible) continue;
                ManagerUI.Place(stripes[i], 10, 46 + i * height, size.x - 20, height - 2);
                stripes[i].color = new Color(1, 1, 1, i % 2 == 0 ? .18f : .07f);
                float split = history || empty ? size.x - 20 : size.x * .41f;
                ManagerUI.Place(people[i], 8, 0, split - 16, height - 2);
                actions[i].gameObject.SetActive(!history && !empty);
                if (empty) people[i].text = history ? "No decisions recorded yet." : "No independent rivals.";
                else if (history) people[i].text = council.History[index];
                else
                {
                    BoardPlan plan = plans[index];
                    Executive lead = plan.Lead;
                    people[i].text = lead.Company.Name + " · " + lead.Company.LeadDesigner.FullName + "\n" +
                        lead.Style + (lead.Scout ? " · Talent scout" : " · Audience first") +
                        (lead.Stubborn ? " · Stubborn" : "");
                    ManagerUI.Place(actions[i], split, 0, size.x - split - 28, height - 2);
                    actions[i].text = Decision(plan);
                }
            }
            float mid = size.x / 2;
            ManagerUI.Place(back, mid - 156, size.y - 38, 100, 28);
            ManagerUI.Place(next, mid + 56, size.y - 38, 100, 28);
            ManagerUI.Place(pages, mid - 50, size.y - 38, 100, 28);
            back.interactable = page > 0;
            next.interactable = page + 1 < total;
            pages.text = (page + 1) + " / " + total;
        }
    }
}
