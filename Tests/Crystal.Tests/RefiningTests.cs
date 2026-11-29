using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using Server.MirObjects.Items;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The refining grid: an item is put on the table at the refiner and taken back off it. Every
    /// answer is a success flag on the request's own echo, which the adapter builds from the outcome.
    /// </summary>
    [Collection("Envir")]
    public class RefiningTests
    {
        private static UserItem Ore(ulong id = 7)
        {
            return new UserItem(new ItemInfo { Name = "Ore", Type = ItemType.Ore, StackSize = 1, Weight = 1 })
            { UniqueID = id };
        }

        private static TestPlayer AtRefiner(out UserItem ore)
        {
            var player = Headless.Player(1, "Refiner");

            Headless.AtNPC(player, NPCScript.RefineKey);

            ore = Ore();
            player.Info.Inventory[0] = ore;

            return player;
        }

        /// <summary>The connection's handlers, minus the socket.</summary>
        private static OperationResult Deposit(TestPlayer player, int from, int to)
        {
            var result = player.DepositRefineItem(from, to);
            player.Enqueue(new S.DepositRefineItem { From = from, To = to, Success = result.Success });
            ItemEffectPresenter.Apply(player, result);

            return result;
        }

        private static OperationResult Retrieve(TestPlayer player, int from, int to)
        {
            var result = player.RetrieveRefineItem(from, to);
            player.Enqueue(new S.RetrieveRefineItem { From = from, To = to, Success = result.Success });
            ItemEffectPresenter.Apply(player, result);

            return result;
        }

        [Fact]
        public void DepositingAnItemPutsItOnTheRefiningTable()
        {
            var player = AtRefiner(out var ore);

            var result = Deposit(player, 0, 0);

            Assert.True(result.Success);
            Assert.Null(player.Info.Inventory[0]);
            Assert.Same(ore, player.Info.Refine[0]);
            Assert.True(Assert.Single(player.Packets.OfType<S.DepositRefineItem>()).Success);
        }

        [Fact]
        public void DepositingAwayFromTheRefinerIsRefused()
        {
            var player = Headless.Player(1, "Refiner");
            var ore = Ore();
            player.Info.Inventory[0] = ore;

            var result = Deposit(player, 0, 0);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.RefinerRequired, result.Reason);
            Assert.Same(ore, player.Info.Inventory[0]);
            Assert.False(Assert.Single(player.Packets.OfType<S.DepositRefineItem>()).Success);
        }

        [Fact]
        public void DepositingABorrowedItemIsRefused()
        {
            var player = AtRefiner(out var ore);
            ore.RentalInformation = new RentalInformation { OwnerName = "Lender", BindingFlags = BindMode.DontTrade };

            var result = Deposit(player, 0, 0);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.RentalRestricted, result.Reason);
            Assert.Same(ore, player.Info.Inventory[0]);
        }

        [Fact]
        public void DepositingOntoAnOccupiedSlotIsRefused()
        {
            var player = AtRefiner(out var ore);
            player.Info.Refine[0] = Ore(8);

            var result = Deposit(player, 0, 0);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.SlotOccupied, result.Reason);
            Assert.Same(ore, player.Info.Inventory[0]);
        }

        [Fact]
        public void RetrievingAnItemTakesItBackOffTheTable()
        {
            var player = AtRefiner(out var ore);
            player.Info.Inventory[0] = null;
            player.Info.Refine[0] = ore;

            var result = Retrieve(player, 0, 0);

            Assert.True(result.Success);
            Assert.Same(ore, player.Info.Inventory[0]);
            Assert.Null(player.Info.Refine[0]);
            Assert.True(Assert.Single(player.Packets.OfType<S.RetrieveRefineItem>()).Success);
        }

        [Fact]
        public void RetrievingIntoAnOccupiedSlotIsRefused()
        {
            var player = AtRefiner(out var ore);
            player.Info.Refine[0] = ore;

            var result = Retrieve(player, 0, 0);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.SlotOccupied, result.Reason);
            Assert.Same(ore, player.Info.Refine[0]);
        }

        [Fact]
        public void RetrievingFromAnEmptySlotIsRefused()
        {
            var player = AtRefiner(out _);
            player.Info.Inventory[0] = null;

            var result = Retrieve(player, 0, 0);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.ItemNotFound, result.Reason);
        }

        /// <summary>
        /// Cancelling puts everything on the table back in the bag. There is no request to echo, so
        /// the owner has to be told where each item landed or it vanishes from their screen.
        /// </summary>
        [Fact]
        public void CancellingReturnsTheItemAndSaysWhichSlotItWentTo()
        {
            var player = AtRefiner(out var ore);
            player.Info.Inventory[0] = null;
            player.Info.Refine[0] = ore;

            player.RefineCancel();

            Assert.Same(ore, player.Info.Inventory[0]);
            Assert.Null(player.Info.Refine[0]);

            var returned = Assert.Single(player.Packets.OfType<S.RetrieveRefineItem>());

            Assert.Equal(0, returned.From);
            Assert.Equal(0, returned.To);
            Assert.True(returned.Success);
        }
    }
}
