using System.Collections.Generic;
using Server.MirDatabase;

namespace Server.MirObjects
{
    /// <summary>
    /// What one page of the trust merchant's window shows. It is a view, not an outcome: there is
    /// nothing to allow or refuse here, only state to publish, which is why it is not an
    /// <c>ItemEffect</c>. See docs/adr/0013-views-are-pushed.md.
    /// </summary>
    public sealed class MarketView
    {
        public List<ClientAuction> Listings { get; init; }

        /// <summary>How many pages the current search has in total, not how many this page holds.</summary>
        public int Pages { get; init; }

        /// <summary>Whose listings these are — the player's own or everybody's.</summary>
        public bool UserMode { get; init; }
    }

    /// <summary>
    /// A single page of that window, when the client turned a page. It carries no page count because
    /// the client already knows how many there are.
    /// </summary>
    public sealed class MarketPageView
    {
        public List<ClientAuction> Listings { get; init; }
    }

    /// <summary>
    /// The storage window: the whole grid, by reference, because the client draws every cell from it.
    /// The array must not be altered before it is drawn — the same rule the packet carried before.
    /// </summary>
    public sealed class StorageView
    {
        public UserItem[] Storage { get; init; }
    }

    /// <summary>
    /// The storage window's size, which changes on its own when a paid expansion runs out and again
    /// when one is bought.
    /// </summary>
    public sealed class StorageSizeView
    {
        public int Size { get; init; }
        public bool HasExpandedStorage { get; init; }
        public System.DateTime ExpiryTime { get; init; }
    }

    /// <summary>The mailbox list, as the client draws it.</summary>
    public sealed class MailView
    {
        public List<ClientMail> Mail { get; init; }
    }
}
