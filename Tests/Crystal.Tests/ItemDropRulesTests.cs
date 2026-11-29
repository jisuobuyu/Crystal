using Server.MirObjects.Items;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// Which items may be thrown on the ground was decided inside <c>PlayerObject.DropItem</c>: five
    /// conditions shared one <c>Enqueue(packet); return;</c>. The rules are item and count in, reason
    /// out. Whether the ground actually has room is not a rule — that is the world drop, and it stays
    /// on the player.
    /// </summary>
    public class ItemDropRulesTests
    {
        private static UserItem Item(ushort count = 1, BindMode bind = BindMode.None, ItemType type = ItemType.Weapon)
        {
            return new UserItem(new ItemInfo { StackSize = 10, Type = type, Bind = bind }) { Count = count };
        }

        [Fact]
        public void MissingItem_IsItemNotFound()
        {
            Assert.Equal(ItemActionReason.ItemNotFound, ItemDropRules.CheckDrop(null, 1));
        }

        [Fact]
        public void ZeroOrMoreThanCarried_IsInvalidCount()
        {
            var item = Item(5);

            Assert.Equal(ItemActionReason.InvalidCount, ItemDropRules.CheckDrop(item, 0));
            Assert.Equal(ItemActionReason.InvalidCount, ItemDropRules.CheckDrop(item, 6));
        }

        [Fact]
        public void DroppingTheWholeStack_IsAllowed()
        {
            Assert.Equal(ItemActionReason.None, ItemDropRules.CheckDrop(Item(5), 5));
        }

        [Fact]
        public void PartialDropOfAPlainItem_IsAllowed()
        {
            Assert.Equal(ItemActionReason.None, ItemDropRules.CheckDrop(Item(5), 2));
        }

        /// <summary>
        /// Sockets live on the stack, not on a count, so splitting one off would leave the gems
        /// somewhere undefined. Dropping the whole stack is fine; splitting it is not.
        /// </summary>
        [Fact]
        public void PartialDropOfAnItemWithSockets_IsCannotSplit()
        {
            var item = Item(5);
            item.Slots = new[] { Item() };

            Assert.Equal(ItemActionReason.CannotSplit, ItemDropRules.CheckDrop(item, 2));
            Assert.Equal(ItemActionReason.None, ItemDropRules.CheckDrop(item, 5));
        }

        [Fact]
        public void ItemBoundAgainstDropping_IsBindRestricted()
        {
            Assert.Equal(ItemActionReason.BindRestricted, ItemDropRules.CheckDrop(Item(bind: BindMode.DontDrop), 1));
        }

        [Fact]
        public void RentedItemBoundAgainstDropping_IsRentalRestricted()
        {
            var item = Item();
            item.RentalInformation = new RentalInformation { BindingFlags = BindMode.DontDrop };

            Assert.Equal(ItemActionReason.RentalRestricted, ItemDropRules.CheckDrop(item, 1));
        }

        /// <summary>The count rules are checked before the binding ones, as the original did.</summary>
        [Fact]
        public void BadCountOnABoundItem_IsStillInvalidCount()
        {
            Assert.Equal(ItemActionReason.InvalidCount, ItemDropRules.CheckDrop(Item(1, BindMode.DontDrop), 5));
        }
    }
}
