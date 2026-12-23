using System;

namespace QoLInc
{
    // NewStock.Seller is the issuer, Buyer is the CURRENT holder. The
    // purchaser and holder negotiate; the issuer need not be either party.
    internal sealed class ShareQuote
    {
        public readonly Company Buyer, Holder, Issuer;
        public readonly NewStock Block;
        public readonly double Price;
        public readonly bool Private;
        public readonly uint MaxShares;
        public readonly int Month;
        private readonly GameSettings game;
        private readonly object session;
        private readonly uint issued, held;
        private readonly Executive purchaser, seller;

        public ShareQuote(GameSettings game, object session, SDateTime now, Company buyer, NewStock block, double price)
        {
            this.game = game;
            this.session = session;
            Month = RivalCouncil.Month(now);
            Block = block;
            Issuer = block.Seller;
            Holder = block.Buyer;
            Buyer = buyer;
            Price = price;
            held = block.Shares;
            issued = Issuer.Shares;
            if (buyer != game.MyCompany) purchaser = new Executive((SimulatedCompany)buyer, game.simulation);
            Private = Holder == game.simulation.PrivateInvestors;
            if (!Private && Holder != game.MyCompany) seller = new Executive((SimulatedCompany)Holder, game.simulation);
            if (!(price > 0) || Double.IsInfinity(price)) return;
            double capacity = Math.Min(Room(now), UInt32.MaxValue / price);
            if (purchaser != null) capacity = Math.Min(capacity, Budget() / price);
            if (capacity >= 1) MaxShares = (uint)capacity;
        }

        private double Room(SDateTime now)
        {
            if (Buyer == Holder || Holder == Issuer || held == 0 || issued == 0 || held > issued ||
                (seller != null && !seller.Company.CanTakeStockFrom()) ||
                (Buyer != Issuer && !Issuer.CanOwnStock(Buyer))) return 0;
            // A human buyer can negotiate a controlling stake or buy back
            // their own shares. Only AI buyers have minority/budget limits.
            if (purchaser == null) return held;
            if (Price < 25 || (Private ? Buyer == Issuer : held >= issued * .25)) return 0;
            double room = .24 - Issuer.GetCompanyShares(Buyer);
            if (Buyer == Issuer)
            {
                // Same minimum public float as SimulatedCompany.GetMinShares.
                double minimum = Math.Min(.55f, SDateTime.GetYears(Issuer.Founded, now) * .05f);
                room = 1 - Issuer.GetShare() - minimum;
            }
            return Math.Min(held, Math.Min(.05, room) * issued);
        }

        private double Reserve()
        {
            double reserve = 0;
            if (purchaser == null)
                foreach (Loan loan in game.Loans) reserve += loan.Months * loan.Monthly;
            return reserve;
        }

        private double Budget()
        {
            return purchaser == null ? Buyer.Money - Reserve() : purchaser.Company.GetStockBudget(Buyer.Money * .06);
        }

        public uint MarketTotal(uint shares) { return TotalAt(Price, shares); }
        public uint ReferenceTotal(uint shares) { return TotalAt(Issuer.GetShareWorth(true), shares); }

        private static uint TotalAt(double price, uint shares)
        {
            double value = Math.Round(price * shares, MidpointRounding.AwayFromZero);
            return value >= 1 && value <= UInt32.MaxValue ? (uint)value : 0;
        }

        public uint MaxTotal(uint shares)
        {
            double limit = Budget();
            return shares > 0 && shares <= MaxShares && limit >= 1 ? (uint)Math.Min(UInt32.MaxValue, limit) : 0;
        }

        // Use the same reason for preview expiry, a stale executive reply and
        // the final settlement check. Signed totals do not float with price.
        public string Invalid(ShareDesk desk, GameSettings current, SDateTime now, uint shares, double total)
        {
            if (!Object.ReferenceEquals(game, current) || !desk.Active(session)) return "session ended";
            if (!desk.Tradable(game, Buyer, now) || !desk.IssuerAvailable(Issuer, Buyer, now) ||
                (Private ? Holder != game.simulation.PrivateInvestors : !desk.Tradable(game, Holder, now)))
                return "company no longer eligible or on cooldown";
            if ((purchaser == null ? Buyer != game.MyCompany : !purchaser.CurrentLead()) ||
                (!Private && (seller == null ? Holder != game.MyCompany : !seller.CurrentLead()))) return "signing executive changed";
            if (Issuer.Shares != issued || !Issuer.NewStock.Contains(Block) || Block.Seller != Issuer ||
                Block.Buyer != Holder || Block.Shares != held) return "share block changed";
            if (shares == 0 || shares > MaxShares || total == 0 || shares > Room(now)) return "share or ownership limit changed";
            double live = Issuer.GetShareWorth(true);
            if (!(live > 0) || Double.IsInfinity(live) || (purchaser != null && live < 25)) return "ineligible market price";
            return null;
        }

        public bool Funded(uint shares, double total)
        {
            // The player stock window reserves all remaining loan payments.
            return shares > 0 && shares <= MaxShares && total > 0 && total <= Budget() &&
                Buyer.CanMakeTransaction(-total) && Buyer.CanMakeTransaction(-total - Reserve());
        }
    }

    internal sealed class ShareOffer
    {
        public readonly ShareQuote Quote;
        public readonly Company Sender, Receiver;
        public readonly uint Id, Shares, Total;
        public readonly int Created, Until;
        public readonly string Deadline;

        private const int Lifetime = 2;
        public static string Expires(SDateTime now) { return Operations.Date(now + Lifetime); }

        public ShareOffer(uint id, ShareQuote quote, Company sender, uint shares, uint total, SDateTime now)
        {
            Id = id;
            Quote = quote;
            Sender = sender;
            Receiver = sender == quote.Buyer ? quote.Holder : quote.Buyer;
            Shares = shares;
            Total = total;
            Created = RivalCouncil.Month(now);
            Until = Created + Lifetime;
            Deadline = Expires(now);
        }

        public string Invalid(ShareDesk desk, GameSettings game, SDateTime now)
        {
            int month = RivalCouncil.Month(now);
            if (month < Created || month > Until) return "expired";
            string reason = Quote.Invalid(desk, game, now, Shares, Total);
            if (reason != null) return reason;
            return Sender == Quote.Buyer && !Quote.Funded(Shares, Total) ? "buyer budget changed" : null;
        }
    }
}
