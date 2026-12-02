using System.Reflection;
using System.Runtime.CompilerServices;
using ClientPackets;
using Server;
using C = ClientPackets;
using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using Server.MirObjects.Items;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The adapter's request echoes: the reply carries the fields the request carried plus the
    /// outcome, and a refusal that is silent on the wire stays silent. ADR-0002 left the five rental
    /// echo lines untested because they live in the connection's private dispatch — what was tested
    /// was the outcome they are built from. This drives the dispatch itself, with a connection that has
    /// no socket and a player whose <c>Enqueue</c> records; the alternative, giving the adapter a shape
    /// that can be called without a socket, is the seam ADR-0002 and ADR-0008 deliberately kept here.
    /// The move echoes ADR-0008 describes — <c>MoveItem</c>, the storage pair and the trade pair — are
    /// the same one-line shape: the request's fields plus the success flag, answered whether or not the
    /// move was allowed, and they are covered here too.
    /// </summary>
    [Collection("Envir")]
    public class ConnectionEchoTests
    {
        private static readonly MethodInfo Dispatch =
            typeof(MirConnection).GetMethod("ProcessPacket", BindingFlags.Instance | BindingFlags.NonPublic);

        private static UserItem Item(ulong id)
        {
            return new UserItem(new ItemInfo { Name = "Test", StackSize = 100, Type = ItemType.Potion })
            { UniqueID = id, Count = 1 };
        }

        /// <summary>
        /// The connection's receive path without the socket: the stage says "in game", and the player
        /// records what the handler sends instead of a client drawing it.
        /// </summary>
        private static TestPlayer Connected(out MirConnection connection)
        {
            var player = Headless.Player(1, "Client");

            connection = (MirConnection)RuntimeHelpers.GetUninitializedObject(typeof(MirConnection));
            connection.Player = player;
            connection.Stage = GameStage.Game;

            return player;
        }

        /// <summary>A packet arriving on a socket, minus the socket.</summary>
        private static void Receive(MirConnection connection, Packet packet)
        {
            Assert.NotNull(Dispatch);
            Dispatch.Invoke(connection, new object[] { packet });
        }

        private static void Renting(TestPlayer owner)
        {
            var renter = Headless.Player(2, "Renter");

            owner.ItemRentalPartner = renter;
            renter.ItemRentalPartner = owner;

            Headless.Facing(owner, renter);
        }

        [Fact]
        public void ADepositEchoesTheSlotsAndWhetherItWorked()
        {
            var owner = Connected(out var connection);
            Renting(owner);

            var item = Item(7);
            owner.Info.Inventory[2] = item;

            Receive(connection, new C.DepositRentalItem { From = 2, To = 0 });

            var deposited = Assert.Single(owner.Packets.OfType<S.DepositRentalItem>());
            Assert.Equal(2, deposited.From);
            Assert.Equal(0, deposited.To);
            Assert.True(deposited.Success);
            Assert.Same(item, owner.ItemRentalDepositedItem);

            // The echo is unconditional: an empty slot is still answered, with the failure.
            Receive(connection, new C.DepositRentalItem { From = 3, To = 0 });

            var refused = owner.Packets.OfType<S.DepositRentalItem>().Last();
            Assert.Equal(3, refused.From);
            Assert.False(refused.Success);
        }

        [Fact]
        public void ARetrieveEchoesTheSlotTheItemWentBackTo()
        {
            var owner = Connected(out var connection);
            Renting(owner);

            var item = Item(7);
            owner.ItemRentalDepositedItem = item;

            Receive(connection, new C.RetrieveRentalItem { From = 0, To = 5 });

            var retrieved = Assert.Single(owner.Packets.OfType<S.RetrieveRentalItem>());
            Assert.Equal(0, retrieved.From);
            Assert.Equal(5, retrieved.To);
            Assert.True(retrieved.Success);
            Assert.Same(item, owner.Info.Inventory[5]);

            // Nothing is on loan now, and the refusal is still answered.
            Receive(connection, new C.RetrieveRentalItem { From = 0, To = 6 });

            var refused = owner.Packets.OfType<S.RetrieveRentalItem>().Last();
            Assert.Equal(6, refused.To);
            Assert.False(refused.Success);
        }

        [Fact]
        public void AFeeEchoCarriesTheGoldOnlyWhenTheGoldWasTaken()
        {
            var owner = Connected(out var connection);
            Renting(owner);

            owner.Account.Gold = 1_000;

            Receive(connection, new C.ItemRentalFee { Amount = 300 });

            var spent = Assert.Single(owner.Packets.OfType<S.LoseGold>());
            Assert.Equal(300u, spent.Gold);
            Assert.Equal(700u, owner.Account.Gold);

            // More than the purse holds is refused, and the refusal must not claim gold left.
            Receive(connection, new C.ItemRentalFee { Amount = 5_000 });

            Assert.Single(owner.Packets.OfType<S.LoseGold>());
            Assert.Equal(700u, owner.Account.Gold);
        }

        [Fact]
        public void AFeeLockEchoSaysTheGoldSideAndIsSilentWithoutAPartner()
        {
            var owner = Connected(out var connection);
            Renting(owner);

            owner.ItemRentalFeeAmount = 200;

            Receive(connection, new C.ItemRentalLockFee());

            var locked = Assert.Single(owner.Packets.OfType<S.ItemRentalLock>());
            Assert.True(locked.Success);
            Assert.True(locked.GoldLocked);
            Assert.False(locked.ItemLocked);

            // Nothing to lock is a refusal, and refusals were answered before and still are.
            owner.ItemRentalFeeAmount = 0;
            Receive(connection, new C.ItemRentalLockFee());

            var refused = owner.Packets.OfType<S.ItemRentalLock>().Last();
            Assert.False(refused.Success);
            Assert.False(refused.GoldLocked);

            // No partner is the one refusal that was always silent on the wire.
            var lone = Connected(out var loneConnection);

            Receive(loneConnection, new C.ItemRentalLockFee());

            Assert.Empty(lone.Packets.OfType<S.ItemRentalLock>());
        }

        [Fact]
        public void AnItemLockEchoSaysTheItemSide()
        {
            var owner = Connected(out var connection);
            Renting(owner);

            owner.ItemRentalDepositedItem = Item(7);

            Receive(connection, new C.ItemRentalLockItem());

            var locked = Assert.Single(owner.Packets.OfType<S.ItemRentalLock>());
            Assert.True(locked.Success);
            Assert.True(locked.ItemLocked);
            Assert.False(locked.GoldLocked);

            owner.ItemRentalDepositedItem = null;
            Receive(connection, new C.ItemRentalLockItem());

            var refused = owner.Packets.OfType<S.ItemRentalLock>().Last();
            Assert.False(refused.Success);
            Assert.False(refused.ItemLocked);
        }

        [Fact]
        public void AMoveEchoCarriesTheGridAndBothSlots()
        {
            var player = Connected(out var connection);
            var item = Item(7);

            player.Info.Inventory[0] = item;

            Receive(connection, new C.MoveItem { Grid = MirGridType.Inventory, From = 0, To = 1 });

            var moved = Assert.Single(player.Packets.OfType<S.MoveItem>());
            Assert.Equal(MirGridType.Inventory, moved.Grid);
            Assert.Equal(0, moved.From);
            Assert.Equal(1, moved.To);
            Assert.True(moved.Success);
            Assert.Same(item, player.Info.Inventory[1]);

            // An empty slot is refused, and the adapter answers the request either way.
            Receive(connection, new C.MoveItem { Grid = MirGridType.Inventory, From = 2, To = 3 });

            var refused = player.Packets.OfType<S.MoveItem>().Last();
            Assert.Equal(2, refused.From);
            Assert.False(refused.Success);
        }

        [Fact]
        public void AStoreEchoCarriesTheBagAndStorageSlots()
        {
            var player = Connected(out var connection);
            var item = Item(7);

            Headless.AtNPC(player, NPCScript.StorageKey);
            player.Info.Inventory[0] = item;

            Receive(connection, new C.StoreItem { From = 0, To = 5 });

            var stored = Assert.Single(player.Packets.OfType<S.StoreItem>());
            Assert.Equal(0, stored.From);
            Assert.Equal(5, stored.To);
            Assert.True(stored.Success);
            Assert.Same(item, player.Account.Storage[5]);

            Receive(connection, new C.StoreItem { From = 1, To = 6 });

            var refused = player.Packets.OfType<S.StoreItem>().Last();
            Assert.Equal(1, refused.From);
            Assert.False(refused.Success);
        }

        [Fact]
        public void ATakeBackEchoCarriesTheStorageAndBagSlots()
        {
            var player = Connected(out var connection);
            var item = Item(7);

            Headless.AtNPC(player, NPCScript.StorageKey);
            player.Account.Storage[4] = item;

            Receive(connection, new C.TakeBackItem { From = 4, To = 2 });

            var taken = Assert.Single(player.Packets.OfType<S.TakeBackItem>());
            Assert.Equal(4, taken.From);
            Assert.Equal(2, taken.To);
            Assert.True(taken.Success);
            Assert.Same(item, player.Info.Inventory[2]);

            Receive(connection, new C.TakeBackItem { From = 6, To = 3 });

            var refused = player.Packets.OfType<S.TakeBackItem>().Last();
            Assert.Equal(6, refused.From);
            Assert.False(refused.Success);
        }

        private static void Trading(TestPlayer player)
        {
            var other = Headless.Player(2, "Other");

            player.TradePartner = other;
            other.TradePartner = player;

            Headless.Facing(player, other);
        }

        [Fact]
        public void ADepositTradeEchoCarriesTheSlotsEvenWhenTheMoveIsRefused()
        {
            var holder = Connected(out var connection);
            Trading(holder);

            var item = Item(7);
            holder.Info.Inventory[0] = item;

            Receive(connection, new C.DepositTradeItem { From = 0, To = 0 });

            var deposited = Assert.Single(holder.Packets.OfType<S.DepositTradeItem>());
            Assert.Equal(0, deposited.From);
            Assert.Equal(0, deposited.To);
            Assert.True(deposited.Success);
            Assert.Same(item, holder.Info.Trade[0]);

            Receive(connection, new C.DepositTradeItem { From = 1, To = 1 });

            var refused = holder.Packets.OfType<S.DepositTradeItem>().Last();
            Assert.Equal(1, refused.From);
            Assert.False(refused.Success);
        }

        [Fact]
        public void ARetrieveTradeEchoCarriesTheSlotsEvenWhenTheMoveIsRefused()
        {
            var holder = Connected(out var connection);
            Trading(holder);

            var item = Item(7);
            holder.Info.Trade[0] = item;

            Receive(connection, new C.RetrieveTradeItem { From = 0, To = 3 });

            var retrieved = Assert.Single(holder.Packets.OfType<S.RetrieveTradeItem>());
            Assert.Equal(0, retrieved.From);
            Assert.Equal(3, retrieved.To);
            Assert.True(retrieved.Success);
            Assert.Same(item, holder.Info.Inventory[3]);

            Receive(connection, new C.RetrieveTradeItem { From = 1, To = 4 });

            var refused = holder.Packets.OfType<S.RetrieveTradeItem>().Last();
            Assert.Equal(1, refused.From);
            Assert.False(refused.Success);
        }
    }
}
