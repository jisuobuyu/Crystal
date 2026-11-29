using Server.MirObjects.Items;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// Moving an item between the bag and the account stash had its slot and binding rules written
    /// out twice, once in <c>PlayerObject.StoreItem</c> and once in <c>TakeBackItem</c>, each refusal
    /// being a bare <c>Enqueue(packet); return;</c>. They are plain data in, reason out here; the
    /// "is the stash window even open" part stays on the player, because it needs the map.
    /// </summary>
    public class ItemStorageRulesTests
    {
        /// <summary>Two usable slots by default, so the index limit can be tested separately.</summary>
        private const int Usable = 2;

        private static UserItem[] Slots(params UserItem[] items)
        {
            var slots = new UserItem[items.Length + Usable];
            items.CopyTo(slots, 0);
            return slots;
        }

        private static UserItem Item(BindMode bind = BindMode.None)
        {
            return new UserItem(new ItemInfo { StackSize = 1, Type = ItemType.Weapon, Bind = bind });
        }

        private static bool IsUsable(int index) => index < Usable;

        [Fact]
        public void Store_SourceSlotOutsideTheBag_IsInvalidInventorySlot()
        {
            var bag = Slots(Item());

            Assert.Equal(ItemActionReason.InvalidInventorySlot,
                ItemStorageRules.CheckStore(bag, bag.Length, Slots(), 0, IsUsable));
        }

        [Fact]
        public void Store_TargetSlotOutsideTheStash_IsInvalidStorageSlot()
        {
            var bag = Slots(Item());

            Assert.Equal(ItemActionReason.InvalidStorageSlot,
                ItemStorageRules.CheckStore(bag, 0, Slots(), 99, IsUsable));
        }

        /// <summary>The stash array is longer than the part a player has actually unlocked.</summary>
        [Fact]
        public void Store_SlotBeyondTheUnlockedGrid_IsInvalidStorageSlot()
        {
            var bag = Slots(Item());

            Assert.Equal(ItemActionReason.InvalidStorageSlot,
                ItemStorageRules.CheckStore(bag, 0, Slots(), Usable, IsUsable));
        }

        [Fact]
        public void Store_EmptySourceSlot_IsItemNotFound()
        {
            var bag = Slots();
            bag[0] = null;

            Assert.Equal(ItemActionReason.ItemNotFound, ItemStorageRules.CheckStore(bag, 0, Slots(), 0, IsUsable));
        }

        [Fact]
        public void Store_ItemBoundAgainstStoring_IsBindRestricted()
        {
            var bag = Slots(Item(BindMode.DontStore));

            Assert.Equal(ItemActionReason.BindRestricted, ItemStorageRules.CheckStore(bag, 0, Slots(), 0, IsUsable));
        }

        [Fact]
        public void Store_RentedItemBoundAgainstStoring_IsRentalRestricted()
        {
            var item = Item();
            item.RentalInformation = new RentalInformation { BindingFlags = BindMode.DontStore };

            Assert.Equal(ItemActionReason.RentalRestricted, ItemStorageRules.CheckStore(Slots(item), 0, Slots(), 0, IsUsable));
        }

        [Fact]
        public void Store_TargetSlotAlreadyHeld_IsStorageSlotOccupied()
        {
            var stash = Slots();
            stash[0] = Item();

            Assert.Equal(ItemActionReason.StorageSlotOccupied, ItemStorageRules.CheckStore(Slots(Item()), 0, stash, 0, IsUsable));
        }

        [Fact]
        public void Store_StorableItemIntoFreeSlot_HasNoReason()
        {
            Assert.Equal(ItemActionReason.None, ItemStorageRules.CheckStore(Slots(Item()), 0, Slots(), 0, IsUsable));
        }

        [Fact]
        public void TakeBack_SourceSlotOutsideTheStash_IsInvalidStorageSlot()
        {
            var stash = Slots(Item());

            Assert.Equal(ItemActionReason.InvalidStorageSlot,
                ItemStorageRules.CheckTakeBack(stash, stash.Length, Slots(), 0, IsUsable));
        }

        [Fact]
        public void TakeBack_SourceSlotBeyondTheUnlockedGrid_IsInvalidStorageSlot()
        {
            Assert.Equal(ItemActionReason.InvalidStorageSlot,
                ItemStorageRules.CheckTakeBack(Slots(Item()), Usable, Slots(), 0, IsUsable));
        }

        [Fact]
        public void TakeBack_TargetSlotOutsideTheBag_IsInvalidInventorySlot()
        {
            var bag = Slots();

            Assert.Equal(ItemActionReason.InvalidInventorySlot,
                ItemStorageRules.CheckTakeBack(Slots(Item()), 0, bag, bag.Length, IsUsable));
        }

        [Fact]
        public void TakeBack_EmptySourceSlot_IsItemNotFound()
        {
            Assert.Equal(ItemActionReason.ItemNotFound, ItemStorageRules.CheckTakeBack(Slots(), 0, Slots(), 0, IsUsable));
        }

        /// <summary>Taking your own item out of the stash is not a store, so DontStore does not block it.</summary>
        [Fact]
        public void TakeBack_ItemBoundAgainstStoring_IsStillAllowed()
        {
            Assert.Equal(ItemActionReason.None,
                ItemStorageRules.CheckTakeBack(Slots(Item(BindMode.DontStore)), 0, Slots(), 0, IsUsable));
        }

        [Fact]
        public void TakeBack_TargetSlotAlreadyHeld_IsStorageSlotOccupied()
        {
            var bag = Slots();
            bag[0] = Item();

            Assert.Equal(ItemActionReason.StorageSlotOccupied,
                ItemStorageRules.CheckTakeBack(Slots(Item()), 0, bag, 0, IsUsable));
        }
    }
}
