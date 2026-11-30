using System.Drawing;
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
    /// Selling to a shop. The answer is a flag on the request's own echo, which the client also uses
    /// to free the bag cell it locked; the gold that comes with a sale is the purse's own packet.
    /// </summary>
    [Collection("Envir")]
    public class NPCTradeTests
    {
        /// <summary>
        /// A script at the index the player points at. Without one <c>NPCScript.Get</c> finds nothing
        /// and the vendor's type filter is never reached, so the sell never gets as far as an answer.
        /// </summary>
        private static IDisposable Shop()
        {
            var script = Headless.Script();
            script.Types = new List<ItemType>();

            Envir.Main.Scripts[0] = script;

            return new Registration(() => Envir.Main.Scripts.Remove(0));
        }

        private sealed class Registration : IDisposable
        {
            private readonly Action _undo;

            public Registration(Action undo)
            {
                _undo = undo;
            }

            public void Dispose()
            {
                _undo();
            }
        }

        private static UserItem Sword(ulong id = 21, uint price = 100, byte stackSize = 1)
        {
            return new UserItem(new ItemInfo { Name = "Sword", Type = ItemType.Weapon, Price = price, Weight = 1, StackSize = stackSize })
            { UniqueID = id };
        }

        private static TestPlayer AtShop(out UserItem item)
        {
            var player = Headless.Player(1, "Trader");

            Headless.AtNPC(player, NPCScript.BuySellKey);

            item = Sword();
            player.Info.Inventory[0] = item;

            return player;
        }

        /// <summary>The connection's handler, minus the socket.</summary>
        private static OperationResult Sell(TestPlayer player, ulong uniqueID, ushort count)
        {
            var result = player.SellItem(uniqueID, count);

            if (!result.Silent)
                player.Enqueue(new S.SellItem { UniqueID = uniqueID, Count = count, Success = result.Success });

            return result;
        }

        [Fact]
        public void SellingAnItemEchoesSuccessAndPaysHalfThePrice()
        {
            using (Shop())
            {
                var player = AtShop(out var sword);
                var gain = (uint)(sword.Price() / 2);

                var result = Sell(player, sword.UniqueID, 1);

                Assert.True(result.Success);
                Assert.Null(player.Info.Inventory[0]);
                Assert.Equal(1000u + gain, player.Account.Gold);

                var echo = Assert.Single(player.Packets.OfType<S.SellItem>());

                Assert.True(echo.Success);
                Assert.Equal(sword.UniqueID, echo.UniqueID);
                Assert.Equal(1, echo.Count);
            }
        }

        /// <summary>
        /// Part of a stack: the remainder keeps the bag cell, and the echo counts the part that left —
        /// which is what the client subtracts.
        /// </summary>
        [Fact]
        public void SellingPartOfAStackKeepsTheRest()
        {
            using (Shop())
            {
                var player = Headless.Player(1, "Trader");
                Headless.AtNPC(player, NPCScript.BuySellKey);

                var potion = Sword(price: 100, stackSize: 5);
                potion.Count = 5;
                player.Info.Inventory[0] = potion;

                var result = Sell(player, potion.UniqueID, 2);

                Assert.True(result.Success);
                Assert.Equal(3, player.Info.Inventory[0].Count);

                var echo = Assert.Single(player.Packets.OfType<S.SellItem>());
                Assert.Equal(2, echo.Count);
            }
        }

        [Fact]
        public void SellingSomethingThatIsNotInTheBagIsRefused()
        {
            using (Shop())
            {
                var player = AtShop(out var sword);

                var result = Sell(player, sword.UniqueID + 1, 1);

                Assert.False(result.Success);
                Assert.Equal(ItemActionReason.ItemNotFound, result.Reason);
                Assert.Same(sword, player.Info.Inventory[0]);
                Assert.False(Assert.Single(player.Packets.OfType<S.SellItem>()).Success);
            }
        }

        [Fact]
        public void SellingSomethingBoundToTheCharacterIsRefused()
        {
            using (Shop())
            {
                var player = AtShop(out var sword);
                sword.Info.Bind = BindMode.DontSell;

                var result = Sell(player, sword.UniqueID, 1);

                Assert.False(result.Success);
                Assert.Equal(ItemActionReason.BindRestricted, result.Reason);
                Assert.Same(sword, player.Info.Inventory[0]);
                Assert.False(Assert.Single(player.Packets.OfType<S.SellItem>()).Success);
            }
        }

        [Fact]
        public void SellingAwayFromTheShopIsNotAnswered()
        {
            using (Shop())
            {
                var player = AtShop(out var sword);
                player.CurrentLocation = new Point(100, 100);

                var result = Sell(player, sword.UniqueID, 1);

                Assert.False(result.Success);
                Assert.True(result.Silent);
                Assert.Equal(ItemActionReason.OutOfRange, result.Reason);
                Assert.Empty(player.Packets.OfType<S.SellItem>());
            }
        }

        [Fact]
        public void SellingAtAnotherPagesShopIsRefused()
        {
            using (Shop())
            {
                var player = AtShop(out var sword);
                player.NPCPage = new NPCPage(NPCScript.RepairKey);

                var result = Sell(player, sword.UniqueID, 1);

                Assert.False(result.Success);
                Assert.Equal(ItemActionReason.NotAtNpc, result.Reason);
                Assert.Same(sword, player.Info.Inventory[0]);
                Assert.False(Assert.Single(player.Packets.OfType<S.SellItem>()).Success);
            }
        }

        private static UserItem DamagedSword(ulong id = 31)
        {
            var info = new ItemInfo { Name = "Sword", Type = ItemType.Weapon, Price = 100, Weight = 1, Durability = 10000 };

            var item = new UserItem(info) { UniqueID = id };
            item.MaxDura = 10000;
            item.CurrentDura = 0;

            return item;
        }

        private static TestPlayer AtRepairer(out UserItem item)
        {
            var player = Headless.Player(1, "Trader");

            Headless.AtNPC(player, NPCScript.RepairKey);
            player.Account.Gold = 100000;

            item = DamagedSword();
            player.Info.Inventory[0] = item;

            return player;
        }

        /// <summary>The connection's handlers, minus the socket: the receipt first, then the effects.</summary>
        private static OperationResult Repair(TestPlayer player, ulong uniqueID, bool special = false)
        {
            player.Enqueue(new S.RepairItem { UniqueID = uniqueID });

            var result = player.RepairItem(uniqueID, special);
            ItemEffectPresenter.Apply(player, result);

            return result;
        }

        [Fact]
        public void RepairingAnItemRestoresItsDurabilityAndChargesTheFee()
        {
            using (Shop())
            {
                var player = AtRepairer(out var sword);

                var result = Repair(player, sword.UniqueID);

                Assert.True(result.Success);
                Assert.Equal(sword.MaxDura, sword.CurrentDura);

                var lost = Assert.Single(player.Packets.OfType<S.LoseGold>());
                Assert.True(lost.Gold > 0, "a damaged item costs something to repair");
                Assert.Equal(100000u - lost.Gold, player.Account.Gold);

                var restored = Assert.Single(player.Packets.OfType<S.ItemRepaired>());
                Assert.Equal(sword.UniqueID, restored.UniqueID);
                Assert.Equal(sword.CurrentDura, restored.CurrentDura);
            }
        }

        /// <summary>
        /// The receipt goes out even when nothing is repaired — that is what makes it a receipt. The
        /// client unlocks the cell on it either way.
        /// </summary>
        [Fact]
        public void RepairingSomethingThatCannotBeRepairedIsStillAcknowledged()
        {
            using (Shop())
            {
                var player = AtRepairer(out var sword);
                sword.Info.Bind = BindMode.DontRepair;

                var result = Repair(player, sword.UniqueID);

                Assert.False(result.Success);
                Assert.Equal(ItemActionReason.RepairRestricted, result.Reason);
                Assert.Empty(player.Packets.OfType<S.ItemRepaired>());
                Assert.Single(player.Packets.OfType<S.RepairItem>());
            }
        }

        [Fact]
        public void RepairingSomethingThatIsNotInTheBagIsNotAnswered()
        {
            using (Shop())
            {
                var player = AtRepairer(out var sword);

                var result = Repair(player, sword.UniqueID + 1);

                Assert.False(result.Success);
                Assert.True(result.Silent);
                Assert.Equal(ItemActionReason.ItemNotFound, result.Reason);
                Assert.Empty(player.Packets.OfType<S.ItemRepaired>());
            }
        }

        [Fact]
        public void RepairingWithoutEnoughGoldIsNotAnswered()
        {
            using (Shop())
            {
                var player = AtRepairer(out var sword);
                player.Account.Gold = 0;

                var result = Repair(player, sword.UniqueID);

                Assert.False(result.Success);
                Assert.True(result.Silent);
                Assert.Equal(ItemActionReason.NotEnoughGold, result.Reason);
                Assert.Equal(0, sword.CurrentDura);
                Assert.Empty(player.Packets.OfType<S.LoseGold>());
            }
        }
    }
}
