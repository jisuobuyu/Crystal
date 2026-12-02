using System.Reflection;
using System.Runtime.CompilerServices;
using ClientPackets;
using Server;
using C = ClientPackets;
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
    /// The adapter's request echoes: the reply carries the fields the request carried plus the
    /// outcome, and a refusal that is silent on the wire stays silent. ADR-0002 left the five rental
    /// echo lines untested because they live in the connection's private dispatch — what was tested
    /// was the outcome they are built from. This drives the dispatch itself, with a connection that has
    /// no socket and a player whose <c>Enqueue</c> records; the alternative, giving the adapter a shape
    /// that can be called without a socket, is the seam ADR-0002 and ADR-0008 deliberately kept here.
    /// The move echoes ADR-0008 describes — <c>MoveItem</c>, the storage pair and the trade pair — are
    /// the same one-line shape: the request's fields plus the success flag, answered whether or not the
    /// move was allowed, and they are covered here too. The item mutators ADR-0002 moved — merge, split,
    /// combine, equip and unequip — follow the last block. Unequip is also the one family whose refusal
    /// was sometimes silent, and that test pins both sides of it. The outgoing echoes come last: a drop,
    /// a sale, a consignment and a delete, each of which only repeats what the request said, and the
    /// player/hero bag and hero-panel echoes, where the same rule is checked for the hero's grids.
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

        private static UserItem Potion(ulong id, ushort count, ItemInfo info)
        {
            return new UserItem(info) { UniqueID = id, Count = count };
        }

        private static UserItem Weapon(ulong id)
        {
            return new UserItem(new ItemInfo { Name = "Sword", Type = ItemType.Weapon, Weight = 0 })
            { UniqueID = id, MaxDura = 1_000, CurrentDura = 500 };
        }

        [Fact]
        public void AMergeEchoCarriesBothItemsAndTheirGrids()
        {
            var player = Connected(out var connection);
            var info = new ItemInfo { Name = "Potion", Type = ItemType.Potion, StackSize = 100 };

            player.Info.Inventory[0] = Potion(1, 40, info);
            player.Info.Inventory[1] = Potion(2, 20, info);

            Receive(connection, new C.MergeItem
            {
                GridFrom = MirGridType.Inventory,
                GridTo = MirGridType.Inventory,
                IDFrom = 1,
                IDTo = 2
            });

            var merged = Assert.Single(player.Packets.OfType<S.MergeItem>());
            Assert.Equal(MirGridType.Inventory, merged.GridFrom);
            Assert.Equal(MirGridType.Inventory, merged.GridTo);
            Assert.Equal(1ul, merged.IDFrom);
            Assert.Equal(2ul, merged.IDTo);
            Assert.True(merged.Success);
            Assert.Equal((ushort)60, player.Info.Inventory[1].Count);

            // Merging an item with itself is refused, and the request is still answered.
            Receive(connection, new C.MergeItem
            {
                GridFrom = MirGridType.Inventory,
                GridTo = MirGridType.Inventory,
                IDFrom = 2,
                IDTo = 2
            });

            var refused = player.Packets.OfType<S.MergeItem>().Last();
            Assert.Equal(2ul, refused.IDTo);
            Assert.False(refused.Success);
        }

        [Fact]
        public void ASplitEchoCarriesTheItemTheGridAndTheCount()
        {
            var player = Connected(out var connection);
            var info = new ItemInfo { Name = "Potion", Type = ItemType.Potion, StackSize = 100 };

            player.Info.Inventory[0] = Potion(1, 60, info);

            Receive(connection, new C.SplitItem { Grid = MirGridType.Inventory, UniqueID = 1, Count = 20 });

            var split = Assert.Single(player.Packets.OfType<S.SplitItem1>());
            Assert.Equal(MirGridType.Inventory, split.Grid);
            Assert.Equal(1ul, split.UniqueID);
            Assert.Equal((ushort)20, split.Count);
            Assert.True(split.Success);

            // More than the stack holds is refused, and answered.
            Receive(connection, new C.SplitItem { Grid = MirGridType.Inventory, UniqueID = 1, Count = 500 });

            var refused = player.Packets.OfType<S.SplitItem1>().Last();
            Assert.Equal((ushort)500, refused.Count);
            Assert.False(refused.Success);
        }

        [Fact]
        public void ACombineEchoCarriesTheGemAndTheTarget()
        {
            var player = Connected(out var connection);

            var gem = new UserItem(new ItemInfo { Name = "BoneHammer", Type = ItemType.Gem, Shape = 1 })
            { UniqueID = 1 };

            var weapon = Weapon(2);

            player.Info.Inventory[0] = gem;
            player.Info.Inventory[1] = weapon;

            Receive(connection, new C.CombineItem { Grid = MirGridType.Inventory, IDFrom = 1, IDTo = 2 });

            var combined = Assert.Single(player.Packets.OfType<S.CombineItem>());
            Assert.Equal(MirGridType.Inventory, combined.Grid);
            Assert.Equal(1ul, combined.IDFrom);
            Assert.Equal(2ul, combined.IDTo);
            Assert.True(combined.Success);
            Assert.False(combined.Destroy);
            Assert.Equal((ushort)1_000, weapon.CurrentDura);

            // A non-gem source is refused, and answered without claiming the target was destroyed.
            player.Info.Inventory[2] = Weapon(3);

            Receive(connection, new C.CombineItem { Grid = MirGridType.Inventory, IDFrom = 3, IDTo = 2 });

            var refused = player.Packets.OfType<S.CombineItem>().Last();
            Assert.Equal(3ul, refused.IDFrom);
            Assert.False(refused.Success);
            Assert.False(refused.Destroy);
        }

        [Fact]
        public void AnEquipEchoCarriesTheItemAndTheSlot()
        {
            var player = Connected(out var connection);
            var weapon = Weapon(7);

            player.Info.Inventory[0] = weapon;

            Receive(connection, new C.EquipItem
            {
                Grid = MirGridType.Inventory,
                UniqueID = 7,
                To = (int)EquipmentSlot.Weapon
            });

            var equipped = Assert.Single(player.Packets.OfType<S.EquipItem>());
            Assert.Equal(MirGridType.Inventory, equipped.Grid);
            Assert.Equal(7ul, equipped.UniqueID);
            Assert.Equal((int)EquipmentSlot.Weapon, equipped.To);
            Assert.True(equipped.Success);
            Assert.Same(weapon, player.Info.Equipment[(int)EquipmentSlot.Weapon]);

            Receive(connection, new C.EquipItem
            {
                Grid = MirGridType.Inventory,
                UniqueID = 99,
                To = (int)EquipmentSlot.Weapon
            });

            var refused = player.Packets.OfType<S.EquipItem>().Last();
            Assert.Equal(99ul, refused.UniqueID);
            Assert.False(refused.Success);
        }

        [Fact]
        public void AnUnequipEchoAnswersUnlessTheRefusalWasAlwaysSilent()
        {
            var player = Connected(out var connection);
            var weapon = Weapon(7);

            player.Info.Equipment[(int)EquipmentSlot.Weapon] = weapon;

            Receive(connection, new C.RemoveItem { Grid = MirGridType.Inventory, UniqueID = 7, To = 3 });

            var removed = Assert.Single(player.Packets.OfType<S.RemoveItem>());
            Assert.Equal(MirGridType.Inventory, removed.Grid);
            Assert.Equal(7ul, removed.UniqueID);
            Assert.Equal(3, removed.To);
            Assert.True(removed.Success);
            Assert.Same(weapon, player.Info.Inventory[3]);

            // One occupied slot is a refusal, and refusals like it were always answered.
            player.Info.Equipment[(int)EquipmentSlot.Weapon] = weapon;

            Receive(connection, new C.RemoveItem { Grid = MirGridType.Inventory, UniqueID = 7, To = 3 });

            Assert.False(player.Packets.OfType<S.RemoveItem>().Last().Success);

            // A destination slot that is not a slot was one of the three refusals that sent nothing.
            Receive(connection, new C.RemoveItem { Grid = MirGridType.Inventory, UniqueID = 7, To = -1 });

            Assert.Equal(2, player.Packets.OfType<S.RemoveItem>().Count());
        }

        /// <summary>
        /// A shop script at index 0, which is what <c>SellItem</c> looks up. Dispose to take it out:
        /// the script table is process-wide.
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

        [Fact]
        public void ADropEchoCarriesTheItemAndTheCount()
        {
            var player = Connected(out var connection);

            using var arena = Headless.Arena(player);

            // The map a spawned item is announced on is the arena's, whose constructor was skipped —
            // give it the list a real map would have so the drop's broadcast has somebody to walk.
            player.CurrentMap.Players = new List<PlayerObject> { player };

            var item = Potion(21, 5, new ItemInfo { Name = "Potion", Type = ItemType.Potion, StackSize = 100 });
            player.Info.Inventory[0] = item;

            Receive(connection, new C.DropItem { UniqueID = 21, Count = 2, HeroInventory = false });

            var dropped = Assert.Single(player.Packets.OfType<S.DropItem>());
            Assert.Equal(21ul, dropped.UniqueID);
            Assert.Equal((ushort)2, dropped.Count);
            Assert.False(dropped.HeroItem);
            Assert.True(dropped.Success);
            Assert.Equal((ushort)3, item.Count);

            // An item that is not in the bag is refused, and the request is still answered.
            Receive(connection, new C.DropItem { UniqueID = 99, Count = 1, HeroInventory = false });

            var refused = player.Packets.OfType<S.DropItem>().Last();
            Assert.False(refused.Success);
        }

        [Fact]
        public void ASellEchoCarriesTheItemAndTheCount()
        {
            using var shop = Shop();

            var player = Connected(out var connection);
            Headless.AtNPC(player, NPCScript.BuySellKey);

            var item = Potion(21, 1, new ItemInfo { Name = "Sword", Type = ItemType.Weapon, Price = 100, StackSize = 1 });
            player.Info.Inventory[0] = item;

            Receive(connection, new C.SellItem { UniqueID = 21, Count = 1 });

            var sold = Assert.Single(player.Packets.OfType<S.SellItem>());
            Assert.Equal(21ul, sold.UniqueID);
            Assert.Equal((ushort)1, sold.Count);
            Assert.True(sold.Success);
            Assert.Null(player.Info.Inventory[0]);

            // A count of zero is refused, and the refusal is answered so the client can free the cell.
            Receive(connection, new C.SellItem { UniqueID = 21, Count = 0 });

            var refused = player.Packets.OfType<S.SellItem>().Last();
            Assert.False(refused.Success);
        }

        [Fact]
        public void AConsignEchoCarriesTheItemOnly()
        {
            var player = Connected(out var connection);
            Headless.AtNPC(player, NPCScript.MarketKey);

            var item = Potion(21, 1, new ItemInfo { Name = "Sword", Type = ItemType.Weapon, Price = 100, StackSize = 1 });
            player.Info.Inventory[0] = item;
            player.Account.Gold = 100_000;

            try
            {
                Receive(connection, new C.ConsignItem
                {
                    UniqueID = 21,
                    Price = Globals.MinConsignment,
                    Type = MarketPanelType.Consign
                });

                var consigned = Assert.Single(player.Packets.OfType<S.ConsignItem>());
                Assert.Equal(21ul, consigned.UniqueID);
                Assert.True(consigned.Success);
                Assert.Null(player.Info.Inventory[0]);
                Assert.Equal(100_000u - Globals.ConsignmentCost, player.Account.Gold);

                // A price outside the allowed range is refused, and answered.
                Receive(connection, new C.ConsignItem
                {
                    UniqueID = 21,
                    Price = Globals.MinConsignment - 1,
                    Type = MarketPanelType.Consign
                });

                Assert.False(player.Packets.OfType<S.ConsignItem>().Last().Success);
            }
            finally
            {
                // The listing the successful consignment created is process-wide, like every auction.
                var auction = player.Account.Auctions.Last?.Value;

                if (auction != null) Envir.Main.RemoveAuction(auction);

                while (player.Account.Auctions.Count > 0) player.Account.Auctions.RemoveFirst();
            }
        }

        /// <summary>
        /// A player with a spawned hero, built without the constructors that would make a whole
        /// character: the two bags, the stats the transfer rule reads and the settings the hero panel
        /// echoes.
        /// </summary>
        private static void WithHero(TestPlayer player, out HeroObject hero)
        {
            var heroInfo = (HeroInfo)RuntimeHelpers.GetUninitializedObject(typeof(HeroInfo));

            heroInfo.Magics = new List<UserMagic>();
            heroInfo.Inventory = new UserItem[10];
            heroInfo.Equipment = new UserItem[14];
            heroInfo.AutoPot = true;

            player.Info.Heroes = new[] { heroInfo };
            player.CurrentHero = heroInfo;

            hero = (HeroObject)RuntimeHelpers.GetUninitializedObject(typeof(HeroObject));
            hero.Info = heroInfo;
            hero.HInfo = heroInfo;
            hero.Owner = player;
            hero.Stats = new Stats { [Stat.BagWeight] = 1_000 };

            player.Hero = hero;
        }

        [Fact]
        public void AHeroBagEchoCarriesTheSlotsAndTheOutcome()
        {
            var player = Connected(out var connection);
            WithHero(player, out var hero);

            var item = Item(7);
            hero.Info.Inventory[2] = item;

            Receive(connection, new C.TakeBackHeroItem { From = 2, To = 4 });

            var taken = Assert.Single(player.Packets.OfType<S.TakeBackHeroItem>());
            Assert.Equal(2, taken.From);
            Assert.Equal(4, taken.To);
            Assert.True(taken.Success);
            Assert.Same(item, player.Info.Inventory[4]);

            // An empty hero slot is refused, and the request is still answered.
            Receive(connection, new C.TakeBackHeroItem { From = 3, To = 5 });

            var refused = player.Packets.OfType<S.TakeBackHeroItem>().Last();
            Assert.Equal(3, refused.From);
            Assert.False(refused.Success);

            // And the other direction: the player's bag to the hero's.
            player.Info.Inventory[0] = Item(8);

            Receive(connection, new C.TransferHeroItem { From = 0, To = 1 });

            var transferred = Assert.Single(player.Packets.OfType<S.TransferHeroItem>());
            Assert.Equal(0, transferred.From);
            Assert.Equal(1, transferred.To);
            Assert.True(transferred.Success);
            Assert.NotNull(hero.Info.Inventory[1]);

            Receive(connection, new C.TransferHeroItem { From = 2, To = 3 });

            Assert.False(player.Packets.OfType<S.TransferHeroItem>().Last().Success);
        }

        [Fact]
        public void AHeroSettingEchoCarriesTheRequestOnlyWhenAHeroIsThere()
        {
            var player = Connected(out var connection);
            WithHero(player, out var hero);

            Receive(connection, new C.SetAutoPotValue { Stat = Stat.HP, Value = 60 });

            var echo = Assert.Single(player.Packets.OfType<S.SetAutoPotValue>());
            Assert.Equal(Stat.HP, echo.Stat);
            Assert.Equal(60u, echo.Value);
            Assert.Equal(60, hero.HInfo.AutoHPPercent);

            // No hero is one of the refusals that was always silent, so the adapter answers nothing.
            var lone = Connected(out var loneConnection);

            Receive(loneConnection, new C.SetAutoPotValue { Stat = Stat.HP, Value = 60 });

            Assert.Empty(lone.Packets.OfType<S.SetAutoPotValue>());
        }

        [Fact]
        public void ADeleteEchoCarriesTheRequestEvenThoughItHasNoVerdict()
        {
            var player = Connected(out var connection);

            player.Info.Inventory[0] = Potion(21, 5, new ItemInfo { Name = "Potion", Type = ItemType.Potion, StackSize = 100 });

            Receive(connection, new C.DeleteItem { UniqueID = 21, Count = 5 });

            var deleted = Assert.Single(player.Packets.OfType<S.DeleteItem>());
            Assert.Equal(21ul, deleted.UniqueID);
            Assert.Equal((ushort)5, deleted.Count);
            Assert.Null(player.Info.Inventory[0]);

            // The packet carries no verdict, so an item that was not there is answered the same way.
            Receive(connection, new C.DeleteItem { UniqueID = 99, Count = 1 });

            var second = player.Packets.OfType<S.DeleteItem>().Last();
            Assert.Equal(99ul, second.UniqueID);
            Assert.Equal((ushort)1, second.Count);
        }

        [Fact]
        public void AUseEchoCarriesTheItemTheGridAndTheOutcome()
        {
            var player = Connected(out var connection);
            Headless.AtNPC(player, NPCScript.MarketKey);

            var potion = new UserItem(new ItemInfo { Name = "Potion", Type = ItemType.Potion, StackSize = 100 })
            { UniqueID = 21, Count = 3 };
            potion.Info.Stats[Stat.HP] = 50;

            player.Info.Inventory[0] = potion;

            Receive(connection, new C.UseItem { Grid = MirGridType.Inventory, UniqueID = 21 });

            var used = Assert.Single(player.Packets.OfType<S.UseItem>());
            Assert.Equal(21ul, used.UniqueID);
            Assert.Equal(MirGridType.Inventory, used.Grid);
            Assert.True(used.Success);
            Assert.Equal((ushort)2, potion.Count);

            // An item that is not in the bag is refused, and the receipt still unlocks the cell.
            Receive(connection, new C.UseItem { Grid = MirGridType.Inventory, UniqueID = 99 });

            var refused = player.Packets.OfType<S.UseItem>().Last();
            Assert.Equal(99ul, refused.UniqueID);
            Assert.False(refused.Success);
        }

        [Fact]
        public void ARefineMoveEchoCarriesTheSlotsInBothDirections()
        {
            var player = Connected(out var connection);
            Headless.AtNPC(player, NPCScript.RefineKey);

            var item = Item(7);
            player.Info.Inventory[0] = item;

            Receive(connection, new C.DepositRefineItem { From = 0, To = 1 });

            var deposited = Assert.Single(player.Packets.OfType<S.DepositRefineItem>());
            Assert.Equal(0, deposited.From);
            Assert.Equal(1, deposited.To);
            Assert.True(deposited.Success);
            Assert.Same(item, player.Info.Refine[1]);

            Receive(connection, new C.RetrieveRefineItem { From = 1, To = 3 });

            var retrieved = Assert.Single(player.Packets.OfType<S.RetrieveRefineItem>());
            Assert.Equal(1, retrieved.From);
            Assert.Equal(3, retrieved.To);
            Assert.True(retrieved.Success);
            Assert.Same(item, player.Info.Inventory[3]);

            // An empty source slot is refused, and the request is still answered.
            Receive(connection, new C.DepositRefineItem { From = 2, To = 4 });

            Assert.False(player.Packets.OfType<S.DepositRefineItem>().Last().Success);

            Receive(connection, new C.RetrieveRefineItem { From = 2, To = 5 });

            Assert.False(player.Packets.OfType<S.RetrieveRefineItem>().Last().Success);
        }
    }
}
