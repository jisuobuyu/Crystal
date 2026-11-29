using Server.MirObjects.Items;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// Moving an item between the player's bag and the hero's bag. Both directions used to decide
    /// inside <c>PlayerObject</c>, each refusal a bare <c>Enqueue(packet); return;</c>. The rules are
    /// two grids and two slots in, one reason out.
    /// </summary>
    public class ItemHeroRulesTests
    {
        private static UserItem[] Bag(params UserItem[] items)
        {
            var slots = new UserItem[Math.Max(items.Length, 1) + 1];
            items.CopyTo(slots, 0);
            return slots;
        }

        private static UserItem Item(BindMode bind = BindMode.None, byte weight = 5)
        {
            return new UserItem(new ItemInfo { StackSize = 1, Type = ItemType.Weapon, Bind = bind, Weight = weight });
        }

        [Fact]
        public void TakeBack_HeroSlotOutsideTheBag_IsSlotOutOfRange()
        {
            var hero = Bag(Item());

            Assert.Equal(ItemActionReason.SlotOutOfRange,
                ItemHeroRules.CheckTakeBack(hero, hero.Length, Bag(), 0));
        }

        [Fact]
        public void TakeBack_TargetSlotOutsideThePlayerBag_IsSlotOutOfRange()
        {
            var bag = Bag();

            Assert.Equal(ItemActionReason.SlotOutOfRange,
                ItemHeroRules.CheckTakeBack(Bag(Item()), 0, bag, bag.Length));
        }

        [Fact]
        public void TakeBack_EmptyHeroSlot_IsItemNotFound()
        {
            Assert.Equal(ItemActionReason.ItemNotFound, ItemHeroRules.CheckTakeBack(Bag(), 0, Bag(), 0));
        }

        [Fact]
        public void TakeBack_TargetSlotAlreadyHeld_IsSlotOccupied()
        {
            Assert.Equal(ItemActionReason.SlotOccupied,
                ItemHeroRules.CheckTakeBack(Bag(Item()), 0, Bag(Item()), 0));
        }

        /// <summary>An item bound against going to a hero is fine coming back — it is already the player's.</summary>
        [Fact]
        public void TakeBack_ItemBoundAgainstHeroes_IsAllowed()
        {
            Assert.Equal(ItemActionReason.None,
                ItemHeroRules.CheckTakeBack(Bag(Item(BindMode.NoHero)), 0, Bag(), 0));
        }

        [Fact]
        public void Transfer_PlayerSlotOutsideTheBag_IsSlotOutOfRange()
        {
            var bag = Bag(Item());

            Assert.Equal(ItemActionReason.SlotOutOfRange,
                ItemHeroRules.CheckTransfer(bag, bag.Length, Bag(), 0, 0, 100));
        }

        [Fact]
        public void Transfer_EmptyPlayerSlot_IsItemNotFound()
        {
            Assert.Equal(ItemActionReason.ItemNotFound, ItemHeroRules.CheckTransfer(Bag(), 0, Bag(), 0, 0, 100));
        }

        [Fact]
        public void Transfer_ItemBoundAgainstHeroes_IsBindRestricted()
        {
            Assert.Equal(ItemActionReason.BindRestricted,
                ItemHeroRules.CheckTransfer(Bag(Item(BindMode.NoHero)), 0, Bag(), 0, 0, 100));
        }

        /// <summary>A rented item carries binding flags too, and any of them keeps it with the player.</summary>
        [Fact]
        public void Transfer_RentedItem_IsRentalRestricted()
        {
            var item = Item();
            item.RentalInformation = new RentalInformation { BindingFlags = BindMode.DontStore };

            Assert.Equal(ItemActionReason.RentalRestricted,
                ItemHeroRules.CheckTransfer(Bag(item), 0, Bag(), 0, 0, 100));
        }

        [Fact]
        public void Transfer_ItemThatWouldOverloadTheHero_IsTooHeavy()
        {
            Assert.Equal(ItemActionReason.TooHeavy,
                ItemHeroRules.CheckTransfer(Bag(Item(weight: 60)), 0, Bag(), 0, carriedWeight: 50, weightLimit: 100));
        }

        [Fact]
        public void Transfer_ItemThatFits_IsAllowed()
        {
            Assert.Equal(ItemActionReason.None,
                ItemHeroRules.CheckTransfer(Bag(Item(weight: 50)), 0, Bag(), 0, carriedWeight: 50, weightLimit: 100));
        }

        [Fact]
        public void Transfer_TargetSlotAlreadyHeld_IsSlotOccupied()
        {
            Assert.Equal(ItemActionReason.SlotOccupied,
                ItemHeroRules.CheckTransfer(Bag(Item()), 0, Bag(Item()), 0, 0, 100));
        }
    }
}
