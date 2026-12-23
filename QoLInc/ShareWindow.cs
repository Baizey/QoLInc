using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QoLInc
{
    internal class ShareWindow : MarketWindow
    {
        private enum Tab { Inbox, Sent, Buy, Sell, Recent }
        private const int PageSize = 6;
        private const string Unavailable = "The holding or terms are no longer available. Review current offers and limits.";

        // Quotes are rebuilt as the market moves. Pin the actual holding and all three
        // parties, not the row, stock issuer or company name. Replies also pin the terms.
        private sealed class Target
        {
            public readonly Company Buyer, Holder, Issuer;
            public readonly NewStock Block;
            public readonly ShareOffer Offer;
            public readonly uint Id, Shares, Total;
            public readonly string Deadline;
            private readonly Company sender, receiver;

            public Target(NewStock holding)
            {
                Block = holding;
                Holder = holding.Buyer;
                Issuer = holding.Seller;
            }

            public Target(ShareQuote quote, ShareOffer offer)
            {
                Buyer = quote.Buyer;
                Holder = quote.Holder;
                Issuer = quote.Issuer;
                Block = quote.Block;
                Offer = offer;
                if (offer == null) return;
                Id = offer.Id;
                Shares = offer.Shares;
                Total = offer.Total;
                Deadline = offer.Deadline;
                sender = offer.Sender;
                receiver = offer.Receiver;
            }

            public bool Matches(ShareQuote quote, ShareOffer offer)
            {
                return ReferenceEquals(Block, quote.Block) && ReferenceEquals(Buyer, quote.Buyer) &&
                    ReferenceEquals(Holder, quote.Holder) && ReferenceEquals(Issuer, quote.Issuer) &&
                    ReferenceEquals(Offer, offer) && (offer == null || (offer.Id == Id && offer.Shares == Shares &&
                    offer.Total == Total && offer.Deadline == Deadline && ReferenceEquals(sender, offer.Sender) &&
                    ReferenceEquals(receiver, offer.Receiver)));
            }
        }

        private readonly RivalCouncil council;
        private readonly NewStock focus;
        private readonly uint quantity;
        private GameSettings game;
        private Company me;
        private GameObject root, list, detail, editor;
        private readonly Button[] tabs = new Button[5];
        private readonly Image[] rows = new Image[PageSize];
        private readonly Text[] firms = new Text[PageSize], terms = new Text[PageSize];
        private readonly Button[] choose = new Button[PageSize];
        private readonly Target[] targets = new Target[PageSize];
        private Tab tab;
        private int page;
        private float refreshAt;
        private Button previous, next, market, propose, counter, accept, decline, withdraw, cancel, confirm;
        private Button privateChoice, privateSale;
        private Text cash, status, pages, heading, issuer, buyer, seller, reference, buyerCash, sellerCash;
        private Text original, limits, shareLabel, totalLabel, prompt;
        private InputField shares, total;
        private Target selected, privateTarget;
        private ShareQuote current;
        private double reviewedPrivateTotal;

        public ShareWindow(RivalCouncil council, NewStock focus, uint quantity)
        {
            this.council = council;
            this.focus = focus;
            this.quantity = quantity;
        }

        private static Text Label(GameObject parent, int x, int y, int width, int height)
        {
            Text text = ManagerUI.Label(parent, 15, TextAnchor.MiddleLeft);
            ManagerUI.Place(text, x, y, width, height);
            return text;
        }

        private static Button Button(GameObject parent, string title, int x, int y, int width, UnityAction click)
        {
            Button button = ManagerUI.Button(parent, title, click);
            ManagerUI.Place(button, x, y, width, 28);
            return button;
        }

        private InputField Number(int x)
        {
            InputField field = WindowManager.SpawnInputbox();
            field.transform.SetParent(editor.transform, false);
            // Reject invalid pasted values as a whole; never strip digits, signs or decimal points.
            field.contentType = InputField.ContentType.Standard;
            field.characterLimit = 0;
            field.textComponent.supportRichText = false;
            field.onValueChanged.AddListener(delegate { Validate(); });
            ManagerUI.Place(field, x, 0, 152, 28);
            return field;
        }

        public override void Open()
        {
            game = GameSettings.Instance;
            if (!council.Enabled() || !RivalCouncil.Available(game)) return;
            me = game.MyCompany;
            window = WindowManager.SpawnWindow();
            window.StartHidden = false;
            window.OnlyHide = false;
            window.ShowCentered = true;
            window.SavePosition = false;
            window.NonLocTitle = "Share negotiations";
            window.MinSize = new Vector2(854, 486);
            window.GetComponent<RectTransform>().sizeDelta = window.MinSize;
            if (window.SizeButton != null) window.SizeButton.SetActive(false);
            window.gameObject.SetActive(true);
            root = window.MainPanel.gameObject;
            for (int i = 0; i < tabs.Length; i++)
            {
                Tab view = (Tab)i;
                tabs[i] = Button(root, view.ToString(), 12 + i * 103, 10, 96, delegate { Browse(view, 0); });
            }
            cash = Label(root, 532, 8, 294, 32);
            cash.alignment = TextAnchor.MiddleRight;
            status = Label(root, 14, 396, 604, 40);
            privateChoice = Button(root, "Sell to private investors…", 624, 402, 202, delegate {
                if (Active() && privateTarget != null && confirm == null && tab == Tab.Sell) Select(privateTarget);
            });
            BuildList();
            BuildDetail();
            if (focus != null)
            {
                tab = ReferenceEquals(focus.Buyer, me) ? Tab.Sell : Tab.Buy;
                if (tab == Tab.Sell) privateTarget = new Target(focus);
                List<ShareQuote> quotes = Quotes();
                for (int i = 0; i < quotes.Count; i++)
                    if (ReferenceEquals(quotes[i].Block, focus))
                    {
                        page = i / PageSize;
                        Select(new Target(quotes[i], null));
                        return;
                    }
                if (privateTarget != null)
                {
                    Select(privateTarget);
                    return;
                }
                status.text = "The selected holding is unavailable. No offer selected.";
            }
            Refresh();
        }

        private void BuildList()
        {
            list = ManagerUI.Panel(root, "Offers").gameObject;
            ManagerUI.Place(list.transform, 12, 46, 814, 346);
            for (int i = 0; i < PageSize; i++)
            {
                GameObject row = ManagerUI.Panel(list, "Holding").gameObject;
                rows[i] = row.AddComponent<Image>();
                rows[i].raycastTarget = false;
                rows[i].color = new Color(1, 1, 1, i % 2 == 0 ? .18f : .07f);
                ManagerUI.Place(rows[i], 0, i * 50, 814, 48);
                firms[i] = Label(row, 8, 0, 378, 48);
                terms[i] = Label(row, 396, 0, 310, 48);
            }
            previous = Button(list, "Previous", 246, 310, 100, delegate { Browse(tab, page - 1); });
            pages = Label(list, 350, 310, 112, 28);
            pages.alignment = TextAnchor.MiddleCenter;
            next = Button(list, "Next", 466, 310, 100, delegate { Browse(tab, page + 1); });
        }

        private void BuildDetail()
        {
            detail = ManagerUI.Panel(root, "Terms").gameObject;
            ManagerUI.Place(detail.transform, 12, 46, 814, 346);
            Button(detail, "Back to list", 0, 0, 116, delegate { Browse(tab, page); });
            heading = Label(detail, 132, 0, 680, 28);
            issuer = Label(detail, 2, 36, 466, 32);
            buyer = Label(detail, 2, 68, 466, 32);
            seller = Label(detail, 2, 100, 466, 32);
            reference = Label(detail, 476, 36, 338, 32);
            buyerCash = Label(detail, 476, 68, 338, 32);
            sellerCash = Label(detail, 476, 100, 338, 32);
            original = Label(detail, 2, 136, 810, 32);
            limits = Label(detail, 2, 170, 810, 32);
            editor = ManagerUI.Panel(detail, "Offer").gameObject;
            ManagerUI.Place(editor.transform, 0, 212, 814, 86);
            shareLabel = Label(editor, 2, 0, 80, 28);
            shareLabel.text = "Shares";
            shares = Number(86);
            totalLabel = Label(editor, 244, 0, 162, 28);
            totalLabel.alignment = TextAnchor.MiddleRight;
            total = Number(414);
            market = Button(editor, "Use reference total", 580, 0, 190, delegate {
                uint count;
                if (current != null && Count(out count)) total.text = current.ReferenceTotal(count).ToString();
            });
            privateSale = Button(editor, "Review private sale", 0, 50, 200, ReviewPrivate);
            propose = ActionButton("Review offer", "propose", 0);
            accept = ActionButton("Accept…", "accept", 0);
            decline = ActionButton("Decline…", "decline", 168);
            counter = ActionButton("Counter…", "counter", 414);
            withdraw = ActionButton("Withdraw…", "withdraw", 0);
            prompt = Label(detail, 2, 212, 810, 60);
            cancel = Button(detail, "Cancel", 538, 304, 128, delegate { Cancel(); Refresh(); });
        }

        private Button ActionButton(string title, string kind, int x)
        {
            return Button(editor, title, x, 50, 152, delegate { Review(kind); });
        }

        private bool Active()
        {
            return Visible() && council.Enabled() && QoLMeta.Playing() && ReferenceEquals(game, GameSettings.Instance) &&
                RivalCouncil.Available(game) && ReferenceEquals(me, game.MyCompany);
        }

        public override void Update()
        {
            if (Active() && !window.IsCollapsed && Time.unscaledTime >= refreshAt) Refresh();
        }

        private void Browse(Tab view, int index)
        {
            if (!Active()) return;
            Cancel();
            selected = null;
            current = null;
            tab = view;
            page = index;
            status.text = "";
            Refresh();
        }

        private List<ShareQuote> Quotes()
        {
            return council.Shares.PlayerQuotes(game, SDateTime.Now(), tab == Tab.Buy);
        }

        private static string Units(uint value) { return value.ToString("N0", CultureInfo.InvariantCulture); }
        private static string Money(double value) { return "$" + value.ToString("N2", CultureInfo.InvariantCulture); }
        private static string Total(uint value) { return "$" + Units(value) + " TOTAL"; }

        private string Name(Company firm)
        {
            return (firm == me ? "(you) " : "") + (firm.Name ?? "").Replace('\n', ' ').Replace('\r', ' ');
        }

        private void Refresh()
        {
            refreshAt = Time.unscaledTime + 1f;
            cash.text = "Your cash   " + Money(me.Money);
            tabs[0].GetComponentInChildren<Text>(true).text = "Inbox (" + council.Shares.Incoming(me) + ")";
            for (int i = 0; i < tabs.Length; i++) tabs[i].interactable = i != (int)tab;
            list.SetActive(selected == null);
            detail.SetActive(selected != null);
            if (selected == null) ShowPage();
            else ShowTerms();
            bool showPrivate = privateTarget != null && tab == Tab.Sell && confirm == null &&
                (selected == null || (selected != privateTarget && ReferenceEquals(selected.Block, focus)));
            privateChoice.gameObject.SetActive(showPrivate);
            ManagerUI.Place(status, 14, 396, showPrivate ? 604 : 812, 40);
        }

        private void ShowPage()
        {
            List<ShareQuote> quotes = null;
            List<ShareOffer> offers = null;
            List<string> recent = null;
            if (tab == Tab.Recent) recent = council.Shares.Recent(me);
            else if (tab == Tab.Buy || tab == Tab.Sell) quotes = Quotes();
            else offers = council.Shares.Pending(me).FindAll(delegate(ShareOffer o) {
                return tab == Tab.Inbox ? o.Receiver == me : o.Sender == me;
            });
            int count = recent != null ? recent.Count : quotes != null ? quotes.Count : offers.Count;
            int last = Math.Max(0, (count - 1) / PageSize);
            page = Math.Max(0, Math.Min(page, last));
            previous.interactable = page > 0;
            next.interactable = page < last;
            pages.text = (page + 1) + " / " + (last + 1);
            for (int i = 0; i < PageSize; i++)
            {
                int index = page * PageSize + i;
                rows[i].gameObject.SetActive(index < count || (i == 0 && count == 0));
                if (recent != null || index >= count)
                {
                    Unbind(i);
                    ManagerUI.Place(firms[i], 8, 0, 798, 48);
                    firms[i].text = index < count ? recent[index] : tab == Tab.Recent ? "No outcomes yet." :
                        quotes != null ? "No eligible holdings right now." : "No pending offers here.";
                    terms[i].text = "";
                    continue;
                }
                ShareOffer offer = offers == null ? null : offers[index];
                ShareQuote quote = offer == null ? quotes[index] : offer.Quote;
                if (targets[i] == null || !targets[i].Matches(quote, offer)) Bind(i, quote, offer);
                ManagerUI.Place(firms[i], 8, 0, 378, 48);
                firms[i].text = "Issuer: " + Name(quote.Issuer) + "\n" + (quote.Buyer == me ?
                    "Buy from " + Name(quote.Holder) : "Sell to " + Name(quote.Buyer));
                terms[i].text = offer == null ? "Up to " + Units(quote.MaxShares) + " shares\nReference " + Money(quote.Price) + "/share" :
                    Units(offer.Shares) + " shares · " + Total(offer.Total) + "\n#" + offer.Id + " · Expires " + offer.Deadline;
            }
        }

        // Never retarget a button between pointer-down and pointer-up.
        private void Unbind(int i)
        {
            if (choose[i] == null) return;
            choose[i].gameObject.SetActive(false);
            UnityEngine.Object.Destroy(choose[i].gameObject);
            choose[i] = null;
            targets[i] = null;
        }

        private void Bind(int i, ShareQuote quote, ShareOffer offer)
        {
            Unbind(i);
            Target target = targets[i] = new Target(quote, offer);
            choose[i] = Button(rows[i].gameObject, offer == null ? "Offer" : "Review", 714, 10, 92, delegate {
                if (Active() && selected == null && targets[i] == target) Select(target);
            });
        }

        private ShareQuote FindCurrent()
        {
            if (selected.Offer == null)
            {
                foreach (ShareQuote quote in Quotes())
                    if (selected.Matches(quote, null)) return quote;
            }
            else foreach (ShareOffer offer in council.Shares.Pending(me))
                if (selected.Matches(offer.Quote, offer)) return offer.Quote;
            return null;
        }

        private void Select(Target target)
        {
            bool keepQuantity = target == privateTarget && selected != null && ReferenceEquals(selected.Block, focus);
            selected = target;
            status.text = "";
            current = null;
            if (!keepQuantity) shares.text = ReferenceEquals(target.Block, focus) ? quantity.ToString() : "1";
            total.text = "";
            Refresh();
        }

        private void ShowTerms()
        {
            bool direct = selected == privateTarget;
            current = direct ? null : FindCurrent();
            bool available = direct ? OwnsFocus() : current != null;
            bool draft = !direct && selected.Offer == null;
            bool inbox = tab == Tab.Inbox;
            heading.text = direct ? "Private sale · You sell" :
                (draft ? "New offer" : "Offer #" + selected.Id + " · Expires " + selected.Deadline) +
                (selected.Buyer == me ? " · You buy" : " · You sell");
            issuer.text = "Issuer     " + Name(selected.Issuer);
            buyer.text = "Buyer     " + (direct ? "Private investors" : Name(selected.Buyer));
            seller.text = "Seller     " + Name(selected.Holder);
            buyerCash.text = direct ? "" : "Cash   " + Money(selected.Buyer.Money);
            sellerCash.text = "Cash   " + Money(selected.Holder.Money);
            reference.text = !available ? "" : direct ? "Price   " + Exact(focus.ShareWorth) + " / share" :
                "Reference   " + Money(current.Issuer.GetShareWorth(true)) + " / share";
            original.text = direct ? "Sell now at the private investor price. No offer will be sent to a rival." :
                draft ? "Enter shares and the TOTAL in whole dollars (not a per-share price)." :
                "Offered:   " + Units(selected.Shares) + " shares   ·   " + Total(selected.Total);
            shareLabel.gameObject.SetActive(draft || direct);
            shares.gameObject.SetActive(draft || direct);
            totalLabel.text = draft ? "TOTAL $" : inbox ? "Counter TOTAL $" : "";
            total.gameObject.SetActive(draft || inbox);
            market.gameObject.SetActive(draft || inbox);
            privateSale.gameObject.SetActive(direct);
            propose.gameObject.SetActive(draft);
            accept.gameObject.SetActive(inbox);
            decline.gameObject.SetActive(inbox);
            counter.gameObject.SetActive(inbox);
            withdraw.gameObject.SetActive(tab == Tab.Sent);
            editor.SetActive(available && confirm == null);
            cancel.gameObject.SetActive(confirm != null);
            if (!available)
            {
                Cancel();
                limits.text = "";
                status.text = Unavailable;
            }
            else Validate();
        }

        private static bool Positive(string value, out uint number)
        {
            return UInt32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number > 0;
        }

        private bool Count(out uint count)
        {
            count = selected.Shares;
            if (selected.Offer == null && !Positive(shares.text, out count)) return false;
            return count > 0 && count <= current.MaxShares;
        }

        private void Validate()
        {
            uint count, amount;
            if (selected != null && selected == privateTarget)
            {
                double value;
                privateSale.interactable = PrivateTerms(out count, out value);
                if (confirm != null && (!privateSale.interactable || value != reviewedPrivateTotal))
                {
                    Cancel();
                    editor.SetActive(true);
                    status.text = "Private sale terms changed. Review the current price and quantity.";
                }
                limits.text = "Holding: " + Units(focus.Shares) + " shares   ·   " +
                    (privateSale.interactable ? Exact(value) + " TOTAL" : "Enter a valid share count.");
                return;
            }
            if (current == null) return;
            bool valid = Count(out count);
            bool buying = current.Buyer == me;
            uint max = buying && valid ? current.MaxTotal(count) : UInt32.MaxValue;
            limits.text = "Max shares: " + Units(current.MaxShares) + (valid ? "   ·   Reference total: $" +
                Units(current.ReferenceTotal(count)) + (buying ? "   ·   Max total: $" + Units(max) : "") :
                "   ·   Quantity outside current limits.");
            market.interactable = valid;
            accept.interactable = valid && selected.Total <= max;
            propose.interactable = Positive(total.text, out amount) && valid && amount <= max;
            counter.interactable = propose.interactable && amount != selected.Total;
            if (confirm != null || tab == Tab.Sent) return;
            status.text = !valid ? "" : total.text.Length != 0 && !propose.interactable ?
                "Enter a positive whole-dollar total within the limit. Use digits only." : tab == Tab.Inbox ?
                "To counter, enter a different total in whole dollars. The share count stays fixed." : "";
        }

        private static string Exact(double value)
        {
            return "$" + value.ToString("R", CultureInfo.InvariantCulture);
        }

        private bool OwnsFocus()
        {
            return ReferenceEquals(focus.Buyer, me) && ReferenceEquals(focus.Seller, privateTarget.Issuer) &&
                focus.Seller.NewStock.Contains(focus) && focus.Shares > 0;
        }

        private bool PrivateTerms(out uint count, out double value)
        {
            value = 0;
            if (!Positive(shares.text, out count) || !OwnsFocus() || count > focus.Shares) return false;
            value = focus.ShareWorth * count;
            return value > 0 && !Double.IsInfinity(value);
        }

        private void ReviewPrivate()
        {
            if (!Active() || selected == null || selected != privateTarget || confirm != null) return;
            Refresh();
            uint count;
            double value;
            if (!PrivateTerms(out count, out value)) return;
            reviewedPrivateTotal = value;
            Ask("Sell to private investors now?\nSale: " + Units(count) + " shares for " + Exact(value) + " TOTAL", delegate {
                string result = OwnsFocus() && count <= focus.Shares && focus.ShareWorth * count == value ?
                    council.Shares.SellPrivate(game, SDateTime.Now(), focus, count, value) : null;
                Browse(Tab.Sell, page);
                status.text = result ?? Unavailable;
            });
        }

        private void Review(string kind)
        {
            if (!Active() || selected == null || confirm != null) return;
            Refresh();
            if (current == null || (kind == "accept" && !accept.interactable)) return;
            uint count = selected.Shares, amount = selected.Total;
            if (kind == "propose" || kind == "counter")
            {
                if (!Count(out count) || !Positive(total.text, out amount) ||
                    (current.Buyer == me && amount > current.MaxTotal(count)) ||
                    (kind == "counter" && amount == selected.Total)) return;
            }
            string action = kind == "propose" ? "Send offer" : kind == "counter" ? "Send counter" :
                kind == "accept" ? "Accept and trade now" : kind == "decline" ? "Decline offer" : "Withdraw offer";
            bool signing = kind == "propose" || kind == "counter";
            ShareQuote reviewed = current;
            SDateTime now = SDateTime.Now();
            int month = RivalCouncil.Month(now);
            Ask(action + "?\n" + (selected.Buyer == me ? "Purchase: " : "Sale: ") + Units(count) + " shares for " + Total(amount) +
                (signing ? "\nExpires " + ShareOffer.Expires(now) + ". Acceptance completes this trade automatically." : ""),
                delegate { Commit(reviewed, month, kind, count, amount); });
        }

        private void Ask(string question, UnityAction submit)
        {
            prompt.text = question;
            editor.SetActive(false);
            privateChoice.gameObject.SetActive(false);
            status.text = "";
            cancel.gameObject.SetActive(true);
            // A new button per review keeps even a delayed click bound to these exact terms.
            Target reviewed = selected;
            Button review = null;
            review = Button(detail, "Confirm", 680, 304, 132, delegate {
                if (!Active() || selected != reviewed || !ReferenceEquals(confirm, review)) return;
                Cancel();
                submit();
            });
            confirm = review;
        }

        private void Cancel()
        {
            if (confirm != null)
            {
                confirm.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(confirm.gameObject);
                confirm = null;
            }
            prompt.text = "";
            cancel.gameObject.SetActive(false);
        }

        private void Commit(ShareQuote quote, int reviewedMonth, string kind, uint count, uint amount)
        {
            SDateTime now = SDateTime.Now();
            string result = null;
            bool sending = kind == "propose" || kind == "counter";
            if ((!sending || RivalCouncil.Month(now) == reviewedMonth) && (kind == "decline" || kind == "withdraw" ||
                (count <= quote.MaxShares && (quote.Buyer != me || amount <= quote.MaxTotal(count)))))
            {
                if (kind == "propose") result = council.Shares.Propose(game, now, me, quote, count, amount);
                else result = council.Shares.Reply(game, now, me, selected.Offer, kind, kind == "counter" ? amount : 0);
            }
            Browse(result != null && sending ? Tab.Sent : tab, sending ? 0 : page);
            status.text = result ?? Unavailable;
        }
    }
}
