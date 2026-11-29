using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The two ends of an item rental: cancelling puts the loan back and the fee back, confirming
    /// hands the loan to the renter and the fee to the owner. Both talk to two clients, and the
    /// packets they send are the last trade-shaped flow still built inside the object model.
    /// </summary>
    [Collection("Envir")]
    public class ItemRentalTests
    {
        private static UserItem Item(ulong id, ushort count = 1)
        {
            return new UserItem(new ItemInfo { Name = "Test", StackSize = 100, Type = ItemType.Potion })
            { UniqueID = id, Count = count };
        }

        /// <summary>The player putting the item up, and the one taking it for a while.</summary>
        private static (TestPlayer owner, TestPlayer renter) Renting()
        {
            var owner = Headless.Player(1, "Owner");
            var renter = Headless.Player(2, "Renter");

            owner.ItemRentalPartner = renter;
            renter.ItemRentalPartner = owner;

            Headless.Facing(owner, renter);

            return (owner, renter);
        }

        private static void Fill(TestPlayer player)
        {
            for (int i = 0; i < player.Info.Inventory.Length; i++)
                player.Info.Inventory[i] = Item((ulong)i + 100);
        }

        [Fact]
        public void CancellingPutsTheLoanAndTheFeeBack()
        {
            var (owner, renter) = Renting();
            var item = Item(7);

            owner.ItemRentalDepositedItem = item;

            // What SetItemRentalFee would have left behind: the fee taken from the bag.
            renter.ItemRentalFeeAmount = 200;
            renter.Account.Gold = 800;

            owner.CancelItemRental();

            Assert.Null(owner.ItemRentalDepositedItem);
            Assert.Contains(item, owner.Info.Inventory);
            Assert.Equal(1000u, renter.Account.Gold);

            Assert.Single(owner.Packets.OfType<S.RetrieveRentalItem>());
            Assert.Single(owner.Packets.OfType<S.CancelItemRental>());
            Assert.Single(renter.Packets.OfType<S.CancelItemRental>());

            Assert.Null(owner.ItemRentalPartner);
            Assert.Null(renter.ItemRentalPartner);
        }

        [Fact]
        public void CancellingWithNobodyToCancelToDoesNothing()
        {
            var owner = Headless.Player(1, "Owner");
            owner.ItemRentalDepositedItem = Item(7);

            owner.CancelItemRental();

            Assert.Empty(owner.Packets);
        }

        [Fact]
        public void ConfirmingHandsTheLoanToTheRenterAndTheFeeToTheOwner()
        {
            var (owner, renter) = Renting();
            var item = Item(7);

            owner.ItemRentalDepositedItem = item;
            owner.ItemRentalItemLocked = true;
            owner.ItemRentalPeriodLength = 7;
            renter.ItemRentalFeeLocked = true;
            renter.ItemRentalFeeAmount = 200;

            owner.ConfirmItemRental();

            Assert.Contains(item, renter.Info.Inventory);
            Assert.True(renter.Info.HasRentedItem);
            Assert.NotNull(item.RentalInformation);
            Assert.Equal("Owner", item.RentalInformation.OwnerName);
            Assert.Single(owner.Info.RentedItems);

            Assert.Equal(1200u, owner.Account.Gold);
            Assert.Equal(0u, renter.ItemRentalFeeAmount);

            Assert.Single(owner.Packets.OfType<S.ConfirmItemRental>());
            Assert.Single(renter.Packets.OfType<S.ConfirmItemRental>());

            Assert.False(owner.ItemRentalItemLocked);
            Assert.False(renter.ItemRentalFeeLocked);
            Assert.Null(owner.ItemRentalPartner);
            Assert.Null(renter.ItemRentalPartner);
        }

        /// <summary>
        /// The renter has nowhere to put the loan, so the trade is called off for both — with the
        /// locks released, or neither side could start again.
        /// </summary>
        [Fact]
        public void ConfirmingIntoAFullBagCallsItOffForBothSides()
        {
            var (owner, renter) = Renting();

            owner.ItemRentalDepositedItem = Item(7);
            owner.ItemRentalItemLocked = true;
            owner.ItemRentalPeriodLength = 7;
            renter.ItemRentalFeeLocked = true;
            renter.ItemRentalFeeAmount = 200;
            Fill(renter);

            owner.ConfirmItemRental();

            Assert.Single(owner.Packets.OfType<S.CancelItemRental>());
            Assert.Single(renter.Packets.OfType<S.CancelItemRental>());
            Assert.Single(owner.Chats);
            Assert.Single(renter.Chats);

            Assert.False(owner.ItemRentalItemLocked);
            Assert.False(renter.ItemRentalFeeLocked);
            Assert.NotNull(owner.ItemRentalDepositedItem);
        }

        [Fact]
        public void ConfirmingWithoutADepositSaysNothing()
        {
            var (owner, renter) = Renting();
            owner.ItemRentalItemLocked = true;
            renter.ItemRentalFeeLocked = true;
            renter.ItemRentalFeeAmount = 200;
            owner.ItemRentalPeriodLength = 7;

            owner.ConfirmItemRental();

            Assert.Empty(owner.Packets);
            Assert.Empty(renter.Packets);
            Assert.Empty(owner.Chats);
            Assert.Empty(renter.Chats);
        }

        /// <summary>
        /// Same last resort as a cancelled trade: no room in the bag, so the loan is mailed and taken
        /// off the screen rather than put back.
        /// </summary>
        [Fact]
        public void CancellingIntoAFullBagMailsTheLoan()
        {
            var (owner, renter) = Renting();
            var item = Item(7);

            owner.ItemRentalDepositedItem = item;
            Fill(owner);

            // The mail is addressed by character index, so the character has to exist.
            using var known = Headless.Known(owner.Info);

            owner.CancelItemRental();

            Assert.Null(owner.ItemRentalDepositedItem);
            Assert.DoesNotContain(item, owner.Info.Inventory);

            Assert.Equal(item.UniqueID, Assert.Single(owner.Packets.OfType<S.DeleteItem>()).UniqueID);
            Assert.Empty(owner.Packets.OfType<S.RetrieveRentalItem>());

            Assert.Same(item, Assert.Single(Assert.Single(owner.Info.Mail).Items));
            Assert.Single(renter.Packets.OfType<S.CancelItemRental>());
        }
    }
}
