using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace QoLInc
{
    // Meeting-local handles pin both the actor and the specific revision of
    // an offer. No model-supplied company, price or ID can redirect acceptance.
    internal sealed class ShareTarget
    {
        private readonly Company actor;
        private readonly ShareQuote quote;
        private readonly ShareOffer offer;
        private readonly string side;
        private readonly uint maximum;
        public string Rejection { get; private set; }

        public ShareTarget(Company actor, ShareQuote quote, ShareOffer offer)
        {
            this.actor = actor;
            this.quote = quote;
            this.offer = offer;
            side = quote.Private ? "buy_private" : offer == null ? (actor == quote.Buyer ? "buy" : "sell") : (actor == offer.Sender ? "sent" : "incoming");
            if (offer != null) maximum = actor == quote.Buyer ? quote.MaxTotal(offer.Shares) : UInt32.MaxValue;
        }

        public void Write(StringBuilder output, List<ShareTarget> targets)
        {
            Write(output, targets, quote.Price);
        }

        public void Write(StringBuilder output, List<ShareTarget> targets, double marketPrice)
        {
            targets.Add(this);
            Company issuer = quote.Issuer;
            string price = marketPrice.ToString("R", CultureInfo.InvariantCulture);
            double owned = issuer == actor ? issuer.GetShare() : issuer.GetCompanyShares(actor);
            if (side == "buy")
                Meeting.Row(output, "quote", targets.Count, actor.ID, Meeting.Encode(issuer.Name), Meeting.Encode(quote.Holder.Name),
                    price, quote.MaxShares, issuer.Shares, issuer.Fans, owned);
            else
                Meeting.Row(output, "equity", actor.ID, targets.Count, side, Meeting.Encode(issuer.Name), Meeting.Encode(quote.Private ? "Private investors" : quote.Holder.Name),
                    Meeting.Encode(quote.Buyer.Name), price, quote.MaxShares, issuer.Shares, issuer.Fans, owned,
                    offer == null ? 0 : offer.Id, offer == null ? 0 : offer.Shares, offer == null ? 0 : offer.Total,
                    maximum, offer == null ? "" : offer.Deadline);
        }

        public static bool Handles(string kind)
        {
            return kind == "buy" || kind == "buy_private" || kind == "sell" || kind == "accept" || kind == "decline" || kind == "counter" || kind == "withdraw";
        }

        public bool Accepts(Decision order)
        {
            if (actor != order.Actor.Company) return false;
            if (offer == null) return order.Kind == side && order.Amount > 0 && order.Amount <= quote.MaxShares;
            if (side == "sent") return order.Kind == "withdraw" && order.Amount == 0;
            if (order.Kind == "counter") return order.Amount > 0 && order.Amount != offer.Total && order.Amount <= maximum;
            return (order.Kind == "decline" || order.Kind == "accept" && offer.Total <= maximum) && order.Amount == 0;
        }

        public string Execute(ShareDesk desk, GameSettings game, SDateTime now, Decision order)
        {
            if (!Accepts(order)) return null;
            if (quote.Private)
            {
                string reason;
                string fill = desk.BuyPrivate(game, now, quote, order.Amount, out reason);
                if (fill == null) Rejection = reason;
                return fill;
            }
            if (offer != null)
            {
                string result = desk.Reply(game, now, actor, offer, order.Kind, order.Amount);
                if (result == null)
                    Rejection = offer.Invalid(desk, game, now) ?? (desk.Pending(actor).Contains(offer) ?
                        "buyer budget changed" : "offer closed or replaced");
                return result;
            }
            uint total = quote.MarketTotal(order.Amount);
            string action = desk.Propose(game, now, actor, quote, order.Amount, total);
            if (action == null)
                Rejection = quote.Invalid(desk, game, now, order.Amount, total) ?? (desk.Open(quote.Block, quote.Buyer) ?
                    "offer already pending" : "buyer budget changed");
            return action;
        }
    }
}
