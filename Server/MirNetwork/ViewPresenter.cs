using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirNetwork
{
    /// <summary>
    /// The packet seam for views: a view is state the client draws, not an answer to a request, so
    /// there is no outcome to return and nothing to echo. The object model says when a view changed
    /// and hands over the data; this is the only place the packet that carries it is named. See
    /// docs/adr/0013-views-are-pushed.md, and <c>ItemEffectPresenter</c> for the outcome side.
    /// </summary>
    public static class ViewPresenter
    {
        /// <summary>The trust merchant's window, refreshed after a search or after a trade changed it.</summary>
        public static void Market(PlayerObject told, MarketView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.NPCMarket
            {
                Listings = view.Listings,
                Pages = view.Pages,
                UserMode = view.UserMode
            });
        }

        /// <summary>One page of that window, which carries no page count of its own.</summary>
        public static void MarketPage(PlayerObject told, MarketPageView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.NPCMarketPage { Listings = view.Listings });
        }
    }
}
