using System.Runtime.CompilerServices;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Server.MirObjects.Items;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The security regressions that used to live in <c>Tests/ItemSecurity</c>, a console app that
    /// nothing built or ran. They drive the real handlers instead of extracting rules: a player is
    /// built with <c>GetUninitializedObject</c> and its <c>Enqueue</c> overridden, so a flow can be
    /// followed end to end without a socket.
    /// </summary>
    /// <remarks>
    /// Two things changed on the way over. The assertions that looked for an echo packet from an item
    /// mutator now read the returned <c>OperationResult</c>, because ADR-0002 moved the echo into
    /// <c>MirConnection</c>; the old harness was asserting the pre-ADR-0002 contract and was red. And
    /// the class runs in its own non-parallel collection, because it drives the process-wide
    /// <c>Envir.Main</c>.
    /// </remarks>
    [Collection("Envir")]
    public class ItemSecurityTests
    {
        /// <summary>
        /// <c>MapObject.Context</c> is assigned by the constructor, and <c>GetUninitializedObject</c>
        /// skips constructors. Without it every flow that needs the world throws. The running server is
        /// the context, which is what these cases want: they drive the real handlers.
        /// </summary>
        private static readonly System.Reflection.FieldInfo ContextField =
            typeof(MapObject).GetField("Context", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        /// <summary>An NPC script with its injected context, which its constructor would have set.</summary>
        private static NPCScript Script()
        {
            var script = (NPCScript)RuntimeHelpers.GetUninitializedObject(typeof(NPCScript));
            typeof(NPCScript).GetField("_context", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(script, Envir.Main);

            return script;
        }

        /// <summary>
        /// The old harness set this once at startup. Without it a freshly created id can collide with
        /// an id already in a test grid, and the result depends on which test ran first.
        /// </summary>
        public ItemSecurityTests()
        {
            Envir.Main.NextUserItemID = 10_000;
        }

        private static SecurityPlayer Player()
        {
            var p = (SecurityPlayer)RuntimeHelpers.GetUninitializedObject(typeof(SecurityPlayer));
            p.Packets = new();
            p.Info = new CharacterInfo { Index = 1, Name = "SecurityTest", Level = 50 };
            p.Account = new AccountInfo { Gold = 1000 };
            p.Info.AccountInfo = p.Account;
            p.Info.Mount = new MountInfo(p);
            p.Stats = new Stats { [Stat.BagWeight] = int.MaxValue };
            p.Report = new Reporting(p);
            ContextField.SetValue(p, Envir.Main);
            return p;
        }

        private static UserItem Item(ulong id, ushort count = 60, ItemInfo info = null)
        {
            return new UserItem(info ?? new ItemInfo { Name = "Test", StackSize = 100, Type = ItemType.Potion })
            { UniqueID = id, Count = count };
        }

        private static void AtNPC(SecurityPlayer p, string key)
        {
            var npc = (NPCObject)RuntimeHelpers.GetUninitializedObject(typeof(NPCObject));
            npc.Info = new NPCInfo();

            var map = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));
            map.Info = new MapInfo();
            map.NPCs = new List<NPCObject> { npc };

            p.CurrentMap = map;
            p.NPCObjectID = npc.ObjectID;
            p.NPCPage = new NPCPage(key);
        }

        private static void AtMap(SecurityPlayer first, SecurityPlayer second)
        {
            var map = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));
            map.Info = new MapInfo();

            first.CurrentMap = map;
            second.CurrentMap = map;

            first.Info.CurrentLocation = new(0, 0);
            second.Info.CurrentLocation = new(0, 1);

            first.Info.Direction = MirDirection.Down;
            second.Info.Direction = MirDirection.Up;
        }

        /// <summary>Every grid pair, every stack size, merging an item with itself.</summary>
        [Fact]
        public void SelfMerge_NeverChangesTheInventory()
        {
            MirGridType[] grids =
            {
                MirGridType.Inventory, MirGridType.Storage, MirGridType.Equipment,
                MirGridType.Fishing, MirGridType.HeroInventory, MirGridType.HeroEquipment
            };

            foreach (var from in grids)
            foreach (var to in grids)
            foreach (ushort count in new ushort[] { 1, 49, 50, 51, 60, 99, 100 })
            {
                var p = Player();
                var item = Item(7, count);
                p.Info.Inventory[0] = item;

                var result = p.MergeItem(from, to, 7, 7);

                Assert.False(result.Success);
                Assert.Equal(count, item.Count);
                Assert.Same(item, p.Info.Inventory[0]);
            }
        }

        [Fact]
        public void ValidMerge_ConservesItems()
        {
            foreach (ushort source in new ushort[] { 1, 40, 60, 90 })
            foreach (ushort destination in new ushort[] { 10, 40, 60, 99 })
            {
                var p = Player();
                var a = Item(1, source);
                var b = Item(2, destination, a.Info);
                p.Info.Inventory[0] = a;
                p.Info.Inventory[1] = b;

                var result = p.MergeItem(MirGridType.Inventory, MirGridType.Inventory, 1, 2);

                Assert.True(result.Success);
                Assert.Equal(source + destination, (p.Info.Inventory[0]?.Count ?? 0) + b.Count);
                Assert.Equal(Math.Min(100, source + destination), b.Count);
            }
        }

        [Fact]
        public void FreshAndDroppedTeleportScrollsStack()
        {
            foreach (byte shape in new byte[] { 1, 2 })
            {
                var info = new ItemInfo { Type = ItemType.Scroll, Shape = shape, StackSize = 100, Durability = 200 };
                var fresh = Envir.Main.CreateFreshItem(info);
                var dropped = Envir.Main.CreateDropItem(info);

                var p = Player();
                p.Info.Inventory[0] = fresh;
                p.AddForTest(dropped);

                Assert.Equal(2, fresh.Count);
                Assert.Single(p.Info.Inventory, item => item != null);

                // Identification still matters for items that require it.
                info.NeedIdentify = true;
                Assert.False(fresh.CanStackWith(dropped));
            }
        }

        [Fact]
        public void TownTeleportWithAMissingBindMapFailsSafely()
        {
            var p = Player();
            var map = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));
            map.Info = new MapInfo();
            p.CurrentMap = map;
            p.BindMapIndex = int.MaxValue;

            var scroll = Item(1, 2, new ItemInfo { Type = ItemType.Scroll, Shape = 1, StackSize = 100 });
            p.Info.Inventory[0] = scroll;

            p.UseItem(scroll.UniqueID);

            Assert.IsType<S.UseItem>(p.Packets.Last());
            Assert.False(((S.UseItem)p.Packets.Last()).Success);
            Assert.Equal(2, scroll.Count);
        }

        [Fact]
        public void RestrictedItemsAreNeverMerged()
        {
            Action<UserItem>[] restrictions =
            {
                item => item.SoulBoundId = 9,
                item => item.RentalInformation = new RentalInformation { BindingFlags = BindMode.DontTrade },
                item => item.ExpireInfo = new ExpireInfo { ExpiryDate = DateTime.MaxValue },
                item => item.SealedInfo = new SealedInfo { ExpiryDate = DateTime.MaxValue },
                item => item.AddedStats[Stat.MaxDC] = 100,
                item => item.Cursed = true,
                item => item.Slots = new[] { Item(99, 1) }
            };

            foreach (var restrict in restrictions)
            {
                var p = Player();
                var a = Item(1);
                var b = Item(2, 20, a.Info);
                restrict(a);
                p.Info.Inventory[0] = a;
                p.Info.Inventory[1] = b;

                var result = p.MergeItem(MirGridType.Inventory, MirGridType.Inventory, 1, 2);

                Assert.False(result.Success);
                Assert.Equal(60, a.Count);
                Assert.Equal(20, b.Count);

                // And automatic stacking must not launder them either.
                p.Info.Inventory[0] = null;
                p.AddForTest(a);

                Assert.Equal(20, b.Count);
                Assert.Contains(a, p.Info.Inventory);
            }
        }

        [Fact]
        public void SplitKeepsRestrictionsAndCounts()
        {
            var p = Player();
            var a = Item(1);
            var expiry = new ExpireInfo { ExpiryDate = DateTime.MaxValue };
            a.SoulBoundId = 12;
            a.ExpireInfo = expiry;
            p.Info.Inventory[0] = a;

            var result = p.SplitItem(MirGridType.Inventory, 1, 20);

            Assert.True(result.Success);

            var split = p.Info.Inventory.Single(item => item != null && item != a);
            Assert.Equal(40, a.Count);
            Assert.Equal(20, split.Count);
            Assert.NotEqual(a.UniqueID, split.UniqueID);
            Assert.Equal(12, split.SoulBoundId);
            Assert.Equal(expiry.ExpiryDate, split.ExpireInfo.ExpiryDate);
        }

        [Fact]
        public void AnOccupiedDestinationNeverDeletesTheAttachment()
        {
            var p = Player();
            var mount = Item(1, 1, new ItemInfo { Type = ItemType.Mount, StackSize = 1 });
            var attachment = Item(2, 1);
            mount.Slots = new[] { attachment };
            p.Info.Equipment[(int)EquipmentSlot.Mount] = mount;
            p.Info.Inventory[0] = Item(3, 1);

            var result = p.RemoveSlotItem(MirGridType.Mount, 2, 0, MirGridType.Inventory, 1);

            Assert.False(result.Success);
            Assert.Same(attachment, mount.Slots[0]);

            // And armour does not fit a mount attachment slot.
            mount.Slots[0] = null;
            p.Info.Inventory[1] = Item(4, 1, new ItemInfo { Type = ItemType.Armour, StackSize = 1 });

            p.EquipSlotItem(MirGridType.Inventory, 4, 0, MirGridType.Mount, 1);

            Assert.Null(mount.Slots[0]);
            Assert.NotNull(p.Info.Inventory[1]);
            Assert.IsType<S.EquipSlotItem>(p.Packets.Last());
            Assert.False(((S.EquipSlotItem)p.Packets.Last()).Success);
        }

        [Fact]
        public void CraftingRefusesUnknownAndMalformedRequests()
        {
            var script = Script();
            script.CraftGoods = new();

            var p = Player();
            script.Craft(p, 999, 1, Array.Empty<int>());

            Assert.IsType<S.CraftItem>(p.Packets.Last());
            Assert.False(((S.CraftItem)p.Packets.Last()).Success);

            var recipe = (RecipeInfo)RuntimeHelpers.GetUninitializedObject(typeof(RecipeInfo));
            recipe.Item = Item(5, 1);
            recipe.Tools = new();
            recipe.Ingredients = new();
            recipe.RequiredClass = new();
            recipe.RequiredFlag = new();
            recipe.RequiredQuest = new();
            script.CraftGoods.Add(recipe);

            foreach (var slots in new[] { new[] { 46 }, new[] { -1 }, new[] { 0, 0 }, null })
            {
                script.Craft(p, 5, 1, slots);

                Assert.False(((S.CraftItem)p.Packets.Last()).Success);
                Assert.Equal(1000u, p.Account.Gold);
            }

            recipe.RequiredLevel = 100;
            script.Craft(p, 5, 1, Array.Empty<int>());
            Assert.False(((S.CraftItem)p.Packets.Last()).Success);

            recipe.RequiredLevel = null;
            recipe.Gold = uint.MaxValue / 2 + 1;
            script.Craft(p, 5, 2, Array.Empty<int>());

            Assert.Equal(1000u, p.Account.Gold);
            Assert.False(((S.CraftItem)p.Packets.Last()).Success);

            // Duplicate tools must not substitute for a missing one.
            recipe.Gold = 0;
            var toolA = Item(6, 1);
            var toolB = Item(7, 1);
            recipe.Tools.Add(toolA);
            recipe.Tools.Add(toolB);
            p.Info.Inventory[0] = Item(8, 1, toolA.Info);
            p.Info.Inventory[1] = Item(9, 1, toolA.Info);
            p.Info.Inventory[0].CurrentDura = p.Info.Inventory[1].CurrentDura = 10000;

            script.Craft(p, 5, 1, new[] { 0, 1 });

            Assert.False(((S.CraftItem)p.Packets.Last()).Success);
            Assert.Equal(10000, p.Info.Inventory[0].CurrentDura);
        }

        [Fact]
        public void RentalLocksNeedAPartnerAndBothConsents()
        {
            var p = Player();
            p.ItemRentalLockFee();
            p.ItemRentalLockItem();

            Assert.False(p.ItemRentalFeeLocked);
            Assert.False(p.ItemRentalItemLocked);

            var partner = Player();
            p.ItemRentalPartner = partner;
            partner.ItemRentalPartner = p;
            p.ItemRentalDepositedItem = Item(1, 1);
            p.ItemRentalItemLocked = true;

            p.RetrieveRentalItem(0, 0);

            Assert.NotNull(p.ItemRentalDepositedItem);
            Assert.Null(p.Info.Inventory[0]);

            p.ItemRentalItemLocked = false;
            partner.ItemRentalFeeLocked = true;
            partner.ItemRentalFeeAmount = 100;
            p.ItemRentalPeriodLength = 1;
            AtMap(p, partner);

            p.ConfirmItemRental();

            Assert.NotNull(p.ItemRentalDepositedItem);
            Assert.Equal(100u, partner.ItemRentalFeeAmount);
        }

        [Fact]
        public void ARejectedParcelConsumesNothing()
        {
            var p = Player();
            var recipient = new CharacterInfo { Index = 987654, Name = "SecurityRecipient" };
            Envir.Main.CharacterList.Add(recipient);

            try
            {
                var good = Item(1, 1);
                var forbidden = Item(2, 1);
                forbidden.Info.Bind = BindMode.NoMail;
                var stamp = Item(3, 1, new ItemInfo { Type = ItemType.Nothing, Shape = 1, StackSize = 100 });
                p.Info.Inventory[0] = good;
                p.Info.Inventory[1] = forbidden;
                p.Info.Inventory[2] = stamp;

                p.SendMail(recipient.Name, "test", 0, new ulong[] { 1, 2, 0, 0, 0 }, true);

                Assert.Same(good, p.Info.Inventory[0]);
                Assert.Same(stamp, p.Info.Inventory[2]);
                Assert.Empty(recipient.Mail);

                p.NextMailTime = 0;
                p.Info.Inventory[2] = null;
                p.SendMail(recipient.Name, "test", 0, new ulong[] { 1, 0, 0, 0, 0 }, true);

                Assert.Same(good, p.Info.Inventory[0]);
                Assert.Empty(recipient.Mail);
            }
            finally
            {
                Envir.Main.CharacterList.Remove(recipient);
            }
        }

        [Fact]
        public void ABorrowedItemCannotBeConsigned()
        {
            var p = Player();
            AtNPC(p, NPCScript.MarketKey);

            var item = Item(1, 1);
            item.RentalInformation = new RentalInformation { BindingFlags = BindMode.DontSell | BindMode.DontTrade };
            p.Info.Inventory[0] = item;
            p.Account.Gold = uint.MaxValue;

            p.ConsignItem(1, Globals.MinConsignment, MarketPanelType.Consign);

            Assert.Same(item, p.Info.Inventory[0]);
            Assert.Empty(p.Account.Auctions);
        }

        [Fact]
        public void PricesAndTradeEscrowDoNotWrap()
        {
            var p = Player();

            var item = Item(1, 3, new ItemInfo { Name = "Expensive", StackSize = 100, Price = uint.MaxValue / 2 + 1 });
            Assert.Equal(uint.MaxValue, item.Price());

            p.Account.Gold = uint.MaxValue;
            p.ItemRentalPartner = Player();
            p.TradePartner = Player();
            p.TradeGoldAmount = uint.MaxValue - 1;

            var result = p.TradeGold(2);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.TradeGoldOverflow, result.Reason);
            Assert.Equal(uint.MaxValue - 1, p.TradeGoldAmount);
            Assert.Equal(uint.MaxValue, p.Account.Gold);
        }

        [Fact]
        public void StorageSplitStaysOutOfTheLockedExpansion()
        {
            var p = Player();
            AtNPC(p, NPCScript.StorageKey);
            p.Account.Storage = new UserItem[Globals.StorageGridSize * 2];

            var source = Item(1, 60);
            p.Account.Storage[0] = source;

            // Leave an accessible early slot empty while all later accessible slots are occupied.
            for (int i = 2; i < Globals.StorageGridSize; i++) p.Account.Storage[i] = Item((ulong)i + 100);

            var result = p.SplitItem(MirGridType.Storage, 1, 20);

            Assert.True(result.Success);
            Assert.Equal((ushort?)20, p.Account.Storage[1]?.Count);
            Assert.Equal(40, source.Count);
            Assert.All(p.Account.Storage.Skip(Globals.StorageGridSize), item => Assert.Null(item));

            // Nor may attachment equipment reach into it.
            var mount = Item(500, 1, new ItemInfo { Type = ItemType.Mount, StackSize = 1 });
            mount.Slots = new UserItem[5];
            p.Info.Equipment[(int)EquipmentSlot.Mount] = mount;
            p.Account.Storage[Globals.StorageGridSize] = Item(600, 1,
                new ItemInfo { Type = ItemType.Reins, StackSize = 1 });

            p.EquipSlotItem(MirGridType.Storage, 600, 0, MirGridType.Mount, 500);

            Assert.Null(mount.Slots[0]);
            Assert.NotNull(p.Account.Storage[Globals.StorageGridSize]);
        }

        [Fact]
        public void TheShopRespectsStockAndNeverWrapsItsPrice()
        {
            var p = Player();
            Envir.Main.CharacterList.Add(p.Info);

            var info = new ItemInfo { Index = 654321, Name = "SecurityShop", Type = ItemType.Potion, StackSize = 65535 };
            Envir.Main.ItemInfoList.Add(info);

            var product = new GameShopItem
            {
                GIndex = 765432,
                Info = info,
                Count = 1,
                Stock = 1,
                iStock = true,
                CanBuyGold = true,
                GoldPrice = 1
            };
            Envir.Main.GameShopList.Add(product);

            try
            {
                p.Info.GSpurchases[product.GIndex] = 1;
                p.GameshopBuy(product.GIndex, 1, 1);

                Assert.Equal(1000u, p.Account.Gold);
                Assert.Empty(p.Info.Mail);

                product.Stock = 0;
                product.GoldPrice = uint.MaxValue / 2 + 1;
                p.Account.Gold = uint.MaxValue;
                p.GameshopBuy(product.GIndex, 2, 1);

                Assert.Equal(uint.MaxValue, p.Account.Gold);
                Assert.Empty(p.Info.Mail);

                product.GoldPrice = 1;
                product.Count = 40000;
                p.GameshopBuy(product.GIndex, 2, 1);

                Assert.Equal(uint.MaxValue - 2, p.Account.Gold);
                Assert.Equal(80000, p.Info.Mail.Single().Items.Sum(item => item.Count));
            }
            finally
            {
                Envir.Main.GameShopList.Remove(product);
                Envir.Main.ItemInfoList.Remove(info);
                Envir.Main.CharacterList.Remove(p.Info);
            }
        }

        [Fact]
        public void AFailedNpcPurchaseLeavesSharedStockAlone()
        {
            var script = Script();
            var goods = Item(1, 90, new ItemInfo { Name = "ShopStock", StackSize = 100, Price = 10 });
            script.Goods = new() { goods };

            var p = Player();
            p.Account.Gold = 0;
            p.NPCPage = new NPCPage(NPCScript.BuyKey);

            script.Buy(p, 1, 50);

            Assert.Equal(90, goods.Count);
            Assert.All(p.Info.Inventory, item => Assert.Null(item));

            goods.Info.Price = uint.MaxValue;
            Assert.Equal(uint.MaxValue, goods.Price());
        }

        [Fact]
        public void ACraftingPacketWithAMalformedSlotCountIsRejectedBeforeAllocation()
        {
            bool previous = Packet.IsServer;
            Packet.IsServer = true;

            try
            {
                foreach (int count in new[] { -1, 1, int.MaxValue })
                {
                    byte[] bytes = new ClientPackets.CraftItem
                    {
                        UniqueID = 1,
                        Count = 1,
                        Slots = Array.Empty<int>()
                    }.GetPacketBytes().ToArray();

                    BitConverter.GetBytes(count).CopyTo(bytes, 14);

                    Assert.Throws<InvalidDataException>(() => Packet.ReceivePacket(bytes, out _));
                }

                var valid = new ClientPackets.CraftItem { UniqueID = 1, Count = 1, Slots = new[] { 0, 1 } };

                Assert.IsType<ClientPackets.CraftItem>(Packet.ReceivePacket(valid.GetPacketBytes().ToArray(), out _));
            }
            finally
            {
                Packet.IsServer = previous;
            }
        }

        /// <summary>
        /// Every item request that takes a slot index, given every flavour of nonsense. None of them
        /// may touch the inventory or the purse.
        /// </summary>
        [Fact]
        public void InvalidSlotIndexesChangeNothing()
        {
            foreach (int invalid in new[] { int.MinValue, -1, 1000, int.MaxValue })
            {
                var p = Player();
                AtNPC(p, NPCScript.StorageKey);
                var item = Item(1);
                p.Info.Inventory[0] = item;

                Action[] requests =
                {
                    () => p.MoveItem(MirGridType.Inventory, 0, invalid),
                    () => p.StoreItem(0, invalid),
                    () => p.TakeBackItem(invalid, 0),
                    () => p.EquipItem(MirGridType.Inventory, 1, invalid),
                    () => p.RemoveItem(MirGridType.Inventory, 1, invalid),
                    () => p.DepositTradeItem(0, invalid),
                    () => p.RetrieveTradeItem(invalid, 0),
                    () => p.RetrieveRefineItem(invalid, 0),
                    () => p.TakeBackHeroItem(invalid, 0),
                    () => p.TransferHeroItem(0, invalid)
                };

                foreach (var request in requests)
                {
                    request();

                    Assert.Same(item, p.Info.Inventory[0]);
                    Assert.Equal(60, item.Count);
                    Assert.Equal(1000u, p.Account.Gold);
                }
            }
        }

        [Fact]
        public void StackingRefiningAwakeningAndMailCollectStaySafe()
        {
            var p = Player();
            var a = Item(1, 40);
            var b = Item(2, 30, a.Info);
            p.Info.Inventory[0] = a;
            p.AddForTest(b);

            Assert.Equal(70, a.Count);
            Assert.Single(p.Info.Inventory, item => item != null);

            AtNPC(p, NPCScript.RefineKey);
            var refining = Item(3, 1);
            p.Info.CurrentRefine = refining;
            p.RefineItem(1);

            Assert.Same(refining, p.Info.CurrentRefine);
            Assert.Same(a, p.Info.Inventory[0]);

            AtNPC(p, NPCScript.AwakeningKey);
            p.Awakening(1, (AwakeType)255);
            p.AwakeningNeedMaterials(1, (AwakeType)255);

            Assert.Same(a, p.Info.Inventory[0]);
            Assert.Equal(1000u, p.Account.Gold);

            // Collecting mail at the gold cap must not destroy uncollected gold.
            p.Account.Gold = uint.MaxValue;
            var mail = new MailInfo(p.Info.Index) { MailID = 10, Gold = 1, Collected = true };
            p.Info.Mail.Add(mail);
            p.CollectMail(10);

            Assert.Equal(1u, mail.Gold);
            Assert.Equal(uint.MaxValue, p.Account.Gold);
        }

        [Fact]
        public void AFailedTradeTellsBothSidesAndUnlocksBoth()
        {
            var p = Player();
            var partner = Player();
            p.TradePartner = partner;
            partner.TradePartner = p;
            AtMap(p, partner);

            p.Info.Trade[0] = Item(1, 1);
            for (int i = 0; i < partner.Info.Inventory.Length; i++) partner.Info.Inventory[i] = Item((ulong)i + 100, 100);

            p.TradeLocked = partner.TradeLocked = true;
            p.TradeConfirm(true);

            Assert.False(p.TradeLocked);
            Assert.False(partner.TradeLocked);
            Assert.NotNull(p.Info.Trade[0]);
        }

        [Fact]
        public void CancellingAFullRentalReturnsTheEscrowByMail()
        {
            var p = Player();
            var partner = Player();
            partner.Info.Index = 2;
            p.ItemRentalPartner = partner;
            partner.ItemRentalPartner = p;
            Envir.Main.CharacterList.Add(p.Info);

            try
            {
                var item = Item(1, 1);
                p.ItemRentalDepositedItem = item;
                for (int i = 0; i < p.Info.Inventory.Length; i++) p.Info.Inventory[i] = Item((ulong)i + 100, 100);
                partner.Account.Gold = 0;
                partner.ItemRentalFeeAmount = 10;

                p.CancelItemRental();

                Assert.Null(p.ItemRentalPartner);
                Assert.Null(partner.ItemRentalPartner);
                Assert.Null(p.ItemRentalDepositedItem);
                Assert.Equal(0u, partner.ItemRentalFeeAmount);
                Assert.Equal(10u, partner.Account.Gold);
                Assert.Same(item, p.Info.Mail.Single().Items.Single());
            }
            finally
            {
                Envir.Main.CharacterList.Remove(p.Info);
            }
        }

        internal sealed class SecurityPlayer : PlayerObject
        {
            public List<Packet> Packets;

            public override void Enqueue(Packet packet) => Packets.Add(packet);

            public override void ReceiveChat(string text, ChatType type) { }

            /// <summary>
            /// Skipped: the real one walks equipment, item sets, skills and class base stats, none of
            /// which an uninitialised object has. The rules under test never read the totals.
            /// </summary>
            public override void RefreshStats() { }

            public void AddForTest(UserItem item) => AddItem(item);
        }
    }


    /// <summary>
    /// These cases drive the process-wide <c>Envir.Main</c> (item ids, the shop list, the character list)
    /// and one of them flips <c>Packet.IsServer</c>, so they must not run beside anything else.
    /// </summary>
    [CollectionDefinition("Envir", DisableParallelization = true)]
    public class EnvirCollection
    {
    }
}