using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using Server.MirObjects.Items;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// Putting an item up for sale at the market: the fee leaves the purse, the item leaves the bag,
    /// and the listing appears. Every refusal answers on the request's own echo, which the adapter
    /// builds from the outcome — <see cref="Consign"/> stands in for it, exactly as it does there.
    /// </summary>
    [Collection("Envir")]
    public class ConsignmentTests
    {
        private const uint Price = 5000;

        private static UserItem Item(ulong id)
        {
            return new UserItem(new ItemInfo { Name = "Test", StackSize = 1, Type = ItemType.Potion, Weight = 1 })
            { UniqueID = id };
        }

        private static TestPlayer AtMarket()
        {
            var seller = Headless.Player(1, "Seller");

            Headless.AtNPC(seller, NPCScript.MarketKey);
            seller.Account.Gold = 10_000;

            return seller;
        }

        /// <summary>The connection's handler, minus the socket: echo one line, then the effects.</summary>
        private static OperationResult Consign(TestPlayer seller, ulong uniqueID, uint price, MarketPanelType panel = MarketPanelType.Consign)
        {
            var result = seller.ConsignItem(uniqueID, price, panel);

            if (!result.Silent)
                seller.Enqueue(new S.ConsignItem { UniqueID = uniqueID, Success = result.Success });

            ItemEffectPresenter.Apply(seller, result);

            return result;
        }

        /// <summary>The listing goes into the world's market list, which outlives the case.</summary>
        private static void DropAuction(TestPlayer seller)
        {
            while (seller.Account.Auctions.Last != null)
            {
                var auction = seller.Account.Auctions.Last.Value;

                seller.Account.Auctions.RemoveLast();
                Envir.Main.RemoveAuction(auction);
            }
        }

        [Fact]
        public void ConsigningListsTheItemAndTakesTheFee()
        {
            var seller = AtMarket();
            var item = Item(7);
            seller.Info.Inventory[0] = item;

            try
            {
                var result = Consign(seller, item.UniqueID, Price);

                Assert.True(result.Success);
                Assert.Null(seller.Info.Inventory[0]);
                Assert.Equal(10_000u - Globals.ConsignmentCost, seller.Account.Gold);
                Assert.Single(seller.Account.Auctions);

                // One echo now: the old code sent it inside the NPC loop and again after it.
                Assert.True(Assert.Single(seller.Packets.OfType<S.ConsignItem>()).Success);
                Assert.Equal(Globals.ConsignmentCost, Assert.Single(seller.Packets.OfType<S.LoseGold>()).Gold);
            }
            finally
            {
                DropAuction(seller);
            }
        }

        [Fact]
        public void ConsigningAwayFromTheMarketIsRefused()
        {
            var seller = Headless.Player(1, "Seller");
            seller.Account.Gold = 10_000;

            var item = Item(7);
            seller.Info.Inventory[0] = item;

            var result = Consign(seller, item.UniqueID, Price);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.NotAtMarketNpc, result.Reason);
            Assert.Same(item, seller.Info.Inventory[0]);
            Assert.Equal(10_000u, seller.Account.Gold);
            Assert.Empty(seller.Account.Auctions);
        }

        [Fact]
        public void ConsigningSomethingThatCannotBeSoldIsRefused()
        {
            var seller = AtMarket();
            var item = Item(7);
            item.Info.Bind = BindMode.DontSell;
            seller.Info.Inventory[0] = item;

            var result = Consign(seller, item.UniqueID, Price);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.BindRestricted, result.Reason);
            Assert.Same(item, seller.Info.Inventory[0]);
            Assert.Empty(seller.Account.Auctions);
            Assert.Empty(seller.Packets.OfType<S.LoseGold>());
        }

        [Fact]
        public void ConsigningAnItemTheSellerDoesNotHaveIsRefused()
        {
            var seller = AtMarket();

            var result = Consign(seller, 999, Price);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.ItemNotFound, result.Reason);
            Assert.Equal(10_000u, seller.Account.Gold);
        }

        [Fact]
        public void ConsigningAtTooLowAPriceIsRefused()
        {
            var seller = AtMarket();
            var item = Item(7);
            seller.Info.Inventory[0] = item;

            var result = Consign(seller, item.UniqueID, Globals.MinConsignment - 1);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.PriceOutOfRange, result.Reason);
            Assert.Same(item, seller.Info.Inventory[0]);
        }

        [Fact]
        public void ConsigningWithoutEnoughGoldForTheFeeIsRefused()
        {
            var seller = AtMarket();
            seller.Account.Gold = Globals.ConsignmentCost - 1;

            var item = Item(7);
            seller.Info.Inventory[0] = item;

            var result = Consign(seller, item.UniqueID, Price);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.NotEnoughGold, result.Reason);
            Assert.Same(item, seller.Info.Inventory[0]);
        }

        [Fact]
        public void ConsigningAtAnAuctionPriceTheMarketDoesNotAllowIsRefused()
        {
            var seller = AtMarket();
            var item = Item(7);
            seller.Info.Inventory[0] = item;

            var result = Consign(seller, item.UniqueID, Globals.MaxStartingBid + 1, MarketPanelType.Auction);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.PriceOutOfRange, result.Reason);
        }
    }
}
