using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The two ends of a trade: cancelling puts the escrow back, and confirming swaps it. Both talk
    /// to two clients, which is why they are the first flows through the recipient dimension.
    /// </summary>
    [Collection("Envir")]
    public class TradeSettlementTests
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

        /// <summary>
        /// The client moves the item out of the trade grid when it sees this packet. Without it a
        /// cancelled trade leaves the item nowhere on screen, because <c>S.TradeCancel</c> only
        /// resets the dialog.
        /// </summary>
        [Fact]
        public void CancellingTellsTheOwnerWhereTheItemWentBackTo()
        {
            var (holder, other) = Trading();
            var item = Item(7);
            holder.Info.Trade[0] = item;

            holder.TradeCancel();

            var returned = Assert.Single(holder.Packets.OfType<S.RetrieveTradeItem>());

            Assert.Equal(0, returned.From);
            Assert.True(returned.Success);
            Assert.Contains(item, holder.Info.Inventory);
            Assert.IsType<S.TradeCancel>(holder.Packets.Last());
        }

        [Fact]
        public void UnconfirmingOnlyReleasesTheLock()
        {
            var (holder, other) = Trading();
            holder.TradeLocked = true;

            ItemEffectPresenter.Apply(holder, holder.TradeConfirm(false));

            Assert.False(holder.TradeLocked);
            Assert.Empty(holder.Packets);
            Assert.Empty(holder.Chats);
            Assert.Empty(other.Packets);
            Assert.Empty(other.Chats);
        }

        [Fact]
        public void ConfirmingWithoutAPartnerCancelsQuietly()
        {
            var holder = Headless.Player(1, "Holder");
            holder.TradeLocked = true;

            ItemEffectPresenter.Apply(holder, holder.TradeConfirm(true));

            Assert.False(holder.TradeLocked);
            Assert.Empty(holder.Packets);
            Assert.Empty(holder.Chats);
        }

        [Fact]
        public void ConfirmingWhileOutOfRangeCancelsAndBothAreTold()
        {
            var (holder, other) = Trading();
            other.Info.CurrentLocation = new(50, 50);

            ItemEffectPresenter.Apply(holder, holder.TradeConfirm(true));

            Assert.IsType<S.TradeCancel>(holder.Packets.Last());
            Assert.IsType<S.TradeCancel>(other.Packets.Last());
            Assert.Null(holder.TradePartner);
        }

        [Fact]
        public void ConfirmingWhileThePartnerHasNotLockedOnlyTellsThePartner()
        {
            var (holder, other) = Trading();
            holder.Info.Trade[0] = Item(7);

            ItemEffectPresenter.Apply(holder, holder.TradeConfirm(true));

            Assert.True(holder.TradeLocked);
            Assert.False(other.TradeLocked);
            Assert.Single(other.Chats);
            Assert.Empty(holder.Chats);
            Assert.Empty(holder.Packets);
            Assert.Empty(other.Packets);
        }

        [Fact]
        public void AFullReceiverStopsTheTradeAndTellsBothSides()
        {
            var (holder, other) = Trading();
            holder.Info.Trade[0] = Item(7);
            holder.TradeLocked = other.TradeLocked = true;
            for (int i = 0; i < other.Info.Inventory.Length; i++) other.Info.Inventory[i] = Item((ulong)i + 100);

            ItemEffectPresenter.Apply(holder, holder.TradeConfirm(true));

            Assert.Same(Item(7).GetType(), holder.Info.Trade[0].GetType());
            Assert.NotNull(holder.Info.Trade[0]);
            Assert.Single(holder.Chats);
            Assert.Single(other.Chats);
            Assert.True(Assert.Single(holder.Packets.OfType<S.TradeCancel>()).Unlock);
            Assert.True(Assert.Single(other.Packets.OfType<S.TradeCancel>()).Unlock);
            Assert.False(holder.TradeLocked);
            Assert.False(other.TradeLocked);
            Assert.NotNull(holder.TradePartner);
        }

        [Fact]
        public void ASuccessfulTradeSwapsItemsAndTellsBothSides()
        {
            var (holder, other) = Trading();
            var item = Item(7);
            var theirItem = Item(8);
            holder.Info.Trade[0] = item;
            other.Info.Trade[0] = theirItem;
            holder.TradeLocked = other.TradeLocked = true;

            ItemEffectPresenter.Apply(holder, holder.TradeConfirm(true));

            Assert.Contains(item, other.Info.Inventory);
            Assert.Contains(theirItem, holder.Info.Inventory);
            Assert.Null(holder.Info.Trade[0]);
            Assert.Null(other.Info.Trade[0]);

            Assert.Single(holder.Packets.OfType<S.TradeConfirm>());
            Assert.Single(other.Packets.OfType<S.TradeConfirm>());
            Assert.Single(holder.Chats);
            Assert.Single(other.Chats);

            Assert.Null(holder.TradePartner);
            Assert.Null(other.TradePartner);
            Assert.False(holder.TradeLocked);
            Assert.False(other.TradeLocked);
        }

        [Fact]
        public void CancellingUnlocksAndTellsBothSidesTheTradeIsOver()
        {
            var (holder, other) = Trading();
            holder.TradeLocked = other.TradeLocked = true;

            holder.TradeCancel();

            Assert.Null(holder.TradePartner);
            Assert.Null(other.TradePartner);
            Assert.False(holder.TradeLocked);
            Assert.False(other.TradeLocked);

            Assert.False(Assert.Single(holder.Packets.OfType<S.TradeCancel>()).Unlock);
            Assert.False(Assert.Single(other.Packets.OfType<S.TradeCancel>()).Unlock);
        }

        /// <summary>
        /// When the bag is full there is nowhere to put the item back, so it is mailed instead and the
        /// owner is told to take it off the screen. No retrieve echo, because nothing went into the bag.
        /// </summary>
        [Fact]
        public void CancellingIntoAFullBagMailsTheItemInstead()
        {
            var (holder, other) = Trading();
            var item = Item(7);
            holder.Info.Trade[0] = item;

            for (int i = 0; i < holder.Info.Inventory.Length; i++)
                holder.Info.Inventory[i] = Item((ulong)i + 100);

            // The mail is addressed by character index, so the character has to exist.
            using var known = Headless.Known(holder.Info);

            holder.TradeCancel();

            Assert.Null(holder.Info.Trade[0]);
            Assert.DoesNotContain(item, holder.Info.Inventory);

            Assert.Equal(item.UniqueID, Assert.Single(holder.Packets.OfType<S.DeleteItem>()).UniqueID);
            Assert.Empty(holder.Packets.OfType<S.RetrieveTradeItem>());
            Assert.IsType<S.TradeCancel>(holder.Packets.Last());

            var mail = Assert.Single(holder.Info.Mail);
            Assert.Same(item, Assert.Single(mail.Items));
        }
    }
}
