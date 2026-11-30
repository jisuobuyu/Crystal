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
    }
}
