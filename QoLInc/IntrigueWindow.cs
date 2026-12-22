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
        private readonly Func<string> greeting;
        private readonly Action<string> change;
        private string offered;
        private readonly Button[] select = new Button[PageSize];
        private readonly Executive[] bound = new Executive[PageSize];
        private readonly Text[] people = new Text[PageSize];
        private readonly Text[] actions = new Text[PageSize];
        private readonly Image[] stripes = new Image[PageSize];
        private RectTransform panel;
        private Button mode, toggle, back, next, addAll, clear;
        private Text status, pages;
        private bool history, confirm;
        private int page, month;
        private Vector2 size;
        private float refreshAt;

        public IntrigueWindow(RivalCouncil council, Func<string> greeting, Action<string> change)
        {
            this.greeting = greeting;
            this.change = change;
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
            toggle = Button("Start Codex", Toggle, 130, 126);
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
            addAll = Button("Add all", delegate { Bulk(true); }, 10, 90);
            clear = Button("Clear", delegate { Bulk(false); }, 108, 80);
            pages = ManagerUI.Label(panel.gameObject, 14, TextAnchor.MiddleCenter);
            Refresh();
        }

        private void Bulk(bool add)
        {
            if (history || confirm || council.Enabled() || !Visible() || !QoLMeta.Playing()) return;
            if (add) council.AddAll(GameSettings.Instance);
            else council.ClearSelection();
            Refresh();
        }

        private void Toggle()
        {
            if (!Visible() || !QoLMeta.Playing() || !RivalCouncil.Available(GameSettings.Instance)) return;
            if (confirm || council.Enabled())
            {
                change(offered);
                confirm = false;
            }
            else
            {
                council.RefreshDraft(GameSettings.Instance);
                if (council.Selected.Count == 0) { Refresh(); return; }
                offered = greeting();
                confirm = true;
            }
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
                Time.unscaledTime >= refreshAt)) Refresh();
        }

        private static int Compare(Executive left, Executive right)
        {
            int stores = (right.Store != null).CompareTo(left.Store != null);
            if (stores != 0) return stores;
            int cash = right.Company.Money.CompareTo(left.Company.Money);
            return cash != 0 ? cash : left.Company.ID.CompareTo(right.Company.ID);
        }

        private void Bind(int i, Executive actor, float height)
        {
            SimulatedCompany company = actor.Company;
            if (bound[i] == null || bound[i].Company != company || bound[i].Lead != actor.Lead)
            {
                // Never rebind an in-flight pointer press to another executive.
                if (select[i] != null) UnityEngine.Object.Destroy(select[i].gameObject);
                bound[i] = actor;
                select[i] = ManagerUI.Button(stripes[i].gameObject, "Add", delegate {
                    if (council.Enabled() || confirm || !Visible()) return;
                    if (!council.Selected.Remove(company))
                        council.Selected.Add(company, actor.Lead);
                    Refresh();
                });
            }
            bool chosen = council.IsSelected(actor);
            select[i].gameObject.SetActive(true);
            select[i].interactable = !council.Enabled() && !confirm;
            select[i].GetComponentInChildren<Text>().text = chosen ? "Selected" : "Add";
            ManagerUI.Place(select[i], size.x - 124, (height - 28) / 2, 94, 26);
            people[i].text = company.Name + " · " + actor.Lead.FullName + "\n" +
                String.Join(" · ", actor.Lead.PersonalityTraits ?? new string[0]);
            actions[i].text = company.Money.Currency() + " cash · " + actor.Lead.Creativity.ToString("P0") + " creativity" +
                (actor.Store == null ? "" : " · " + actor.Store.GetCut().ToString("P1") + " fee") + "\n" + council.RecordFor(actor).Minute;
        }

        private void Refresh()
        {
            size = panel.rect.size;
            month = Month();
            refreshAt = Time.unscaledTime + 1f;
            mode.GetComponentInChildren<Text>().text = confirm ? "Cancel" : history ? "Executives" : "Activity";
            toggle.GetComponentInChildren<Text>().text = council.Enabled() ? "Stop Codex" : confirm ? "Confirm" : "Start Codex";
            ManagerUI.Place(status, 268, 3, size.x - 278, 40);
            string logging = offered != null && offered.EndsWith(":record") ? " + local log" : "";
            List<Executive> plans = history ? null : RivalCouncil.Executives(GameSettings.Instance);
            bool editing = !history && !confirm && !council.Enabled();
            if (editing) council.RefreshDraft(GameSettings.Instance);
            if (!history) plans.Sort(Compare);
            int selected = council.Selected.Count;
            toggle.interactable = council.Enabled() || selected > 0;
            status.text = confirm ? selected + " selected · Share plans, accounts, staff, R&D and markets monthly via OpenAI" + logging + "?\nLead changes, launches, R&D, trades, spending, prices and existing deal fees persist." :
                selected + (history ? "" : "/" + plans.Count) + " selected    ·    " + council.Status;
            addAll.gameObject.SetActive(!history);
            clear.gameObject.SetActive(!history);
            addAll.interactable = editing && selected < plans.Count;
            clear.interactable = editing && selected > 0;
            ManagerUI.Place(addAll, 10, size.y - 38, 90, 28);
            ManagerUI.Place(clear, 108, size.y - 38, 80, 28);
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
                if (select[i] != null) select[i].gameObject.SetActive(false);
                if (empty) people[i].text = history ? "No decisions recorded yet." : "No independent rivals.";
                else if (history) people[i].text = council.History[index];
                else
                {
                    ManagerUI.Place(actions[i], split, 0, size.x - split - 132, height - 2);
                    Bind(i, plans[index], height);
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
