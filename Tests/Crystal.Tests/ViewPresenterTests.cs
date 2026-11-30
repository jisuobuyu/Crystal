using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The view seam: the object model hands over the data a window shows, and the presenter is the
    /// only one that knows which packet carries it. There is no outcome here — nothing was allowed or
    /// refused — so nothing is returned and nothing is echoed.
    /// </summary>
    [Collection("Envir")]
    public class ViewPresenterTests
    {
        [Fact]
        public void TheMerchantWindowCarriesWhateverTheViewSays()
        {
            var player = Headless.Player(1, "Shopper");

            ViewPresenter.Market(player, new MarketView
            {
                Listings = new List<ClientAuction>(),
                Pages = 3,
                UserMode = true
            });

            var packet = Assert.Single(player.Packets.OfType<S.NPCMarket>());

            Assert.Empty(packet.Listings);
            Assert.Equal(3, packet.Pages);
            Assert.True(packet.UserMode);
        }

        /// <summary>
        /// A page carries only its listings: the client already knows how many pages there are, so
        /// there is no count to repeat.
        /// </summary>
        [Fact]
        public void APageCarriesOnlyItsListings()
        {
            var player = Headless.Player(1, "Shopper");

            ViewPresenter.MarketPage(player, new MarketPageView { Listings = new List<ClientAuction>() });

            Assert.Empty(Assert.Single(player.Packets.OfType<S.NPCMarketPage>()).Listings);
        }

        /// <summary>
        /// The storage window is the grid itself, by reference: the client draws every cell from it,
        /// and the array is the account's.
        /// </summary>
        [Fact]
        public void TheStorageWindowIsTheAccountsGrid()
        {
            var player = Headless.Player(1, "Hoarder");
            var storage = new UserItem[40];

            ViewPresenter.Storage(player, new StorageView { Storage = storage });

            Assert.Same(storage, Assert.Single(player.Packets.OfType<S.UserStorage>()).Storage);
        }

        /// <summary>
        /// The size goes out on its own when a paid expansion runs out, so it is a view rather than
        /// part of a purchase's outcome.
        /// </summary>
        [Fact]
        public void TheStorageSizeCarriesItsExpiry()
        {
            var player = Headless.Player(1, "Hoarder");
            var expiry = new DateTime(2027, 1, 2, 3, 4, 5);

            ViewPresenter.StorageSize(player, new StorageSizeView
            {
                Size = 120,
                HasExpandedStorage = true,
                ExpiryTime = expiry
            });

            var packet = Assert.Single(player.Packets.OfType<S.ResizeStorage>());

            Assert.Equal(120, packet.Size);
            Assert.True(packet.HasExpandedStorage);
            Assert.Equal(expiry, packet.ExpiryTime);
        }

        [Fact]
        public void TheMailboxListIsWhatTheClientDraws()
        {
            var player = Headless.Player(1, "Letterwriter");
            var mail = new List<ClientMail>();

            ViewPresenter.Mail(player, new MailView { Mail = mail });

            Assert.Same(mail, Assert.Single(player.Packets.OfType<S.ReceiveMail>()).Mail);
        }
    }
}
