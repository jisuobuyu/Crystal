using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using Server.MirObjects.Items;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// Awakening: the NPC takes gold and materials, then the item either improves or breaks. The
    /// outcome is a number the client switches on — -4 no materials, -3 no gold, -2 max level,
    /// -1 cannot awaken, 0 broke, 1 improved — and the materials come out of the bag first.
    /// </summary>
    [Collection("Envir")]
    public class AwakeningTests
    {
        /// <summary>
        /// The material tables are loaded from the awakening ini at server start, which a headless
        /// case never does. One of each kind, one of each material, at every grade.
        /// </summary>
        static AwakeningTests()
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

        private static UserItem Material(ulong id, short shape, ushort count = 1)
        {
            return new UserItem(new ItemInfo
            {
                Name = "Material",
                Type = ItemType.Awakening,
                Grade = ItemGrade.Common,
                Shape = shape,
                StackSize = 100,
                Weight = 0
            })
            { UniqueID = id, Count = count };
        }

        private static TestPlayer AtAwakener(out UserItem sword)
        {
            var player = Headless.Player(1, "Awakener");

            Headless.AtNPC(player, NPCScript.AwakeningKey);
            player.Account.Gold = 10_000;

            sword = Sword();
            player.Info.Inventory[0] = sword;

            return player;
        }

        /// <summary>The connection's handler, minus the socket.</summary>
        private static OperationResult Awaken(TestPlayer player, ulong uniqueID, AwakeType type)
        {
            var result = player.Awakening(uniqueID, type);

            if (result.Silent) return result;

            ItemEffectPresenter.Apply(player, result);

            if (!result.Success)
                player.Enqueue(new S.Awakening { result = ItemEffectPresenter.AwakeningCode(result.Reason) });

            return result;
        }

        private static int ResultOf(TestPlayer player)
        {
            return Assert.Single(player.Packets.OfType<S.Awakening>()).result;
        }

        [Fact]
        public void AwakeningAwayFromTheNpcSaysNothing()
        {
            var player = Headless.Player(1, "Awakener");
            player.Account.Gold = 10_000;

            Awaken(player, 7, AwakeType.DC);

            Assert.Empty(player.Packets);
        }

        [Fact]
        public void AwakeningSomethingThatCannotBeAwakenedIsRefused()
        {
            var player = AtAwakener(out var sword);
            sword.Info.CanAwakening = false;

            Awaken(player, sword.UniqueID, AwakeType.DC);

            Assert.Equal(-1, ResultOf(player));
            Assert.Equal(10_000u, player.Account.Gold);
        }

        [Fact]
        public void AwakeningWithoutTheGoldIsRefused()
        {
            var player = AtAwakener(out var sword);
            player.Account.Gold = 0;

            Awaken(player, sword.UniqueID, AwakeType.DC);

            Assert.Equal(-3, ResultOf(player));
            Assert.Same(sword, player.Info.Inventory[0]);
        }

        [Fact]
        public void AwakeningWithoutTheMaterialsIsRefused()
        {
            var player = AtAwakener(out var sword);

            Awaken(player, sword.UniqueID, AwakeType.DC);

            Assert.Equal(-4, ResultOf(player));
            Assert.Equal(10_000u, player.Account.Gold);
            Assert.Same(sword, player.Info.Inventory[0]);
        }

        /// <summary>
        /// With the materials in the bag the attempt goes ahead: both stacks are taken, the gold is
        /// paid, and the single answer is either "broke" (0) or "improved" (1).
        /// </summary>
        [Fact]
        public void AwakeningTakesTheMaterialsAndTheGoldAndAnswersOnce()
        {
            var player = AtAwakener(out var sword);
            var first = Material(20, shape: 0);
            var second = Material(21, shape: 100);
            player.Info.Inventory[1] = first;
            player.Info.Inventory[2] = second;

            // The price is read before the attempt: a success raises the level, and the price with it.
            var price = sword.AwakeningPrice();

            var result = Awaken(player, sword.UniqueID, AwakeType.DC);

            Assert.True(result.Success);

            var answer = Assert.Single(player.Packets.OfType<S.Awakening>());

            Assert.InRange(answer.result, 0, 1);
            Assert.Equal(10_000u - price, player.Account.Gold);
            Assert.Null(player.Info.Inventory[1]);
            Assert.Null(player.Info.Inventory[2]);
            Assert.Equal(2, player.Packets.OfType<S.DeleteItem>().Count());

            // Broke means the item is gone; improved means it is still in the bag.
            if (answer.result == 0) Assert.Null(player.Info.Inventory[0]);
            else Assert.Same(sword, player.Info.Inventory[0]);
        }

        /// <summary>The codes are the client's contract, pinned one row at a time.</summary>
        [Theory]
        [InlineData(ItemActionReason.AwakeningCannotAwaken, -1)]
        [InlineData(ItemActionReason.AwakeningMaxLevel, -2)]
        [InlineData(ItemActionReason.AwakeningLowGold, -3)]
        [InlineData(ItemActionReason.AwakeningNoMaterials, -4)]
        public void TheAwakeningCodesAreTheOnesTheClientKnows(ItemActionReason reason, int code)
        {
            Assert.Equal(code, ItemEffectPresenter.AwakeningCode(reason));
        }
    }
}
