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

        /// <summary>The storage window, every cell of it.</summary>
        public static void Storage(PlayerObject told, StorageView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.UserStorage { Storage = view.Storage });
        }

        /// <summary>
        /// How big the storage is. It goes out when a paid expansion expires as well as when one is
        /// bought, which is why it is a view rather than part of a purchase's outcome.
        /// </summary>
        public static void StorageSize(PlayerObject told, StorageSizeView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.ResizeStorage
            {
                Size = view.Size,
                HasExpandedStorage = view.HasExpandedStorage,
                ExpiryTime = view.ExpiryTime
            });
        }

        /// <summary>The mailbox list.</summary>
        public static void Mail(PlayerObject told, MailView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.ReceiveMail { Mail = view.Mail });
        }

        /// <summary>The lover line, which is also how each side learns the other is online.</summary>
        public static void Lover(PlayerObject told, LoverView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.LoverUpdate
            {
                Name = view.Name,
                Date = view.Date,
                MapName = view.MapName,
                MarriedDays = view.MarriedDays
            });
        }

        /// <summary>The mentor line, on the same window as the lover one.</summary>
        public static void Mentor(PlayerObject told, MentorView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.MentorUpdate
            {
                Name = view.Name,
                Level = view.Level,
                Online = view.Online,
                MenteeEXP = view.MenteeEXP
            });
        }
    }
}
