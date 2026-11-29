using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using Server.MirObjects.Items;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The half of a rental before anybody confirms: asking, naming a fee and a period, showing the
    /// item, and the two locks. Each one mirrors a single value onto the other screen.
    /// </summary>
    [Collection("Envir")]
    public class ItemRentalSetupTests
    {
        private static UserItem Item(ulong id, ushort count = 1)
        {
            return new UserItem(new ItemInfo { Name = "Test", StackSize = 100, Type = ItemType.Potion })
            { UniqueID = id, Count = count };
        }

        private static (TestPlayer owner, TestPlayer renter) Renting()
        {
            var owner = Headless.Player(1, "Owner");
            var renter = Headless.Player(2, "Renter");

            owner.ItemRentalPartner = renter;
            renter.ItemRentalPartner = owner;

            Headless.Facing(owner, renter);

            return (owner, renter);
        }

        [Fact]
        public void RequestingTellsEachSideWhoTheOtherIs()
        {
            var renter = Headless.Player(1, "Renter");
            var owner = Headless.Player(2, "Owner");

            using var world = Headless.Arena(renter, owner);

            renter.ItemRentalRequest();

            var asked = Assert.Single(owner.Packets.OfType<S.ItemRentalRequest>());
            Assert.Equal("Renter", asked.Name);
            Assert.True(asked.Renting);

            var mine = Assert.Single(renter.Packets.OfType<S.ItemRentalRequest>());
            Assert.Equal("Owner", mine.Name);
            Assert.False(mine.Renting);

            Assert.Same(owner, renter.ItemRentalPartner);
            Assert.Same(renter, owner.ItemRentalPartner);
        }

        [Fact]
        public void SettingTheFeeTellsTheOtherSideWhatItIs()
        {
            var (owner, renter) = Renting();
            renter.Account.Gold = 1000;

            var result = renter.SetItemRentalFee(200);

            Assert.True(result.Success);
            Assert.Equal(200u, renter.ItemRentalFeeAmount);
            Assert.Equal(800u, renter.Account.Gold);

            Assert.Equal(200u, Assert.Single(owner.Packets.OfType<S.ItemRentalFee>()).Amount);

            // The gold echo is the adapter's to build from the request; the object model no longer sends it.
            Assert.Empty(renter.Packets.OfType<S.LoseGold>());
        }

        [Fact]
        public void AskingForAFeeWithoutGoldIsRefused()
        {
            var (owner, renter) = Renting();
            renter.Account.Gold = 10;

            var result = renter.SetItemRentalFee(200);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.NotEnoughGold, result.Reason);
            Assert.Equal(0u, renter.ItemRentalFeeAmount);
            Assert.Empty(owner.Packets);
        }

        [Fact]
        public void SettingThePeriodTellsTheOtherSideHowLong()
        {
            var (owner, renter) = Renting();

            owner.SetItemRentalPeriodLength(7);

            Assert.Equal(7u, owner.ItemRentalPeriodLength);
            Assert.Equal(7u, Assert.Single(renter.Packets.OfType<S.ItemRentalPeriod>()).Days);
        }

        [Fact]
        public void DepositingShowsTheOtherSideTheLoan()
        {
            var (owner, renter) = Renting();
            var item = Item(7);
            owner.Info.Inventory[0] = item;

            var result = owner.DepositRentalItem(0, 0);

            Assert.True(result.Success);
            Assert.Same(item, Assert.Single(renter.Packets.OfType<S.UpdateRentalItem>()).LoanItem);
            Assert.Empty(owner.Packets.OfType<S.DepositRentalItem>());
        }

        [Fact]
        public void DepositingSomethingThatCannotBeRentedIsRefusedAndSaysWhy()
        {
            var (owner, renter) = Renting();
            var item = Item(7);
            item.Info.Bind = BindMode.UnableToRent;
            owner.Info.Inventory[0] = item;

            var result = owner.DepositRentalItem(0, 0);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.BindRestricted, result.Reason);
            Assert.Same(item, owner.Info.Inventory[0]);
            Assert.Null(owner.ItemRentalDepositedItem);
            Assert.Single(owner.Chats);
            Assert.Empty(renter.Packets);
        }

        [Fact]
        public void TakingTheLoanBackIntoAnOccupiedSlotIsRefused()
        {
            var (owner, renter) = Renting();
            owner.ItemRentalDepositedItem = Item(7);
            owner.Info.Inventory[0] = Item(8);

            var result = owner.RetrieveRentalItem(0, 0);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.SlotOccupied, result.Reason);
            Assert.NotNull(owner.ItemRentalDepositedItem);
        }

        /// <summary>
        /// The fee is locked by the side that pays it, and that side is the one who tells the other
        /// that confirmation is now possible.
        /// </summary>
        [Fact]
        public void LockingTheFeeTellsTheOtherSide()
        {
            var (owner, renter) = Renting();
            renter.ItemRentalFeeAmount = 200;
            owner.ItemRentalItemLocked = true;

            var result = renter.ItemRentalLockFee();

            Assert.True(result.Success);

            Assert.True(Assert.Single(owner.Packets.OfType<S.ItemRentalPartnerLock>()).GoldLocked);
            Assert.Single(owner.Packets.OfType<S.CanConfirmItemRental>());
            Assert.Empty(renter.Packets.OfType<S.ItemRentalLock>());
        }

        /// <summary>The mirror of the fee lock, except that the confirmer is told on his own screen.</summary>
        [Fact]
        public void LockingTheItemTellsTheOtherSide()
        {
            var (owner, renter) = Renting();
            owner.ItemRentalDepositedItem = Item(7);
            renter.ItemRentalFeeLocked = true;

            var result = owner.ItemRentalLockItem();

            Assert.True(result.Success);

            Assert.True(Assert.Single(renter.Packets.OfType<S.ItemRentalPartnerLock>()).ItemLocked);
            Assert.Single(owner.Packets.OfType<S.CanConfirmItemRental>());
            Assert.Empty(renter.Packets.OfType<S.CanConfirmItemRental>());
            Assert.Empty(owner.Packets.OfType<S.ItemRentalLock>());
        }

        /// <summary>Nothing on the table means nothing to lock, and the other side is not told.</summary>
        [Fact]
        public void LockingNothingTellsOnlyTheOneWhoTried()
        {
            var (owner, renter) = Renting();

            var result = owner.ItemRentalLockItem();

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.NothingToLock, result.Reason);
            Assert.Empty(renter.Packets);
        }

        /// <summary>Without a partner there is not even a failure to echo, which is what Silent keeps.</summary>
        [Fact]
        public void LockingWithNobodyThereSaysNothingAtAll()
        {
            var owner = Headless.Player(1, "Owner");
            owner.ItemRentalDepositedItem = Item(7);

            var result = owner.ItemRentalLockItem();

            Assert.False(result.Success);
            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.NoRentalPartner, result.Reason);
            Assert.Empty(owner.Packets);
        }
    }
}
