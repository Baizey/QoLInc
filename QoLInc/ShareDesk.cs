using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace QoLInc
{
    // Main-thread authority. A proposal signs one set of terms; a counter
    // replaces the object, so even a previously displayed Accept goes stale.
    internal sealed class ShareDesk
    {
        private readonly RivalCouncil council;
        private GameSettings game;
        private object session;
        private uint next;
        private readonly List<ShareOffer> pending = new List<ShareOffer>();
        private readonly Dictionary<uint, TradeLog> records = new Dictionary<uint, TradeLog>();

        public ShareDesk(RivalCouncil council) { this.council = council; }

        public void Start(GameSettings current)
        {
            game = current;
            session = new object();
        }

        public void Stop()
        {
            session = null;
            game = null;
            pending.Clear();
        }

        public bool Active(object stamp) { return session != null && stamp == session && council.Enabled(); }

        public bool Participant(GameSettings current, Company company)
        {
            return Active(session) && Object.ReferenceEquals(game, current) && RivalCouncil.Available(game) &&
                company != null && !company.Bankrupt && (company == game.MyCompany || council.Controls(game, company as SimulatedCompany));
        }

        public bool Tradable(GameSettings current, Company company, SDateTime now)
        {
            return Participant(current, company) && !company.TakeOver.HasValue && (company == game.MyCompany ?
                company.StockQuarantine <= 0 : council.StockAvailable((SimulatedCompany)company, RivalCouncil.Month(now)));
        }

        public bool IssuerAvailable(Company issuer, Company buyer, SDateTime now)
        {
            return buyer == game.MyCompany && issuer != buyer ?
                council.PassiveIssuer(game, issuer as SimulatedCompany, RivalCouncil.Month(now)) : Tradable(game, issuer, now);
        }

        public bool Route(GameSettings current, NewStock block)
        {
            // Takeover defense has its own native premium and cancellation
            // checks. Founders and private investors are not corporations.
            return Active(session) && Object.ReferenceEquals(game, current) && RivalCouncil.Available(game) &&
                block != null && block.Seller != null && !block.Seller.TakeOver.HasValue &&
                block.Buyer != game.simulation.PrivateInvestors && (block.Buyer == game.MyCompany || block.Buyer is SimulatedCompany);
        }

        public List<ShareOffer> Pending(Company me)
        {
            return pending.FindAll(p => p.Receiver == me || p.Sender == me);
        }

        public int Incoming(Company me) { return pending.FindAll(p => p.Receiver == me).Count; }

        public void Refresh(GameSettings current, SDateTime now)
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                ShareOffer offer = pending[i];
                string reason = offer.Invalid(this, current, now);
                if (reason == null) continue;
                pending.RemoveAt(i);
                Record(offer, now, reason == "expired" ? "Expired" : "Lapsed (" + reason + ")");
            }
        }

        public bool Open(NewStock block, Company buyer)
        {
            return pending.Exists(p => p.Quote.Block == block && p.Quote.Buyer == buyer);
        }

        private IEnumerable<Company> Issuers()
        {
            foreach (SimulatedCompany company in game.simulation.Companies.Values)
                if (company != null && company.Shares > 0 && company.NewStock.Count > 0) yield return company;
            if (game.MyCompany.Shares > 0 && game.MyCompany.NewStock.Count > 0) yield return game.MyCompany;
        }

        private IEnumerable<Company> Parties(SDateTime now)
        {
            foreach (SimulatedCompany rival in game.simulation.Companies.Values)
                if (Tradable(game, rival, now)) yield return rival;
            if (Tradable(game, game.MyCompany, now)) yield return game.MyCompany;
        }

        // The same listing rules serve both sides. Don't expose a buyer's
        // private balance or loan reserve as an asking-price ceiling.
        public List<ShareQuote> PlayerQuotes(GameSettings current, SDateTime now, bool buying)
        {
            return Quotes(current, now, current.MyCompany, buying);
        }

        private List<ShareQuote> Quotes(GameSettings current, SDateTime now, Company actor, bool buying)
        {
            List<ShareQuote> quotes = new List<ShareQuote>();
            if (!Tradable(current, actor, now)) return quotes;
            List<Company> parties = new List<Company>(Parties(now));
            foreach (Company issuer in Issuers())
            {
                if (!IssuerAvailable(issuer, game.MyCompany, now)) continue;
                double price = issuer.GetShareWorth(true);
                foreach (NewStock block in issuer.NewStock)
                {
                    if (block.Seller != issuer || block.Buyer == null || (block.Buyer == actor) == buying) continue;
                    // The player's private purchases already have a native window.
                    if (!parties.Contains(block.Buyer) && !(buying && actor != game.MyCompany && block.Buyer == game.simulation.PrivateInvestors)) continue;
                    if (buying) List(quotes, now, actor, block, price);
                    else foreach (Company buyer in parties)
                        if (buyer != actor) List(quotes, now, buyer, block, price);
                }
            }
            return quotes;
        }

        private void List(List<ShareQuote> rows, SDateTime now, Company buyer, NewStock block, double price)
        {
            if (Open(block, buyer) || !IssuerAvailable(block.Seller, buyer, now)) return;
            ShareQuote quote = new ShareQuote(game, session, now, buyer, block, price);
            if (quote.MaxShares != 0 && quote.MarketTotal(quote.MaxShares) > 0) rows.Add(quote);
        }

        public string Propose(GameSettings current, SDateTime now, Company sender, ShareQuote quote, uint shares, uint total)
        {
            if (quote == null || quote.Private || (sender != quote.Buyer && sender != quote.Holder) || quote.Month != RivalCouncil.Month(now) ||
                quote.Invalid(this, current, now, shares, total) != null || Open(quote.Block, quote.Buyer) ||
                (sender == quote.Buyer && !quote.Funded(shares, total))) return null;
            return Send(quote, sender, shares, total, now, "Offered");
        }

        private string Send(ShareQuote quote, Company sender, uint shares, uint total, SDateTime now, string verb)
        {
            ShareOffer offer = new ShareOffer(++next, quote, sender, shares, total, now);
            pending.Add(offer);
            return Summary(offer, verb);
        }

        public string Reply(GameSettings current, SDateTime now, Company actor, ShareOffer offer, string kind, uint amount)
        {
            if (offer == null || !pending.Contains(offer) || offer.Invalid(this, current, now) != null ||
                (kind == "withdraw" ? offer.Sender : offer.Receiver) != actor) return null;
            ShareQuote quote = offer.Quote;
            if (kind == "counter")
            {
                if (amount == 0 || amount == offer.Total || (actor == quote.Buyer && !quote.Funded(offer.Shares, amount))) return null;
                pending.Remove(offer);
                return Send(quote, actor, offer.Shares, amount, now, "Countered");
            }
            if (amount != 0) return null;
            if (kind == "decline" || kind == "withdraw")
            {
                pending.Remove(offer);
                return Record(offer, now, kind == "decline" ? "Declined" : "Withdrawn");
            }
            if (kind != "accept" || !quote.Funded(offer.Shares, offer.Total)) return null;
            // Consume before entering the game (stock events may re-enter UI).
            // TradeStock takes TOTAL consideration and can otherwise silently
            // clamp a changed block. Invalid() checked the exact quantity above.
            pending.Remove(offer);
            if (!quote.Issuer.TradeStock(quote.Buyer, offer.Shares, now, offer.Total, quote.Block))
            {
                Record(offer, now, "Failed");
                return null;
            }
            council.Settled(quote, now);
            Refresh(current, now);
            return Record(offer, now, "Settled");
        }

        // Private investors have no executive. Native market fills allow a
        // first position even when no other company owns any shares yet.
        public string BuyPrivate(GameSettings current, SDateTime now, ShareQuote quote, uint shares, out string rejection)
        {
            rejection = "private quote changed";
            if (!quote.Private || quote.Buyer == current.MyCompany || quote.Month != RivalCouncil.Month(now)) return null;
            rejection = quote.Invalid(this, current, now, shares, quote.Price * shares);
            if (rejection != null) return null;
            double cost = quote.Block.ShareWorth * shares;
            rejection = "private market price increased";
            if (!(cost > 0 && cost <= quote.Price * shares)) return null;
            rejection = "buyer budget changed";
            if (!quote.Funded(shares, cost)) return null;
            rejection = "market refused trade";
            if (!quote.Issuer.TradeStock(quote.Buyer, shares, now, cost, quote.Block)) return null;
            council.Settled(quote, now);
            Refresh(current, now);
            return "Bought " + shares + " " + quote.Issuer.Name + " from private investors for $" + cost.ToString("N2", CultureInfo.InvariantCulture);
        }

        public string SellPrivate(GameSettings current, SDateTime now, NewStock block, uint shares, double total)
        {
            if (!Participant(current, current.MyCompany) || block == null || block.Buyer != game.MyCompany ||
                block.Seller == null || block.Seller.Bankrupt || block.Seller.TakeOver.HasValue ||
                !block.Seller.NewStock.Contains(block) || shares == 0 || shares > block.Shares ||
                !(total > 0) || Double.IsInfinity(total) || total != block.ShareWorth * shares ||
                game.simulation.PrivateInvestors == null) return null;
            if (!block.Seller.TradeStock(game.simulation.PrivateInvestors, shares, now, total, block)) return null;
            Refresh(current, now);
            return "Sold " + shares + " shares to private investors";
        }

        private static string Summary(ShareOffer offer, string verb)
        {
            ShareQuote q = offer.Quote;
            return verb + " #" + offer.Id + " · " + q.Holder.Name + " → " + q.Buyer.Name + " · " +
                offer.Shares + " " + q.Issuer.Name + " for $" + offer.Total.ToString("N0", CultureInfo.InvariantCulture);
        }

        private string Record(ShareOffer offer, SDateTime now, string verb)
        {
            string result = Summary(offer, verb);
            string entry = BoardRecord.Event(Operations.Date(now), result);
            if (BoardRecord.ValidLine(entry, 201))
            {
                Log(offer.Sender).Add(entry);
                Log(offer.Receiver).Add(entry);
            }
            return result;
        }

        // These are factual outcomes, never authority to settle a future
        // order. They follow the company across changes of lead.
        private sealed class TradeLog
        {
            public Company Owner;
            public int Founded;
            public string Name;
            public readonly List<string> Entries = new List<string>();
            public void Add(string entry)
            {
                Entries.Insert(0, entry);
                if (Entries.Count > 12) Entries.RemoveAt(12);
            }
        }

        private TradeLog Log(Company company)
        {
            TradeLog log;
            if (!records.TryGetValue(company.ID, out log) || (log.Owner != null ? log.Owner != company :
                log.Name != company.Name || log.Founded != company.Founded.ToInt()))
                records[company.ID] = log = new TradeLog();
            log.Owner = company;
            log.Founded = company.Founded.ToInt();
            log.Name = company.Name;
            return log;
        }

        public List<string> Recent(Company me) { return new List<string>(Log(me).Entries); }

        public void Save(WriteDictionary data)
        {
            var saved = new Dictionary<uint, WriteDictionary>();
            foreach (var pair in records)
            {
                TradeLog log = pair.Value;
                if (log.Entries.Count == 0) continue;
                WriteDictionary row = new WriteDictionary();
                row["Name"] = log.Name;
                row["Founded"] = log.Founded;
                row["Outcomes"] = new List<string>(log.Entries);
                saved.Add(pair.Key, row);
            }
            if (saved.Count > 0) data["IntrigueTrades"] = saved;
        }

        public void Load(WriteDictionary data)
        {
            records.Clear();
            var saved = data.Get<Dictionary<uint, WriteDictionary>>("IntrigueTrades", null);
            if (saved == null) return;
            foreach (var pair in saved)
            {
                WriteDictionary row = pair.Value;
                if (row == null) continue;
                var entries = row.Get<List<string>>("Outcomes", null);
                if (entries == null) continue;
                TradeLog log = new TradeLog { Name = row.Get("Name", ""), Founded = row.Get("Founded", -1) };
                foreach (string entry in entries)
                {
                    if (log.Entries.Count == 12) break;
                    if (!String.IsNullOrEmpty(entry) && BoardRecord.ValidLine(entry, 201)) log.Entries.Add(entry);
                }
                records[pair.Key] = log;
            }
        }

        public void Report(StringBuilder output, GameSettings current, Company actor, SDateTime now, List<ShareTarget> targets)
        {
            // A cooldown removes quotes, never knowledge of a position, including
            // a position in the player's company.
            foreach (Company issuer in Issuers())
            {
                if (issuer == actor) continue;
                double stake = issuer.GetCompanyShares(actor);
                if (!(stake > 0 && stake <= 1)) continue;
                double price = issuer.GetShareWorth(true);
                if (!Double.IsNaN(price) && !Double.IsInfinity(price))
                    Meeting.Row(output, "holding", actor.ID, Meeting.Encode(issuer.Name), stake, price, price * stake * issuer.Shares);
            }
            foreach (ShareQuote quote in Quotes(current, now, actor, true))
                new ShareTarget(actor, quote, null).Write(output, targets);
            foreach (ShareQuote quote in Quotes(current, now, actor, false))
                new ShareTarget(actor, quote, null).Write(output, targets);
            foreach (ShareOffer offer in Pending(actor)) new ShareTarget(actor, offer.Quote, offer).Write(output, targets);
            List<string> entries = Recent(actor);
            for (int i = 0; i < Math.Min(4, entries.Count); i++)
                Meeting.Row(output, "tradeNews", actor.ID, Meeting.Encode(entries[i]));
        }
    }
}
