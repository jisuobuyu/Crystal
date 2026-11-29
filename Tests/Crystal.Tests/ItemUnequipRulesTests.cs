using Server.MirObjects.Items;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// Taking an item off used to be decided inside <c>PlayerObject.RemoveItem</c>: a cursed item, a
    /// wedding ring, a bound item headed for the stash, being mounted, a full bag. Two of those
    /// refusals sent the client <em>nothing at all</em>, which is why the result carries a silence
    /// flag rather than every refusal being a packet.
    /// </summary>
    public class ItemUnequipRulesTests
    {
        private static UserItem[] Bag(params UserItem[] items)
        {
            var slots = new UserItem[Math.Max(items.Length, 1) + 1];
            items.CopyTo(slots, 0);
            return slots;
        }

        private static UserItem Item(ItemType type = ItemType.Armour, BindMode bind = BindMode.None)
        {
            return new UserItem(new ItemInfo { StackSize = 1, Type = type, Bind = bind });
        }

        [Fact]
        public void MissingDestination_IsInvalidGrid()
        {
            Assert.Equal(ItemActionReason.InvalidGrid,
                ItemUnequipRules.CheckRemove(null, 0, Item(), ridingMount: false, unlockCurse: false, stashing: false, freeSpace: 1));
        }

        [Fact]
        public void SlotOutsideTheBag_IsSlotOutOfRange()
        {
            var bag = Bag();

            Assert.Equal(ItemActionReason.SlotOutOfRange,
                ItemUnequipRules.CheckRemove(bag, bag.Length, Item(), ridingMount: false, unlockCurse: false, stashing: false, freeSpace: 1));
        }

        [Fact]
        public void MissingItem_IsItemNotFound()
        {
            Assert.Equal(ItemActionReason.ItemNotFound,
                ItemUnequipRules.CheckRemove(Bag(), 0, null, ridingMount: false, unlockCurse: false, stashing: false, freeSpace: 1));
        }

        [Fact]
        public void CursedItemWithoutUnlock_IsTargetCursed()
        {
            var item = Item();
            item.Cursed = true;

            Assert.Equal(ItemActionReason.TargetCursed,
                ItemUnequipRules.CheckRemove(Bag(), 0, item, ridingMount: false, unlockCurse: false, stashing: false, freeSpace: 1));
        }

        /// <summary>Having paid to unlock the curse is what lets the item come off.</summary>
        [Fact]
        public void CursedItemWithUnlock_IsAllowed()
        {
            var item = Item();
            item.Cursed = true;

            Assert.Equal(ItemActionReason.None,
                ItemUnequipRules.CheckRemove(Bag(), 0, item, ridingMount: false, unlockCurse: true, stashing: false, freeSpace: 1));
        }

        [Fact]
        public void WeddingRing_IsWeddingRingBound()
        {
            var item = Item();
            item.WeddingRing = 42;

            Assert.Equal(ItemActionReason.WeddingRingBound,
                ItemUnequipRules.CheckRemove(Bag(), 0, item, ridingMount: false, unlockCurse: false, stashing: false, freeSpace: 1));
        }

        [Fact]
        public void StashingAnItemBoundAgainstStoring_IsBindRestricted()
        {
            Assert.Equal(ItemActionReason.BindRestricted,
                ItemUnequipRules.CheckRemove(Bag(), 0, Item(bind: BindMode.DontStore), ridingMount: false, unlockCurse: false, stashing: true, freeSpace: 1));
        }

        [Fact]
        public void StashingARentedItemBoundAgainstStoring_IsBindRestricted()
        {
            var item = Item();
            item.RentalInformation = new RentalInformation { BindingFlags = BindMode.DontStore };

            Assert.Equal(ItemActionReason.BindRestricted,
                ItemUnequipRules.CheckRemove(Bag(), 0, item, ridingMount: false, unlockCurse: false, stashing: true, freeSpace: 1));
        }

        /// <summary>Only the stash refuses a bound item; the bag it came off into does not care.</summary>
        [Fact]
        public void TakingABoundItemIntoTheBag_IsAllowed()
        {
            Assert.Equal(ItemActionReason.None,
                ItemUnequipRules.CheckRemove(Bag(), 0, Item(bind: BindMode.DontStore), ridingMount: false, unlockCurse: false, stashing: false, freeSpace: 1));
        }

        [Fact]
        public void ArmourWhileRidingAMount_IsRidingMountRestricted()
        {
            Assert.Equal(ItemActionReason.RidingMountRestricted,
                ItemUnequipRules.CheckRemove(Bag(), 0, Item(), ridingMount: true, unlockCurse: false, stashing: false, freeSpace: 1));
        }

        [Fact]
        public void TorchWhileRidingAMount_IsAllowed()
        {
            Assert.Equal(ItemActionReason.None,
                ItemUnequipRules.CheckRemove(Bag(), 0, Item(ItemType.Torch), ridingMount: true, unlockCurse: false, stashing: false, freeSpace: 1));
        }

        [Fact]
        public void TargetSlotAlreadyHeld_IsSlotOccupied()
        {
            Assert.Equal(ItemActionReason.SlotOccupied,
                ItemUnequipRules.CheckRemove(Bag(Item()), 0, Item(), ridingMount: false, unlockCurse: false, stashing: false, freeSpace: 1));
        }

        /// <summary>
        /// A bag with nowhere to put the item is a different refusal from one occupied slot: the first
        /// was silent, the second was echoed.
        /// </summary>
        [Fact]
        public void FullBag_IsNoBagSpace()
        {
            Assert.Equal(ItemActionReason.NoBagSpace,
                ItemUnequipRules.CheckRemove(Bag(), 0, Item(), ridingMount: false, unlockCurse: false, stashing: false, freeSpace: 0));
        }

        [Fact]
        public void EmptySlotAndAValidItem_IsAllowed()
        {
            Assert.Equal(ItemActionReason.None,
                ItemUnequipRules.CheckRemove(Bag(), 0, Item(), ridingMount: false, unlockCurse: false, stashing: false, freeSpace: 1));
        }

        /// <summary>
        /// The pieces are exposed because the socket path checks them in a different order. Taking a
        /// gem out refuses a mounted player before it refuses a bound item; taking equipment off does
        /// the opposite. When both are true the first one wins, and the two paths used to disagree.
        /// </summary>
        [Fact]
        public void TheSocketOrderPutsTheMountBeforeTheStashBinding()
        {
            var bound = Item(bind: BindMode.DontStore);

            // Equipment order: the binding is checked first and echoes.
            Assert.Equal(ItemActionReason.BindRestricted,
                ItemUnequipRules.CheckRemove(Bag(), 0, bound, ridingMount: true, unlockCurse: false, stashing: true, freeSpace: 1));

            // Socket order: the mount is checked first, and that one was silent.
            var socketOrder = ItemUnequipRules.CheckItemState(bound, unlockCurse: false);
            if (socketOrder == ItemActionReason.None) socketOrder = ItemUnequipRules.CheckCanCarry(bound, ridingMount: true, freeSpace: 1);

            Assert.Equal(ItemActionReason.RidingMountRestricted, socketOrder);
            Assert.True(ItemUnequipRules.IsSilentRefusal(socketOrder));
        }
        /// <summary>
        /// Three refusals used to send the client nothing: the slot was out of range, the player was
        /// mounted, or the bag had no room. Sending an echo for them would tell the client
        /// something it was never told, so the distinction is kept.
        /// </summary>
        [Fact]
        public void TheThreeHistoricallySilentRefusalsAreNamed()
        {
            Assert.True(ItemUnequipRules.IsSilentRefusal(ItemActionReason.SlotOutOfRange));
            Assert.True(ItemUnequipRules.IsSilentRefusal(ItemActionReason.RidingMountRestricted));
            Assert.True(ItemUnequipRules.IsSilentRefusal(ItemActionReason.NoBagSpace));

            Assert.False(ItemUnequipRules.IsSilentRefusal(ItemActionReason.ItemNotFound));
            Assert.False(ItemUnequipRules.IsSilentRefusal(ItemActionReason.TargetCursed));
            Assert.False(ItemUnequipRules.IsSilentRefusal(ItemActionReason.WeddingRingBound));
            Assert.False(ItemUnequipRules.IsSilentRefusal(ItemActionReason.BindRestricted));
        }
    }
}
