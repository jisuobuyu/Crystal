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
    /// The other two ends of a listing: ending an auction early pays the seller after commission, and
    /// taking a listing back either returns the item or pays for it. Both answer with the same eleven
    /// codes the buyer's side does.
    /// </summary>
    [Collection("Envir")]
    public class MarketCollectionTests
    {
        private static UserItem Item(ulong id)
        {
            return new UserItem(new ItemInfo { Name = "Test", StackSize = 1, Type = ItemType.Potion, Weight = 1 })
            { UniqueID = id };
        }

        private static TestPlayer SellerAtMerchant(out TestPlayer buyer, uint gold = 1_000)
        {
            buyer = Headless.Player(2, "Buyer");

            var seller = Headless.Player(1, "Seller");
            Headless.AtNPC(seller, NPCScript.MarketKey);
            seller.Account.Gold = gold;

            // What a player who has searched once already holds: an empty filter, not null.
            seller.MatchName = "";

            return seller;
        }

        private static AuctionInfo Listing(TestPlayer seller, UserItem item, uint price, MarketItemType type = MarketItemType.Auction)
        {
            var auction = new AuctionInfo(seller.Info, item, price, type);

            seller.Account.Auctions.AddLast(auction);
            Envir.Main.AddAuction(auction);

            return auction;
        }

        private static void Drop(TestPlayer seller, AuctionInfo auction)
        {
            seller.Account.Auctions.Remove(auction);
            Envir.Main.RemoveAuction(auction);
        }

        /// <summary>The connection's handlers, minus the socket.</summary>
        private static OperationResult SellNow(TestPlayer seller, ulong auctionID)
        {
            var result = seller.MarketSellNow(auctionID);

            if (result.Silent) return result;

            if (!result.Success)
            {
                seller.Enqueue(new S.MarketFail { Reason = ItemEffectPresenter.MarketCode(result.Reason) });

                return result;
            }

            ItemEffectPresenter.Apply(seller, result);

            return result;
        }

        private static OperationResult TakeBack(TestPlayer seller, MarketCollectionMode mode, ulong auctionID)
        {
            var result = seller.MarketGetBack(mode, auctionID);

            if (result.Silent) return result;

            if (!result.Success)
            {
                seller.Enqueue(new S.MarketFail { Reason = ItemEffectPresenter.MarketCode(result.Reason) });

                return result;
            }

            ItemEffectPresenter.Apply(seller, result);

            return result;
        }

        private static int FailureOf(TestPlayer player)
        {
            return (int)Assert.Single(player.Packets.OfType<S.MarketFail>()).Reason;
        }

        [Fact]
        public void EndingAnAuctionPaysTheSellerAfterCommission()
        {
            var seller = SellerAtMerchant(out var buyer);
            var auction = Listing(seller, Item(7), 2_000);
            auction.CurrentBid = 3_000;
            auction.CurrentBuyerInfo = buyer.Info;
            auction.CurrentBuyerIndex = buyer.Info.Index;

            using var known = Headless.Known(buyer.Info);

            try
            {
                var result = SellNow(seller, auction.AuctionID);

                Assert.True(result.Success);

                // 3000 less the 5% commission.
                Assert.Equal(3_850u, seller.Account.Gold);
                Assert.True(auction.Sold);
                Assert.Empty(seller.Account.Auctions);
                Assert.False(Envir.Main.HasAuction(auction));

                // The winner gets the item through the post.
                Assert.Same(auction.Item, Assert.Single(Assert.Single(buyer.Info.Mail).Items));
                Assert.Single(seller.Packets.OfType<S.MarketSuccess>());
            }
            finally
            {
                Drop(seller, auction);
            }
        }

        [Fact]
        public void EndingAnAuctionWithNoBidIsRefused()
        {
            var seller = SellerAtMerchant(out _);
            var auction = Listing(seller, Item(7), 2_000);

            try
            {
                var result = SellNow(seller, auction.AuctionID);

                Assert.Equal(ItemActionReason.MarketBidTooLow, result.Reason);
                Assert.Equal(9, FailureOf(seller));
                Assert.False(auction.Sold);
            }
            finally
            {
                Drop(seller, auction);
            }
        }

        [Fact]
        public void EndingAnAuctionThatAlreadyEndedIsRefused()
        {
            var seller = SellerAtMerchant(out var buyer);
            var auction = Listing(seller, Item(7), 2_000);
            auction.CurrentBid = 3_000;
            auction.CurrentBuyerInfo = buyer.Info;
            auction.Expired = true;

            using var known = Headless.Known(buyer.Info);

            try
            {
                var result = SellNow(seller, auction.AuctionID);

                Assert.Equal(ItemActionReason.MarketAuctionEnded, result.Reason);
                Assert.Equal(10, FailureOf(seller));
            }
            finally
            {
                Drop(seller, auction);
            }
        }

        [Fact]
        public void EndingAnAuctionAwayFromTheMerchantIsRefused()
        {
            var seller = Headless.Player(1, "Seller");

            var result = SellNow(seller, 1);

            Assert.Equal(ItemActionReason.MarketNotAtMerchant, result.Reason);
            Assert.Equal(1, FailureOf(seller));
        }

        [Fact]
        public void EndingAnAuctionWhenDeadIsRefused()
        {
            var seller = SellerAtMerchant(out _);
            seller.Dead = true;

            var result = SellNow(seller, 1);

            Assert.Equal(ItemActionReason.MarketDead, result.Reason);
            Assert.Equal(0, FailureOf(seller));
        }

        [Fact]
        public void EndingAnAuctionThatIsNotYoursIsRefusedAsOutOfRange()
        {
            var seller = SellerAtMerchant(out _);

            var result = SellNow(seller, 4_242);

            Assert.Equal(ItemActionReason.MarketOutOfRange, result.Reason);
            Assert.Equal(7, FailureOf(seller));
        }

        [Fact]
        public void TakingBackAnUnsoldListingReturnsTheItem()
        {
            var seller = SellerAtMerchant(out _);
            var item = Item(7);
            var auction = Listing(seller, item, 2_000, MarketItemType.Consign);

            try
            {
                var result = TakeBack(seller, MarketCollectionMode.Any, auction.AuctionID);

                Assert.True(result.Success);
                Assert.Contains(item, seller.Info.Inventory);
                Assert.Empty(seller.Account.Auctions);
                Assert.False(Envir.Main.HasAuction(auction));
                Assert.Empty(seller.Packets.OfType<S.MarketFail>());
            }
            finally
            {
                Drop(seller, auction);
            }
        }

        [Fact]
        public void TakingBackASoldListingCollectsTheGoldAfterCommission()
        {
            var seller = SellerAtMerchant(out _);
            var auction = Listing(seller, Item(7), 2_000, MarketItemType.Consign);
            auction.Sold = true;

            try
            {
                var result = TakeBack(seller, MarketCollectionMode.Sold, auction.AuctionID);

                Assert.True(result.Success);

                // 2000 less the 5% commission.
                Assert.Equal(2_900u, seller.Account.Gold);
                Assert.Single(seller.Packets.OfType<S.MarketSuccess>());
                Assert.Empty(seller.Account.Auctions);
            }
            finally
            {
                Drop(seller, auction);
            }
        }

        [Fact]
        public void TakingBackIntoAFullBagIsRefused()
        {
            var seller = SellerAtMerchant(out _);
            var auction = Listing(seller, Item(7), 2_000, MarketItemType.Consign);

            for (int i = 0; i < seller.Info.Inventory.Length; i++)
                seller.Info.Inventory[i] = Item((ulong)i + 100);

            try
            {
                var result = TakeBack(seller, MarketCollectionMode.Any, auction.AuctionID);

                Assert.Equal(ItemActionReason.MarketNoRoom, result.Reason);
                Assert.Equal(5, FailureOf(seller));
                Assert.Single(seller.Account.Auctions);
            }
            finally
            {
                Drop(seller, auction);
            }
        }
    }
}
