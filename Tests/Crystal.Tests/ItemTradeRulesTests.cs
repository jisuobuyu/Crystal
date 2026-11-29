using Server.MirObjects.Items;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// Moving an item between the bag and the trade window used to be decided inside
    /// <c>PlayerObject.DepositTradeItem</c>/<c>RetrieveTradeItem</c>, where every refusal was a bare
    /// <c>Enqueue(p); return;</c> on a packet whose only field was success. The rules are plain
    /// arrays in, reason out, so they can be asserted without a player or a socket.
    /// </summary>
    public class ItemTradeRulesTests
    {
        private static UserItem[] Bag(params UserItem[] items)
        {
            var slots = new UserItem[Math.Max(items.Length, 1) + 1];
            items.CopyTo(slots, 0);
            return slots;
        }

        private static UserItem Item(BindMode bind = BindMode.None)
        {
            return new UserItem(new ItemInfo { StackSize = 1, Type = ItemType.Weapon, Bind = bind });
        }

        [Fact]
        public void Deposit_SourceSlotOutsideTheBag_IsInvalidInventorySlot()
        {
            var bag = Bag(Item());

            Assert.Equal(ItemActionReason.InvalidInventorySlot,
                ItemTradeRules.CheckDeposit(bag, bag.Length, Bag(), 0));
            Assert.Equal(ItemActionReason.InvalidInventorySlot,
                ItemTradeRules.CheckDeposit(bag, -1, Bag(), 0));
        }

        [Fact]
        public void Deposit_TargetSlotOutsideTheTradeWindow_IsInvalidTradeSlot()
        {
            var bag = Bag(Item());

            Assert.Equal(ItemActionReason.InvalidTradeSlot,
                ItemTradeRules.CheckDeposit(bag, 0, Bag(), 99));
        }

        [Fact]
        public void Deposit_EmptySourceSlot_IsItemNotFound()
        {
            var bag = Bag();
            bag[0] = null;

            Assert.Equal(ItemActionReason.ItemNotFound, ItemTradeRules.CheckDeposit(bag, 0, Bag(), 0));
        }

        [Fact]
        public void Deposit_ItemBoundAgainstTrading_IsBindRestricted()
        {
            var bag = Bag(Item(BindMode.DontTrade));

            Assert.Equal(ItemActionReason.BindRestricted, ItemTradeRules.CheckDeposit(bag, 0, Bag(), 0));
        }

        /// <summary>A rented item keeps its owner's binding flags, which may forbid trading.</summary>
        [Fact]
        public void Deposit_RentedItemBoundAgainstTrading_IsRentalRestricted()
        {
            var item = Item();
            item.RentalInformation = new RentalInformation { BindingFlags = BindMode.DontTrade };

            Assert.Equal(ItemActionReason.RentalRestricted, ItemTradeRules.CheckDeposit(Bag(item), 0, Bag(), 0));
        }

        [Fact]
        public void Deposit_TargetSlotAlreadyHeld_IsTradeSlotOccupied()
        {
            var bag = Bag(Item());
            var trade = Bag();
            trade[0] = Item();

            Assert.Equal(ItemActionReason.TradeSlotOccupied, ItemTradeRules.CheckDeposit(bag, 0, trade, 0));
        }

        [Fact]
        public void Deposit_TradableItemIntoFreeSlot_HasNoReason()
        {
            var bag = Bag(Item());

            Assert.Equal(ItemActionReason.None, ItemTradeRules.CheckDeposit(bag, 0, Bag(), 0));
        }

        [Fact]
        public void Retrieve_SourceSlotOutsideTheTradeWindow_IsInvalidTradeSlot()
        {
            var trade = Bag(Item());

            Assert.Equal(ItemActionReason.InvalidTradeSlot,
                ItemTradeRules.CheckRetrieve(trade, trade.Length, Bag(), 0));
        }

        [Fact]
        public void Retrieve_TargetSlotOutsideTheBag_IsInvalidInventorySlot()
        {
            var trade = Bag(Item());

            Assert.Equal(ItemActionReason.InvalidInventorySlot,
                ItemTradeRules.CheckRetrieve(trade, 0, Bag(), 99));
        }

        [Fact]
        public void Retrieve_EmptyTradeSlot_IsItemNotFound()
        {
            Assert.Equal(ItemActionReason.ItemNotFound, ItemTradeRules.CheckRetrieve(Bag(), 0, Bag(), 0));
        }

        /// <summary>
        /// Taking your own item back out of the window is never a trade, so the DontTrade binding
        /// that blocked the deposit does not block the return.
        /// </summary>
        [Fact]
        public void Retrieve_ItemBoundAgainstTrading_IsStillAllowed()
        {
            var trade = Bag(Item(BindMode.DontTrade));

            Assert.Equal(ItemActionReason.None, ItemTradeRules.CheckRetrieve(trade, 0, Bag(), 0));
        }

        [Fact]
        public void Retrieve_TargetSlotAlreadyHeld_IsTradeSlotOccupied()
        {
            var trade = Bag(Item());
            var bag = Bag();
            bag[0] = Item();

            Assert.Equal(ItemActionReason.TradeSlotOccupied, ItemTradeRules.CheckRetrieve(trade, 0, bag, 0));
        }
    }
}
