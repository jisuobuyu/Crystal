using Server.MirObjects.Items;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// These rules were previously buried inside PlayerObject.MergeItem / SplitItem, reachable
    /// only by standing up a connection and a world. They are plain data in, reason out.
    /// </summary>
    public class ItemRulesTests
    {
        private static ItemInfo Info(ushort stackSize = 2, ItemType type = ItemType.Weapon, BindMode bind = BindMode.None)
        {
            return new ItemInfo { StackSize = stackSize, Type = type, Bind = bind };
        }

        private static UserItem Item(ItemInfo info, ushort count = 1)
        {
            return new UserItem(info) { Count = count };
        }

        [Fact]
        public void Merge_MissingItem_IsItemNotFound()
        {
            var info = Info();

            Assert.Equal(ItemActionReason.ItemNotFound, ItemMergeRules.Check(null, Item(info), MirGridType.Inventory, MirGridType.Inventory));
            Assert.Equal(ItemActionReason.ItemNotFound, ItemMergeRules.Check(Item(info), null, MirGridType.Inventory, MirGridType.Inventory));
        }

        [Fact]
        public void Merge_DifferentInfo_IsNotSameItem()
        {
            var from = Item(Info());
            var to = Item(Info());

            Assert.Equal(ItemActionReason.NotSameItem,
                ItemMergeRules.Check(from, to, MirGridType.Inventory, MirGridType.Inventory));
        }

        [Fact]
        public void Merge_FullTargetStack_IsStackFull()
        {
            var info = Info(stackSize: 2);
            var from = Item(info, 1);
            var to = Item(info, 2);

            Assert.Equal(ItemActionReason.StackFull,
                ItemMergeRules.Check(from, to, MirGridType.Inventory, MirGridType.Inventory));
        }

        [Fact]
        public void Merge_ZeroCount_IsInvalidCount()
        {
            var info = Info(stackSize: 5);
            var from = Item(info, 0);
            var to = Item(info, 1);

            Assert.Equal(ItemActionReason.InvalidCount,
                ItemMergeRules.Check(from, to, MirGridType.Inventory, MirGridType.Inventory));
        }

        [Fact]
        public void Merge_AmmuletIntoEquipmentGrid_IsAmuletOnly()
        {
            var info = Info(type: ItemType.Weapon);
            var from = Item(info);
            var to = Item(info);

            Assert.Equal(ItemActionReason.AmuletOnly,
                ItemMergeRules.Check(from, to, MirGridType.Equipment, MirGridType.Inventory));
        }

        [Fact]
        public void Merge_NonBaitIntoFishingGrid_IsBaitOnly()
        {
            var info = Info(type: ItemType.Weapon);
            var from = Item(info);
            var to = Item(info);

            Assert.Equal(ItemActionReason.BaitOnly,
                ItemMergeRules.Check(from, to, MirGridType.Fishing, MirGridType.Inventory));
        }

        [Fact]
        public void Merge_DifferingState_IsNotCompatible()
        {
            var info = Info();
            var from = Item(info);
            var to = Item(info);
            from.Cursed = true;

            Assert.Equal(ItemActionReason.NotCompatible,
                ItemMergeRules.Check(from, to, MirGridType.Inventory, MirGridType.Inventory));
        }

        [Fact]
        public void Merge_DontStoreIntoStorage_IsBindRestricted()
        {
            var info = Info(bind: BindMode.DontStore);
            var from = Item(info);
            var to = Item(info);

            Assert.Equal(ItemActionReason.BindRestricted,
                ItemMergeRules.Check(from, to, MirGridType.Inventory, MirGridType.Storage));
        }

        [Fact]
        public void Merge_NoHeroIntoHeroInventory_IsBindRestricted()
        {
            var info = Info(bind: BindMode.NoHero);
            var from = Item(info);
            var to = Item(info);

            Assert.Equal(ItemActionReason.BindRestricted,
                ItemMergeRules.Check(from, to, MirGridType.Inventory, MirGridType.HeroInventory));
        }

        [Fact]
        public void Merge_TwoCompatibleItems_HasNoReason()
        {
            var info = Info(stackSize: 2);
            var from = Item(info, 1);
            var to = Item(info, 1);

            Assert.Equal(ItemActionReason.None,
                ItemMergeRules.Check(from, to, MirGridType.Inventory, MirGridType.Inventory));
        }

        [Fact]
        public void Split_MissingItem_IsItemNotFound()
        {
            Assert.Equal(ItemActionReason.ItemNotFound, ItemSplitRules.Check(null, 1, 1));
        }

        [Fact]
        public void Split_CountOutsideRange_IsInvalidCount()
        {
            var info = Info();
            var item = Item(info, 5);

            Assert.Equal(ItemActionReason.InvalidCount, ItemSplitRules.Check(item, 0, 1));
            Assert.Equal(ItemActionReason.InvalidCount, ItemSplitRules.Check(item, 5, 1));
            Assert.Equal(ItemActionReason.InvalidCount, ItemSplitRules.Check(item, 6, 1));
        }

        [Fact]
        public void Split_NoFreeSpace_IsNoBagSpace()
        {
            var info = Info();
            var item = Item(info, 5);

            Assert.Equal(ItemActionReason.NoBagSpace, ItemSplitRules.Check(item, 2, 0));
        }

        [Fact]
        public void Split_RentedItem_IsRentalRestricted()
        {
            var info = Info();
            var item = Item(info, 5);
            item.RentalInformation = new RentalInformation();

            Assert.Equal(ItemActionReason.RentalRestricted, ItemSplitRules.Check(item, 2, 1));
        }

        [Fact]
        public void Split_ItemWithSlots_IsCannotSplit()
        {
            var info = Info();
            var item = Item(info, 5);
            item.Slots = new[] { Item(Info()) };

            Assert.Equal(ItemActionReason.CannotSplit, ItemSplitRules.Check(item, 2, 1));
        }

        [Fact]
        public void Split_ValidRequest_HasNoReason()
        {
            var info = Info();
            var item = Item(info, 5);

            Assert.Equal(ItemActionReason.None, ItemSplitRules.Check(item, 2, 1));
        }
    }
}
