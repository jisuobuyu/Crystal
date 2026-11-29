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
    /// Buying from the trust merchant: a consignment is bought outright, an auction is bid on, and
    /// every refusal is one of the eleven numbers the client has a sentence for. <see cref="Buy"/>
    /// stands in for the connection's handler, exactly as it does there.
    /// </summary>
    [Collection("Envir")]
    public class MarketTests
    {
        private static UserItem Item(ulong id)
        {
            return new UserItem(new ItemInfo { Name = "Test", StackSize = 1, Type = ItemType.Potion, Weight = 1 })
            { UniqueID = id };
        }

        private static AuctionInfo Listed(TestPlayer seller, UserItem item, uint price, MarketItemType type = MarketItemType.Consign)
        {
            var auction = new AuctionInfo(seller.Info, item, price, type);

            Envir.Main.AddAuction(auction);

            return auction;
        }

        private static TestPlayer BuyerAtMerchant(out TestPlayer seller, uint gold = 10_000)
        {
            seller = Headless.Player(2, "Seller");

            var buyer = Headless.Player(1, "Buyer");
            Headless.AtNPC(buyer, NPCScript.MarketKey);
            buyer.Account.Gold = gold;

            // What a player who has searched once already holds: an empty filter, not null.
            buyer.MatchName = "";

            return buyer;
        }

        private static void Drop(AuctionInfo auction)
        {
            Envir.Main.RemoveAuction(auction);
        }

        /// <summary>The connection's handler, minus the socket.</summary>
        private static OperationResult Buy(TestPlayer buyer, ulong auctionID, uint bid = 0)
        {
            var result = buyer.MarketBuy(auctionID, bid);

            if (result.Silent) return result;

            if (!result.Success)
            {
                buyer.Enqueue(new S.MarketFail { Reason = ItemEffectPresenter.MarketCode(result.Reason) });

                return result;
            }

            ItemEffectPresenter.Apply(buyer, result);

            return result;
        }

        private static int FailureOf(TestPlayer buyer)
        {
            return (int)Assert.Single(buyer.Packets.OfType<S.MarketFail>()).Reason;
        }

        [Fact]
        public void BuyingAConsignmentTakesTheGoldAndTheItem()
        {
            var buyer = BuyerAtMerchant(out var seller);
            var auction = Listed(seller, Item(7), 2_000);
            buyer.Search.Add(auction);

            try
            {
                var result = Buy(buyer, auction.AuctionID);

                Assert.True(result.Success);
                Assert.True(auction.Sold);
                Assert.Equal(8_000u, buyer.Account.Gold);
                Assert.Equal(2_000u, Assert.Single(buyer.Packets.OfType<S.LoseGold>()).Gold);
                Assert.Contains(auction.Item, buyer.Info.Inventory);
                Assert.Single(buyer.Packets.OfType<S.MarketSuccess>());
                Assert.Empty(buyer.Packets.OfType<S.MarketFail>());
            }
            finally
            {
                Drop(auction);
            }
        }

        [Fact]
        public void BuyingWhenDeadIsRefused()
        {
            var buyer = BuyerAtMerchant(out var seller);
            buyer.Dead = true;

            var result = Buy(buyer, 1);

            Assert.Equal(ItemActionReason.MarketDead, result.Reason);
            Assert.Equal(0, FailureOf(buyer));
        }

        [Fact]
        public void BuyingAwayFromTheMerchantIsRefused()
        {
            var buyer = Headless.Player(1, "Buyer");
            buyer.Account.Gold = 10_000;

            var result = Buy(buyer, 1);

            Assert.Equal(ItemActionReason.MarketNotAtMerchant, result.Reason);
            Assert.Equal(1, FailureOf(buyer));
        }

        [Fact]
        public void BuyingSomethingAlreadySoldIsRefused()
        {
            var buyer = BuyerAtMerchant(out var seller);
            var auction = Listed(seller, Item(7), 2_000);
            auction.Sold = true;
            buyer.Search.Add(auction);

            try
            {
                var result = Buy(buyer, auction.AuctionID);

                Assert.Equal(ItemActionReason.MarketItemSold, result.Reason);
                Assert.Equal(2, FailureOf(buyer));
            }
            finally
            {
                Drop(auction);
            }
        }

        [Fact]
        public void BuyingSomethingExpiredIsRefused()
        {
            var buyer = BuyerAtMerchant(out var seller);
            var auction = Listed(seller, Item(7), 2_000);
            auction.Expired = true;
            buyer.Search.Add(auction);

            try
            {
                var result = Buy(buyer, auction.AuctionID);

                Assert.Equal(ItemActionReason.MarketItemExpired, result.Reason);
                Assert.Equal(3, FailureOf(buyer));
            }
            finally
            {
                Drop(auction);
            }
        }

        [Fact]
        public void BuyingYourOwnListingIsRefused()
        {
            var buyer = BuyerAtMerchant(out _);
            var auction = Listed(buyer, Item(7), 2_000);
            buyer.Account.Auctions.AddLast(auction);
            buyer.Search.Add(auction);

            try
            {
                var result = Buy(buyer, auction.AuctionID);

                Assert.Equal(ItemActionReason.MarketOwnListing, result.Reason);
                Assert.Equal(6, FailureOf(buyer));
                Assert.Equal(10_000u, buyer.Account.Gold);
            }
            finally
            {
                Drop(auction);
            }
        }

        [Fact]
        public void BuyingWithoutTheGoldIsRefused()
        {
            var buyer = BuyerAtMerchant(out var seller, gold: 1_000);
            var auction = Listed(seller, Item(7), 2_000);
            buyer.Search.Add(auction);

            try
            {
                var result = Buy(buyer, auction.AuctionID);

                Assert.Equal(ItemActionReason.MarketNotEnoughGold, result.Reason);
                Assert.Equal(4, FailureOf(buyer));
                Assert.False(auction.Sold);
            }
            finally
            {
                Drop(auction);
            }
        }

        [Fact]
        public void BiddingBelowTheAskingPriceIsRefused()
        {
            var buyer = BuyerAtMerchant(out var seller);
            var auction = Listed(seller, Item(7), 2_000, MarketItemType.Auction);
            buyer.Search.Add(auction);

            try
            {
                var result = Buy(buyer, auction.AuctionID, 1_000);

                Assert.Equal(ItemActionReason.MarketBidTooLow, result.Reason);
                Assert.Equal(9, FailureOf(buyer));
            }
            finally
            {
                Drop(auction);
            }
        }

        [Fact]
        public void BiddingEnoughHoldsTheGoldAndRecordsTheBid()
        {
            var buyer = BuyerAtMerchant(out var seller);
            var auction = Listed(seller, Item(7), 2_000, MarketItemType.Auction);
            buyer.Search.Add(auction);

            try
            {
                var result = Buy(buyer, auction.AuctionID, 2_500);

                Assert.True(result.Success);
                Assert.Equal(2_500u, auction.CurrentBid);
                Assert.Same(buyer.Info, auction.CurrentBuyerInfo);
                Assert.Equal(7_500u, buyer.Account.Gold);
                Assert.Equal(2_500u, Assert.Single(buyer.Packets.OfType<S.LoseGold>()).Gold);
            }
            finally
            {
                Drop(auction);
            }
        }

        [Fact]
        public void BuyingAnAuctionThatIsNotOnTheListIsRefusedAsOutOfRange()
        {
            var buyer = BuyerAtMerchant(out _);

            var result = Buy(buyer, 4_242);

            Assert.Equal(ItemActionReason.MarketOutOfRange, result.Reason);
            Assert.Equal(7, FailureOf(buyer));
        }

        /// <summary>
        /// The numbers are the client's contract, so the table that produces them is pinned one row at
        /// a time. Several reasons share a code on purpose: the domain is finer than the client.
        /// </summary>
        [Theory]
        [InlineData(ItemActionReason.MarketDead, 0)]
        [InlineData(ItemActionReason.MarketNotAtMerchant, 1)]
        [InlineData(ItemActionReason.MarketItemSold, 2)]
        [InlineData(ItemActionReason.MarketItemExpired, 3)]
        [InlineData(ItemActionReason.MarketItemGone, 3)]
        [InlineData(ItemActionReason.MarketNotEnoughGold, 4)]
        [InlineData(ItemActionReason.MarketNotEnoughCredit, 4)]
        [InlineData(ItemActionReason.MarketNoRoom, 5)]
        [InlineData(ItemActionReason.MarketOwnListing, 6)]
        [InlineData(ItemActionReason.MarketOutOfRange, 7)]
        [InlineData(ItemActionReason.MarketGoldOverflow, 8)]
        [InlineData(ItemActionReason.MarketBidTooLow, 9)]
        [InlineData(ItemActionReason.MarketNothingToTake, 9)]
        [InlineData(ItemActionReason.MarketAuctionEnded, 10)]
        public void TheMarketCodesAreTheOnesTheClientKnows(ItemActionReason reason, int code)
        {
            Assert.Equal((byte)code, ItemEffectPresenter.MarketCode(reason));
        }
    }
}
