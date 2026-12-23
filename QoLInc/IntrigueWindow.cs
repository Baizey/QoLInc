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
        private readonly ChatAccount account;
        private readonly Action<bool> change;
        private readonly Action openShares;
        private Button login, log, offers;
        private bool record;
        private string displayedLink;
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

        public IntrigueWindow(RivalCouncil council, ChatAccount account, Action<bool> change, Action openShares)
        {
            this.openShares = openShares;
            this.account = account;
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
            account.Open();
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
            login = Button("Sign out", delegate {
                if (displayedLink != account.Link) { Refresh(); return; }
                if (displayedLink != null) GUIUtility.systemCopyBuffer = displayedLink;
                else if (!confirm && !council.Enabled() && account.Ready) account.Click();
                Refresh();
            }, 0, 100);
            log = Button("Record: off", delegate {
                if (!confirm && !council.Enabled()) record = !record;
                Refresh();
            }, 0, 106);
            offers = Button("Offers", delegate {
                if (Visible() && council.Enabled() && QoLMeta.Playing() && RivalCouncil.Available(GameSettings.Instance))
                    openShares();
            }, 0, 130);
            pages = ManagerUI.Label(panel.gameObject, 14, TextAnchor.MiddleCenter);
            Refresh();
        }

        private void Toggle()
        {
            if (!Visible() || !QoLMeta.Playing() || !RivalCouncil.Available(GameSettings.Instance)) return;
            if (!council.Enabled() && !account.Ready)
            {
                confirm = false;
                account.Click();
            }
            else if (confirm || council.Enabled())
            {
                change(record);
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
                Time.unscaledTime >= refreshAt)) Refresh();
        }

        private static int Compare(Executive left, Executive right)
        {
            int stores = (right.Store != null).CompareTo(left.Store != null);
            if (stores != 0) return stores;
            int cash = right.Company.Money.CompareTo(left.Company.Money);
            return cash != 0 ? cash : left.Company.ID.CompareTo(right.Company.ID);
        }

        private void Bind(int i, Executive actor)
        {
            SimulatedCompany company = actor.Company;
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
            mode.GetComponentInChildren<Text>().text = confirm ? "Cancel" : history ? "Companies" : "Activity";
            toggle.GetComponentInChildren<Text>().text = council.Enabled() ? "Stop Codex" : confirm ? "Confirm" :
                account.CanCancel ? "Cancel login" : account.Busy ? "Please wait" : account.RemovalFailed ? "Retry sign out" :
                account.Ready ? "Start Codex" : "Sign in";
            ManagerUI.Place(status, 268, 3, size.x - 278, 40);
            string logging = record ? " + local log" : "";
            List<Executive> plans = RivalCouncil.Executives(GameSettings.Instance);
            if (!history) plans.Sort(Compare);
            toggle.interactable = council.Enabled() || account.CanCancel || !account.Busy;
            string session = account.Login.RemovalPending ? " · Keyring save unconfirmed" :
                !account.Login.Persistent ? " · Session only" : "";
            string firms = plans.Count == 1 ? "1 executive" : plans.Count + " executives";
            status.text = confirm ? "Override strategy for current and future rivals · " + CodexApi.Model + " monthly until stopped" + logging +
                "\nUse your plan and share staff, plans, finances, R&D and markets with OpenAI? Actions persist." :
                account.RemovalFailed ? "Could not confirm removal · Unlock the keyring and retry" :
                account.Message ?? (firms + " · " +
                    (account.Ready ? CodexApi.Model + session + " · " + council.Status : "Sign in with ChatGPT · Remember via desktop keyring"));
            displayedLink = account.Link;
            login.GetComponentInChildren<Text>(true).text = displayedLink != null ? "Copy link" : "Sign out";
            login.gameObject.SetActive(!confirm && !council.Enabled() && (account.Ready || displayedLink != null));
            log.GetComponentInChildren<Text>(true).text = record ? "Record: on" : "Record: off";
            log.gameObject.SetActive(!confirm && !council.Enabled() && account.Ready);
            ManagerUI.Place(login, size.x - 110, size.y - 38, 100, 28);
            ManagerUI.Place(log, size.x - 224, size.y - 38, 106, 28);
            offers.gameObject.SetActive(council.Enabled());
            if (council.Enabled())
            {
                offers.GetComponentInChildren<Text>(true).text = "Offers (" + council.Shares.Incoming(GameSettings.Instance.MyCompany) + ")";
                ManagerUI.Place(offers, size.x - 140, size.y - 38, 130, 28);
            }
            List<SimulatedCompany> vacant = history ? null : RivalCouncil.Vacancies(GameSettings.Instance);
            int count = history ? council.History.Count : plans.Count + vacant.Count;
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
                actions[i].gameObject.SetActive(!history && !empty && index < plans.Count);
                if (empty) people[i].text = history ? "No decisions recorded yet." : "No independent rivals.";
                else if (history) people[i].text = council.History[index];
                else if (index >= plans.Count)
                    people[i].text = vacant[index - plans.Count].Name + "\nWaiting for a lead designer";
                else
                {
                    ManagerUI.Place(actions[i], split, 0, size.x - split - 28, height - 2);
                    Bind(i, plans[index]);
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
