using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using Server.MirObjects.Items;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The refining grid: an item is put on the table at the refiner, checked, and taken back off.
    /// The deposit and retrieve answers are success flags on the request's own echo; the refine and
    /// the check say what happened through effects, because the fee and the stat gain are not in the
    /// request.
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

        private static UserItem Weapon(ulong id = 11, byte requiredAmount = 10)
        {
            return new UserItem(new ItemInfo { Name = "Sword", Type = ItemType.Weapon, RequiredAmount = requiredAmount, Weight = 1 })
            { UniqueID = id };
        }

        private static TestPlayer AtRefinerWithWeapon(out UserItem weapon)
        {
            var player = Headless.Player(1, "Refiner");

            Headless.AtNPC(player, NPCScript.RefineKey);

            // The fee is required level × 10 × the NPC's rate, so the default 125 costs 12500.
            player.Account.Gold = 20000;

            weapon = Weapon();
            player.Info.Inventory[0] = weapon;

            return player;
        }

        /// <summary>
        /// The connection's handler, minus the socket. It unlocks the bag cell before the operation,
        /// because that packet goes out before any of the operation's refusals.
        /// </summary>
        private static OperationResult Refine(TestPlayer player, ulong uniqueID)
        {
            player.Enqueue(new S.RepairItem { UniqueID = uniqueID });

            var result = player.RefineItem(uniqueID);
            ItemEffectPresenter.Apply(player, result);

            return result;
        }

        /// <summary>The NPC script's collect case, minus the script.</summary>
        private static OperationResult Collect(TestPlayer player)
        {
            var result = player.CollectRefine();
            ItemEffectPresenter.Apply(player, result);

            return result;
        }

        /// <summary>
        /// The fee leaves the purse and the item leaves the bag, in that order: the client draws the
        /// gold line first, then moves the item to the table.
        /// </summary>
        [Fact]
        public void RefiningAWeaponChargesTheFeeAndPutsItOnTheTable()
        {
            var player = AtRefinerWithWeapon(out var sword);

            var result = Refine(player, sword.UniqueID);

            Assert.True(result.Success);
            Assert.Same(sword, player.Info.CurrentRefine);
            Assert.Null(player.Info.Inventory[0]);
            Assert.Equal(7500u, player.Account.Gold);

            var lost = Assert.Single(player.Packets.OfType<S.LoseGold>());
            var started = Assert.Single(player.Packets.OfType<S.RefineItem>());

            Assert.Equal(12500u, lost.Gold);
            Assert.Equal(sword.UniqueID, started.UniqueID);

            Assert.True(player.Packets.IndexOf(lost) < player.Packets.IndexOf(started),
                "the fee is reported before the item leaves the bag");
        }

        /// <summary>
        /// With no wait configured the item comes straight back. The collect answer is folded into
        /// this operation's effects rather than being sent by the inner call, because the inner call
        /// has no connection to send on — dropping it would leave the client's refine dialog open.
        /// </summary>
        [Fact]
        public void RefiningWithNoWaitHandsTheItemBackAndClosesTheDialog()
        {
            var player = AtRefinerWithWeapon(out var sword);
            var wait = Settings.RefineTime;
            Settings.RefineTime = 0;

            try
            {
                var result = Refine(player, sword.UniqueID);

                Assert.True(result.Success);
                Assert.Null(player.Info.CurrentRefine);
                Assert.Equal(0, player.Info.CollectTime);
                Assert.Equal(7500u, player.Account.Gold);

                Assert.Equal(sword.UniqueID, Assert.Single(player.Info.Inventory, i => i != null).UniqueID);
                Assert.True(Assert.Single(player.Packets.OfType<S.NPCCollectRefine>()).Success);
            }
            finally
            {
                Settings.RefineTime = wait;
            }
        }

        [Fact]
        public void RefiningWithoutEnoughGoldIsRefusedBeforeAnythingMoves()
        {
            var player = AtRefinerWithWeapon(out var sword);
            player.Account.Gold = 100;

            var result = Refine(player, sword.UniqueID);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.NotEnoughGold, result.Reason);
            Assert.Same(sword, player.Info.Inventory[0]);
            Assert.Null(player.Info.CurrentRefine);
            Assert.Equal(100u, player.Account.Gold);

            Assert.Empty(player.Packets.OfType<S.LoseGold>());
            Assert.Empty(player.Packets.OfType<S.RefineItem>());
        }

        [Fact]
        public void RefiningSomethingAlreadyRefinedAsksForACheckFirst()
        {
            var player = AtRefinerWithWeapon(out var sword);
            sword.RefineAdded = 1;

            var result = Refine(player, sword.UniqueID);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.RefineBeforeCheck, result.Reason);
            Assert.Same(sword, player.Info.Inventory[0]);
            Assert.Empty(player.Packets.OfType<S.LoseGold>());
        }

        [Fact]
        public void RefiningSomethingThatIsNotAWeaponIsRefused()
        {
            var player = AtRefinerWithWeapon(out _);
            var armour = new UserItem(new ItemInfo { Name = "Armour", Type = ItemType.Armour, RequiredAmount = 10, Weight = 1 })
            { UniqueID = 12 };
            player.Info.Inventory[0] = armour;

            var result = Refine(player, armour.UniqueID);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.ItemCannotBeRefined, result.Reason);
            Assert.Same(armour, player.Info.Inventory[0]);
        }

        /// <summary>Nothing is said to the client at all, so no packet and no effect either.</summary>
        [Fact]
        public void RefiningWhileSomethingIsAlreadyOnTheTableIsNotAnswered()
        {
            var player = AtRefinerWithWeapon(out var sword);
            player.Info.CurrentRefine = Weapon(12);

            var result = Refine(player, sword.UniqueID);

            Assert.False(result.Success);
            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.AlreadyRefining, result.Reason);
            Assert.Same(sword, player.Info.Inventory[0]);
            Assert.Empty(player.Packets.OfType<S.LoseGold>());
        }

        [Fact]
        public void RefiningSomethingNotInTheBagIsNotAnswered()
        {
            var player = AtRefinerWithWeapon(out var sword);

            var result = Refine(player, sword.UniqueID + 1);

            Assert.False(result.Success);
            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.ItemNotFound, result.Reason);
        }

        /// <summary>
        /// A refused collect still closes the dialog, so the answer goes out with the refusal flag
        /// the object model used to send.
        /// </summary>
        [Fact]
        public void CollectingBeforeTheWorkIsDoneIsRefusedAndStillClosesTheDialog()
        {
            var player = AtRefinerWithWeapon(out var sword);
            player.Info.Inventory[0] = null;
            player.Info.CurrentRefine = sword;
            player.Info.CollectTime = Envir.Main.Time + (Settings.Minute * 5);

            var result = Collect(player);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.RefineNotReady, result.Reason);
            Assert.Same(sword, player.Info.CurrentRefine);

            Assert.False(Assert.Single(player.Packets.OfType<S.NPCCollectRefine>()).Success);
        }

        [Fact]
        public void CollectingWithNothingOnTheTableIsRefused()
        {
            var player = AtRefinerWithWeapon(out _);

            var result = Collect(player);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.NotRefining, result.Reason);
            Assert.False(Assert.Single(player.Packets.OfType<S.NPCCollectRefine>()).Success);
        }

        [Fact]
        public void CollectingReturnsTheItemToTheBag()
        {
            var player = AtRefinerWithWeapon(out var sword);
            player.Info.Inventory[0] = null;
            player.Info.CurrentRefine = sword;
            player.Info.CollectTime = 0;

            var result = Collect(player);

            Assert.True(result.Success);
            Assert.Null(player.Info.CurrentRefine);
            Assert.Equal(0, player.Info.CollectTime);
            Assert.Equal(sword.UniqueID, Assert.Single(player.Info.Inventory, i => i != null).UniqueID);
            Assert.True(Assert.Single(player.Packets.OfType<S.NPCCollectRefine>()).Success);
        }

        /// <summary>
        /// A job that can still succeed: the chance is high enough that the first roll cannot fail
        /// it, whatever the random source returns.
        /// </summary>
        private static TestPlayer AtChecker(out UserItem weapon, RefinedValue value)
        {
            var player = Headless.Player(1, "Refiner");

            Headless.AtNPC(player, NPCScript.RefineCheckKey);

            weapon = Weapon();
            weapon.RefinedValue = value;
            weapon.RefineAdded = 1;
            weapon.RefineSuccessChance = 99;

            player.Info.Inventory[0] = weapon;

            return player;
        }

        /// <summary>The connection's handler, minus the socket.</summary>
        private static OperationResult Check(TestPlayer player, ulong uniqueID)
        {
            var result = player.CheckRefine(uniqueID);
            ItemEffectPresenter.Apply(player, result);

            return result;
        }

        [Fact]
        public void CheckingARefinedWeaponAddsTheStat()
        {
            var player = AtChecker(out var sword, RefinedValue.DC);
            var crit = Settings.RefineCritChance;
            Settings.RefineCritChance = 0;

            try
            {
                var result = Check(player, sword.UniqueID);

                Assert.True(result.Success);
                Assert.Equal(1, sword.AddedStats[Stat.MaxDC]);
                Assert.Equal(0, sword.RefineAdded);
                Assert.Equal(RefinedValue.None, sword.RefinedValue);
                Assert.Equal(0, sword.RefineSuccessChance);
                Assert.Same(sword, player.Info.Inventory[0]);

                Assert.Same(sword, Assert.Single(player.Packets.OfType<S.ItemUpgraded>()).Item);
                Assert.Empty(player.Packets.OfType<S.RefineItem>());
            }
            finally
            {
                Settings.RefineCritChance = crit;
            }
        }

        /// <summary>
        /// A lucky check doubles the gain. The crit roll is the only randomness left, and 100 makes
        /// it unconditional.
        /// </summary>
        [Fact]
        public void ALuckyCheckDoublesTheGain()
        {
            var player = AtChecker(out var sword, RefinedValue.MC);
            var crit = Settings.RefineCritChance;
            Settings.RefineCritChance = 100;

            try
            {
                Check(player, sword.UniqueID);

                Assert.Equal(2, sword.AddedStats[Stat.MaxMC]);
                Assert.Equal(0, sword.RefineAdded);
            }
            finally
            {
                Settings.RefineCritChance = crit;
            }
        }

        /// <summary>
        /// The check came back with nothing, so the weapon is destroyed: the client has to be told to
        /// take it out of the bag, which is the same packet the table start uses.
        /// </summary>
        [Fact]
        public void CheckingAFailedRefineSmashesTheItem()
        {
            var player = AtChecker(out var sword, RefinedValue.None);

            var result = Check(player, sword.UniqueID);

            Assert.True(result.Success);
            Assert.Null(player.Info.Inventory[0]);
            Assert.Equal(0, sword.RefineSuccessChance);

            Assert.Equal(sword.UniqueID, Assert.Single(player.Packets.OfType<S.RefineItem>()).UniqueID);
            Assert.Empty(player.Packets.OfType<S.ItemUpgraded>());
        }

        [Fact]
        public void CheckingSomethingThatWasNotRefinedIsRefused()
        {
            var player = AtChecker(out var sword, RefinedValue.DC);
            sword.RefineAdded = 0;

            var result = Check(player, sword.UniqueID);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.NothingToCheck, result.Reason);
            Assert.Same(sword, player.Info.Inventory[0]);
            Assert.Empty(player.Packets.OfType<S.ItemUpgraded>());
            Assert.Empty(player.Packets.OfType<S.RefineItem>());
        }

        /// <summary>Nothing is said to the client at all, so no packet and no effect either.</summary>
        [Fact]
        public void CheckingAwayFromTheRefinerIsNotAnswered()
        {
            var player = AtRefinerWithWeapon(out var sword);

            var result = Check(player, sword.UniqueID);

            Assert.False(result.Success);
            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.RefineCheckNotAtNpc, result.Reason);
        }
    }
}
