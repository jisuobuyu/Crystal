using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using Server.MirObjects.Items;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The trade window is mirrored: whatever one player puts on the table, moves about, or takes
    /// back is re-sent to the other player as the whole grid. These cases pin who is told, and with
    /// what, before the send moves out of the object model and behind the effect seam.
    /// </summary>
    [Collection("Envir")]
    public class TradeWindowTests
    {
        private static UserItem Item(ulong id, ushort count = 1)
        {
            return new UserItem(new ItemInfo { Name = "Test", StackSize = 100, Type = ItemType.Potion })
            { UniqueID = id, Count = count };
        }

        private static (TestPlayer holder, TestPlayer other) Trading()
        {
            var holder = Headless.Player(1, "Holder");
            var other = Headless.Player(2, "Other");

            holder.TradePartner = other;
            other.TradePartner = holder;

            Headless.Facing(holder, other);

            return (holder, other);
        }

        [Fact]
        public void DepositingShowsTheOtherSideWhatIsOnOffer()
        {
            var (holder, other) = Trading();
            var item = Item(7);
            holder.Info.Inventory[0] = item;

            var result = holder.DepositTradeItem(0, 0);
            ItemEffectPresenter.Apply(holder, result);

            Assert.True(result.Success);
            Assert.Same(item, Assert.Single(other.Packets.OfType<S.TradeItem>()).TradeItems[0]);
            Assert.Empty(holder.Packets.OfType<S.TradeItem>());
        }

        [Fact]
        public void TakingAnItemOffTheTableShowsTheOtherSideItIsGone()
        {
            var (holder, other) = Trading();
            holder.Info.Inventory[0] = Item(7);
            holder.DepositTradeItem(0, 0);
            other.Packets.Clear();

            var result = holder.RetrieveTradeItem(0, 0);
            ItemEffectPresenter.Apply(holder, result);

            Assert.True(result.Success);
            Assert.Null(Assert.Single(other.Packets.OfType<S.TradeItem>()).TradeItems[0]);
        }

        [Fact]
        public void RearrangingTheWindowSwapsWhatTheOtherSideSees()
        {
            var (holder, other) = Trading();
            var first = Item(7);
            var second = Item(8);
            holder.Info.Inventory[0] = first;
            holder.Info.Inventory[1] = second;
            holder.DepositTradeItem(0, 0);
            holder.DepositTradeItem(1, 1);
            other.Packets.Clear();

            var result = holder.MoveItem(MirGridType.Trade, 0, 1);
            ItemEffectPresenter.Apply(holder, result);

            Assert.True(result.Success);

            var shown = Assert.Single(other.Packets.OfType<S.TradeItem>()).TradeItems;

            Assert.Same(second, shown[0]);
            Assert.Same(first, shown[1]);
        }

        /// <summary>
        /// Pins a shape worth knowing about: the window is re-sent before the move is even checked,
        /// so a refused rearrangement still tells the other side — with the contents it already had.
        /// </summary>
        [Fact]
        public void RearrangingAnEmptySlotStillRefreshesTheOtherSide()
        {
            var (holder, other) = Trading();
            var item = Item(7);
            holder.Info.Inventory[0] = item;
            holder.DepositTradeItem(0, 0);
            other.Packets.Clear();

            var result = holder.MoveItem(MirGridType.Trade, 1, 2);
            ItemEffectPresenter.Apply(holder, result);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.ItemNotFound, result.Reason);
            Assert.Same(item, Assert.Single(other.Packets.OfType<S.TradeItem>()).TradeItems[0]);
        }

        [Fact]
        public void ChangingTheTableReleasesBothConfirmations()
        {
            var (holder, other) = Trading();
            holder.TradeLocked = true;
            other.TradeLocked = true;
            holder.Info.Inventory[0] = Item(7);

            holder.DepositTradeItem(0, 0);

            Assert.False(holder.TradeLocked);
            Assert.False(other.TradeLocked);
        }

        [Fact]
        public void DepositingWithNobodyWatchingStillWorksAndTellsNobody()
        {
            var holder = Headless.Player(1, "Holder");
            var item = Item(7);
            holder.Info.Inventory[0] = item;

            var result = holder.DepositTradeItem(0, 0);
            ItemEffectPresenter.Apply(holder, result);

            Assert.True(result.Success);
            Assert.Same(item, holder.Info.Trade[0]);
            Assert.Empty(holder.Packets);
        }
    }
}
