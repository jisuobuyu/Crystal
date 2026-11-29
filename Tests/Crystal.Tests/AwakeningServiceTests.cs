using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using Server.MirObjects.Items;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The three awakening services that take an item and give something back: downgrade removes a
    /// level, disassemble breaks the item into materials, reset rebuilds it without its added stats.
    /// None of them answers with a failure code — every refusal is a chat line, or nothing at all.
    /// </summary>
    [Collection("Envir")]
    public class AwakeningServiceTests
    {
        static AwakeningServiceTests()
        {
            if (Awake.AwakeMaterials.Count > 0) return;

            var one = new List<byte> { 1, 1, 1, 1, 1 };

            for (int i = 0; i < (int)AwakeType.HPMP; i++)
                Awake.AwakeMaterials.Add(new[] { new List<byte>(one), new List<byte>(one) });
        }

        private static UserItem Sword(ulong id = 7)
        {
            return new UserItem(new ItemInfo
            {
                Name = "Sword",
                Type = ItemType.Weapon,
                Grade = ItemGrade.Common,
                CanAwakening = true,
                StackSize = 1,
                Weight = 1
            })
            { UniqueID = id };
        }

        private static TestPlayer At(string key, out UserItem sword)
        {
            var player = Headless.Player(1, "Owner");

            Headless.AtNPC(player, key);
            player.Account.Gold = 10_000;

            sword = Sword();
            player.Info.Inventory[0] = sword;

            return player;
        }

        [Fact]
        public void DowngradingAwayFromTheNpcSaysNothing()
        {
            var player = Headless.Player(1, "Owner");
            player.Account.Gold = 10_000;

            player.DowngradeAwakening(7);

            Assert.Empty(player.Packets);
        }

        /// <summary>An item with no awakening level still pays: the service ran and found nothing to take.</summary>
        [Fact]
        public void DowngradingAnItemWithNoLevelTakesTheGoldAndSaysItFailed()
        {
            var player = At(NPCScript.DowngradeKey, out var sword);

            var result = Downgrade(player, sword.UniqueID);

            Assert.True(result.Success);
            Assert.Equal(10_000u - sword.DowngradePrice(), player.Account.Gold);
            Assert.Equal(sword.DowngradePrice(), Assert.Single(player.Packets.OfType<S.LoseGold>()).Gold);
            Assert.Empty(player.Packets.OfType<S.RefreshItem>());
            Assert.Single(player.Chats);
        }

        [Fact]
        public void DowngradingWithoutTheGoldDoesNothing()
        {
            var player = At(NPCScript.DowngradeKey, out var sword);
            player.Account.Gold = 0;

            var result = Downgrade(player, sword.UniqueID);

            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.NotEnoughGold, result.Reason);
            Assert.Empty(player.Packets);
            Assert.Empty(player.Chats);
        }

        [Fact]
        public void DowngradingABorrowedItemIsRefusedByChatAlone()
        {
            var player = At(NPCScript.DowngradeKey, out var sword);
            sword.RentalInformation = new RentalInformation { OwnerName = "Lender" };

            var result = Downgrade(player, sword.UniqueID);

            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.RentalRestricted, result.Reason);
            Assert.Single(player.Chats);
            Assert.Empty(player.Packets);
        }

        [Fact]
        public void DisassemblingABoundItemIsRefusedByChatAlone()
        {
            var player = At(NPCScript.DisassembleKey, out var sword);
            sword.Info.Bind = BindMode.UnableToDisassemble;

            var result = Disassemble(player, sword.UniqueID);

            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.BindRestricted, result.Reason);
            Assert.Single(player.Chats);
            Assert.Empty(player.Packets);
        }

        [Fact]
        public void DisassemblingWithoutTheGoldDoesNothing()
        {
            var player = At(NPCScript.DisassembleKey, out var sword);
            player.Account.Gold = 0;

            var result = Disassemble(player, sword.UniqueID);

            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.NotEnoughGold, result.Reason);
            Assert.Empty(player.Packets);
        }

        [Fact]
        public void ResettingRebuildsTheItemAndTakesTheFee()
        {
            var player = At(NPCScript.ResetKey, out var sword);
            sword.AddedStats[Stat.MaxDC] = 5;

            // Read before the rebuild: the price counts the stats that are about to be dropped.
            var price = sword.ResetPrice();

            var result = Reset(player, sword.UniqueID);

            Assert.True(result.Success);

            var rebuilt = player.Info.Inventory[0];

            Assert.NotSame(sword, rebuilt);
            Assert.Equal(sword.UniqueID, rebuilt.UniqueID);
            Assert.Equal(0, rebuilt.AddedStats[Stat.MaxDC]);

            Assert.Equal(price, Assert.Single(player.Packets.OfType<S.LoseGold>()).Gold);
            Assert.Equal(10_000u - price, player.Account.Gold);
            Assert.Same(rebuilt, Assert.Single(player.Packets.OfType<S.RefreshItem>()).Item);
        }

        [Fact]
        public void ResettingABorrowedItemIsRefusedByChatAlone()
        {
            var player = At(NPCScript.ResetKey, out var sword);
            sword.RentalInformation = new RentalInformation { OwnerName = "Lender" };

            var result = Reset(player, sword.UniqueID);

            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.RentalRestricted, result.Reason);
            Assert.Same(sword, player.Info.Inventory[0]);
            Assert.Single(player.Chats);
            Assert.Empty(player.Packets);
        }

        /// <summary>The connection's handlers, minus the socket: the effects are all they send.</summary>
        private static OperationResult Downgrade(TestPlayer player, ulong uniqueID)
        {
            var result = player.DowngradeAwakening(uniqueID);

            ItemEffectPresenter.Apply(player, result);

            return result;
        }

        private static OperationResult Disassemble(TestPlayer player, ulong uniqueID)
        {
            var result = player.DisassembleItem(uniqueID);

            ItemEffectPresenter.Apply(player, result);

            return result;
        }

        private static OperationResult Reset(TestPlayer player, ulong uniqueID)
        {
            var result = player.ResetAddedItem(uniqueID);

            ItemEffectPresenter.Apply(player, result);

            return result;
        }
    }
}
