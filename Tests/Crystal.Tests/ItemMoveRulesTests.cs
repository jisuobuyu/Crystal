using Server.MirObjects.Items;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// Reordering items inside one grid used to be decided inside <c>PlayerObject.MoveItem</c>, where
    /// a bad slot and an empty source were both a bare <c>Enqueue(packet); return;</c>. The slot rules
    /// are arrays in, reason out.
    /// </summary>
    public class ItemMoveRulesTests
    {
        private static UserItem Item()
        {
            return new UserItem(new ItemInfo { StackSize = 1, Type = ItemType.Weapon });
        }

        private static UserItem[] Grid(params UserItem[] items)
        {
            var slots = new UserItem[Math.Max(items.Length, 1) + 1];
            items.CopyTo(slots, 0);
            return slots;
        }

        [Fact]
        public void MissingGrid_IsInvalidGrid()
        {
            Assert.Equal(ItemActionReason.InvalidGrid, ItemMoveRules.CheckMove(null, 0, 1));
        }

        [Fact]
        public void SlotOutsideTheGrid_IsSlotOutOfRange()
        {
            var grid = Grid(Item());

            Assert.Equal(ItemActionReason.SlotOutOfRange, ItemMoveRules.CheckMove(grid, -1, 0));
            Assert.Equal(ItemActionReason.SlotOutOfRange, ItemMoveRules.CheckMove(grid, 0, -1));
            Assert.Equal(ItemActionReason.SlotOutOfRange, ItemMoveRules.CheckMove(grid, grid.Length, 0));
            Assert.Equal(ItemActionReason.SlotOutOfRange, ItemMoveRules.CheckMove(grid, 0, grid.Length));
        }

        /// <summary>Moving out of an empty slot is the one refusal the player is told about.</summary>
        [Fact]
        public void EmptySourceSlot_IsItemNotFound()
        {
            Assert.Equal(ItemActionReason.ItemNotFound, ItemMoveRules.CheckMove(Grid(), 0, 1));
        }

        [Fact]
        public void SwappingIntoAnEmptySlot_HasNoReason()
        {
            Assert.Equal(ItemActionReason.None, ItemMoveRules.CheckMove(Grid(Item()), 0, 1));
        }

        [Fact]
        public void SwappingTwoItems_HasNoReason()
        {
            Assert.Equal(ItemActionReason.None, ItemMoveRules.CheckMove(Grid(Item(), Item()), 0, 1));
        }

        /// <summary>Moving a slot onto itself is a legal no-op, not a refusal.</summary>
        [Fact]
        public void MovingASlotOntoItself_HasNoReason()
        {
            Assert.Equal(ItemActionReason.None, ItemMoveRules.CheckMove(Grid(Item()), 0, 0));
        }

        [Fact]
        public void Storage_SlotBeyondTheUnlockedGrid_IsInvalidStorageSlot()
        {
            var storage = Grid(Item(), Item());

            Func<int, bool> onlyFirstTwo = index => index < 2;

            Assert.Equal(ItemActionReason.InvalidStorageSlot,
                ItemMoveRules.CheckStorageMove(storage, 2, 0, onlyFirstTwo));
            Assert.Equal(ItemActionReason.InvalidStorageSlot,
                ItemMoveRules.CheckStorageMove(storage, 0, 2, onlyFirstTwo));
        }

        [Fact]
        public void Storage_SlotOutsideTheArray_IsInvalidStorageSlot()
        {
            var storage = Grid(Item());

            Assert.Equal(ItemActionReason.InvalidStorageSlot,
                ItemMoveRules.CheckStorageMove(storage, storage.Length, 0, _ => true));
        }

        [Fact]
        public void Storage_EmptySourceSlot_IsItemNotFound()
        {
            Assert.Equal(ItemActionReason.ItemNotFound, ItemMoveRules.CheckStorageMove(Grid(), 0, 1, _ => true));
        }

        [Fact]
        public void Storage_SwapOfTwoUnlockedSlots_HasNoReason()
        {
            Assert.Equal(ItemActionReason.None, ItemMoveRules.CheckStorageMove(Grid(Item(), Item()), 0, 1, _ => true));
        }
    }
}
