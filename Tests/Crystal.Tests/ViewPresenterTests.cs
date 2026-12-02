using System.Drawing;
using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The view seam: the object model hands over the data a window shows, and the presenter is the
    /// only one that knows which packet carries it. There is no outcome here — nothing was allowed or
    /// refused — so nothing is returned and nothing is echoed.
    /// </summary>
    [Collection("Envir")]
    public class ViewPresenterTests
    {
        [Fact]
        public void TheMerchantWindowCarriesWhateverTheViewSays()
        {
            var player = Headless.Player(1, "Shopper");

            ViewPresenter.Market(player, new MarketView
            {
                Listings = new List<ClientAuction>(),
                Pages = 3,
                UserMode = true
            });

            var packet = Assert.Single(player.Packets.OfType<S.NPCMarket>());

            Assert.Empty(packet.Listings);
            Assert.Equal(3, packet.Pages);
            Assert.True(packet.UserMode);
        }

        /// <summary>
        /// A page carries only its listings: the client already knows how many pages there are, so
        /// there is no count to repeat.
        /// </summary>
        [Fact]
        public void APageCarriesOnlyItsListings()
        {
            var player = Headless.Player(1, "Shopper");

            ViewPresenter.MarketPage(player, new MarketPageView { Listings = new List<ClientAuction>() });

            Assert.Empty(Assert.Single(player.Packets.OfType<S.NPCMarketPage>()).Listings);
        }

        /// <summary>
        /// The storage window is the grid itself, by reference: the client draws every cell from it,
        /// and the array is the account's.
        /// </summary>
        [Fact]
        public void TheStorageWindowIsTheAccountsGrid()
        {
            var player = Headless.Player(1, "Hoarder");
            var storage = new UserItem[40];

            ViewPresenter.Storage(player, new StorageView { Storage = storage });

            Assert.Same(storage, Assert.Single(player.Packets.OfType<S.UserStorage>()).Storage);
        }

        /// <summary>
        /// The size goes out on its own when a paid expansion runs out, so it is a view rather than
        /// part of a purchase's outcome.
        /// </summary>
        [Fact]
        public void TheStorageSizeCarriesItsExpiry()
        {
            var player = Headless.Player(1, "Hoarder");
            var expiry = new DateTime(2027, 1, 2, 3, 4, 5);

            ViewPresenter.StorageSize(player, new StorageSizeView
            {
                Size = 120,
                HasExpandedStorage = true,
                ExpiryTime = expiry
            });

            var packet = Assert.Single(player.Packets.OfType<S.ResizeStorage>());

            Assert.Equal(120, packet.Size);
            Assert.True(packet.HasExpandedStorage);
            Assert.Equal(expiry, packet.ExpiryTime);
        }

        [Fact]
        public void TheMailboxListIsWhatTheClientDraws()
        {
            var player = Headless.Player(1, "Letterwriter");
            var mail = new List<ClientMail>();

            ViewPresenter.Mail(player, new MailView { Mail = mail });

            Assert.Same(mail, Assert.Single(player.Packets.OfType<S.ReceiveMail>()).Mail);
        }

        /// <summary>
        /// The lover line carries the map name only when the lover is standing on one, so the whole
        /// record travels as data rather than being worked out at the seam.
        /// </summary>
        [Fact]
        public void TheLoverLineCarriesWhereTheyAre()
        {
            var player = Headless.Player(1, "Spouse");
            var date = new DateTime(2026, 5, 6);

            ViewPresenter.Lover(player, new LoverView
            {
                Name = "Other",
                Date = date,
                MapName = "Bichon",
                MarriedDays = 12
            });

            var packet = Assert.Single(player.Packets.OfType<S.LoverUpdate>());

            Assert.Equal("Other", packet.Name);
            Assert.Equal(date, packet.Date);
            Assert.Equal("Bichon", packet.MapName);
            Assert.Equal(12, packet.MarriedDays);
        }

        [Fact]
        public void TheMentorLineSaysWhetherTheyAreOnline()
        {
            var player = Headless.Player(1, "Student");

            ViewPresenter.Mentor(player, new MentorView
            {
                Name = "Teacher",
                Level = 40,
                Online = true,
                MenteeEXP = 1234
            });

            var packet = Assert.Single(player.Packets.OfType<S.MentorUpdate>());

            Assert.Equal("Teacher", packet.Name);
            Assert.Equal(40, packet.Level);
            Assert.True(packet.Online);
            Assert.Equal(1234, packet.MenteeEXP);
        }

        /// <summary>
        /// The fishing line is the one view that also goes to bystanders. The same drawing reaches
        /// both the angler and whoever is standing near — one call per recipient, from the object
        /// model, because who sees it is its decision.
        /// </summary>
        [Fact]
        public void TheFishingLineReachesTheAnglerAndTheBystander()
        {
            var angler = Headless.Player(1, "Angler");
            var bystander = Headless.Player(2, "Bystander");

            var view = new FishingView
            {
                ObjectID = 7,
                Fishing = true,
                ProgressPercent = 42,
                ChancePercent = 10,
                FishingPoint = new Point(3, 4),
                FoundFish = true
            };

            ViewPresenter.Fishing(angler, view);
            ViewPresenter.Fishing(bystander, view);

            foreach (var side in new[] { angler, bystander })
            {
                var packet = Assert.Single(side.Packets.OfType<S.FishingUpdate>());

                Assert.Equal(7u, packet.ObjectID);
                Assert.True(packet.Fishing);
                Assert.Equal(42, packet.ProgressPercent);
                Assert.Equal(10, packet.ChancePercent);
                Assert.Equal(new Point(3, 4), packet.FishingPoint);
                Assert.True(packet.FoundFish);
            }
        }

        [Fact]
        public void TheGroupSwitchCarriesTheStateItWasSetTo()
        {
            var player = Headless.Player(1, "Leader");

            ViewPresenter.GroupEnabled(player, new GroupEnabledView { Allow = true });

            Assert.True(Assert.Single(player.Packets.OfType<S.SwitchGroup>()).AllowGroup);
        }

        /// <summary>
        /// Joining and leaving are two different lines on the window, so they are two view types
        /// rather than one with a flag.
        /// </summary>
        [Fact]
        public void AMemberJoiningAndLeavingAreTwoDifferentLines()
        {
            var player = Headless.Player(1, "Leader");

            ViewPresenter.GroupMemberAdded(player, new GroupMemberAddedView { Name = "Newcomer" });
            ViewPresenter.GroupMemberRemoved(player, new GroupMemberRemovedView { Name = "Leaver" });

            Assert.Equal("Newcomer", Assert.Single(player.Packets.OfType<S.AddMember>()).Name);
            Assert.Equal("Leaver", Assert.Single(player.Packets.OfType<S.DeleteMember>()).Name);
        }

        [Fact]
        public void AnInvitationAndAGroupEndingAreBothSingleLines()
        {
            var invited = Headless.Player(1, "Invited");
            var member = Headless.Player(2, "Member");

            ViewPresenter.GroupInvitation(invited, new GroupInvitationView { Name = "Leader" });
            ViewPresenter.GroupEnded(member, new GroupEndedView());

            Assert.Equal("Leader", Assert.Single(invited.Packets.OfType<S.GroupInvite>()).Name);
            Assert.Single(member.Packets.OfType<S.DeleteGroup>());
        }

        [Fact]
        public void AMembersMapAndWhereTheyStandAreSeparateLines()
        {
            var player = Headless.Player(1, "Leader");

            ViewPresenter.GroupMemberMap(player, new GroupMemberMapView { PlayerName = "Scout", PlayerMap = "Bichon" });
            ViewPresenter.GroupMemberLocation(player, new GroupMemberLocationView { MemberName = "Scout", MemberLocation = new Point(5, 6) });

            var map = Assert.Single(player.Packets.OfType<S.GroupMembersMap>());
            Assert.Equal("Scout", map.PlayerName);
            Assert.Equal("Bichon", map.PlayerMap);

            var location = Assert.Single(player.Packets.OfType<S.SendMemberLocation>());
            Assert.Equal("Scout", location.MemberName);
            Assert.Equal(new Point(5, 6), location.MemberLocation);
        }

        /// <summary>
        /// Guild gold is a guild-wide drawing: the guild walks its own ranks, so the presenter is
        /// called once per member and never decides who hears it.
        /// </summary>
        [Fact]
        public void GuildGoldNamesWhoMovedItAndHowMuch()
        {
            var player = Headless.Player(1, "Guildmate");

            ViewPresenter.GuildStorageGold(player, new GuildStorageGoldView
            {
                Type = 1,
                Name = "Treasurer",
                Amount = 5000
            });

            var packet = Assert.Single(player.Packets.OfType<S.GuildStorageGoldChange>());

            Assert.Equal(1, packet.Type);
            Assert.Equal("Treasurer", packet.Name);
            Assert.Equal(5000u, packet.Amount);
        }

        [Fact]
        public void AnItemMovingInGuildStorageCarriesBothSlots()
        {
            var player = Headless.Player(1, "Guildmate");
            var stored = new GuildStorageItem();

            ViewPresenter.GuildStorageItem(player, new GuildStorageItemView
            {
                Type = 2,
                User = 7,
                Item = stored,
                From = 3,
                To = 4
            });

            var packet = Assert.Single(player.Packets.OfType<S.GuildStorageItemChange>());

            Assert.Equal(2, packet.Type);
            Assert.Equal(7, packet.User);
            Assert.Same(stored, packet.Item);
            Assert.Equal(3, packet.From);
            Assert.Equal(4, packet.To);
        }

        [Fact]
        public void TheGuildStorageGridIsTheArrayItWasGiven()
        {
            var player = Headless.Player(1, "Guildmate");
            var grid = new GuildStorageItem[80];

            ViewPresenter.GuildStorageList(player, new GuildStorageListView { Items = grid });

            Assert.Same(grid, Assert.Single(player.Packets.OfType<S.GuildStorageList>()).Items);
        }

        /// <summary>
        /// The buff window is one packet with two lists, and each caller fills one of them; the view
        /// carries both so the caller never has to know the other exists.
        /// </summary>
        [Fact]
        public void TheGuildBuffWindowCarriesWhicheverListWasFilled()
        {
            var player = Headless.Player(1, "Guildmate");
            var active = new List<GuildBuff>();

            ViewPresenter.GuildBuffList(player, new GuildBuffListView { ActiveBuffs = active });

            var packet = Assert.Single(player.Packets.OfType<S.GuildBuffList>());

            Assert.Same(active, packet.ActiveBuffs);
            Assert.Empty(packet.GuildBuffs);
        }

        [Fact]
        public void AMemberStatusLineCarriesTheRankTableToo()
        {
            var player = Headless.Player(1, "Guildmate");
            var ranks = new List<GuildRank>();

            ViewPresenter.GuildMemberChange(player, new GuildMemberChangeView
            {
                Name = "Departed",
                Status = 255,
                Ranks = ranks
            });

            var packet = Assert.Single(player.Packets.OfType<S.GuildMemberChange>());

            Assert.Equal("Departed", packet.Name);
            Assert.Equal(255, packet.Status);
            Assert.Same(ranks, packet.Ranks);
        }

        /// <summary>
        /// The output log carries quest bullets, but not only quests — so its view carries the
        /// client's own message type rather than being named after the caller.
        /// </summary>
        [Fact]
        public void TheOutputLogCarriesItsOwnMessageType()
        {
            var player = Headless.Player(1, "Quester");

            ViewPresenter.OutputMessage(player, new OutputMessageView
            {
                Message = "You killed a hen",
                Type = OutputMessageType.Quest
            });

            var packet = Assert.Single(player.Packets.OfType<S.SendOutputMessage>());

            Assert.Equal("You killed a hen", packet.Message);
            Assert.Equal(OutputMessageType.Quest, packet.Type);
        }

        [Fact]
        public void AQuestLeavingTheQuestBagSaysHowMany()
        {
            var player = Headless.Player(1, "Quester");

            ViewPresenter.QuestItemRemoved(player, new QuestItemRemovedView { UniqueID = 42, Count = 3 });

            var packet = Assert.Single(player.Packets.OfType<S.DeleteQuestItem>());

            Assert.Equal(42u, packet.UniqueID);
            Assert.Equal(3, packet.Count);
        }

        [Fact]
        public void TheQuestLogIsTheFinishedListItself()
        {
            var player = Headless.Player(1, "Quester");
            var finished = new List<int> { 1, 2, 3 };

            ViewPresenter.QuestLog(player, new QuestLogView { CompletedQuests = finished });

            Assert.Same(finished, Assert.Single(player.Packets.OfType<S.CompleteQuest>()).CompletedQuests);
        }

        /// <summary>
        /// A chat line is text and a channel; the body it came from is not in the packet, because a
        /// chat line is drawn in the window rather than over anybody's head.
        /// </summary>
        [Fact]
        public void AChatLineCarriesItsTextAndItsChannel()
        {
            var player = Headless.Player(1, "Listener");

            ViewPresenter.Speech(player, new SpeechView { Message = "hello", Type = ChatType.Shout });

            var packet = Assert.Single(player.Packets.OfType<S.Chat>());
            Assert.Equal("hello", packet.Message);
            Assert.Equal(ChatType.Shout, packet.Type);
        }

        /// <summary>The same words drawn over a body do carry the body, which is the only difference.</summary>
        [Fact]
        public void OverHeadSpeechNamesTheBody()
        {
            var player = Headless.Player(1, "Listener");

            ViewPresenter.ObjectSpeech(player, new ObjectSpeechView { ObjectID = 9, Text = "hm", Type = ChatType.Normal });

            var packet = Assert.Single(player.Packets.OfType<S.ObjectChat>());
            Assert.Equal(9u, packet.ObjectID);
            Assert.Equal("hm", packet.Text);
        }

        /// <summary>
        /// A spell toggle names the body it belongs to, which is how the client knows whether to draw
        /// it on the player or on the hero; the spell and its new state are the rest of it.
        /// </summary>
        [Fact]
        public void ASpellToggleNamesTheBodyAndItsSpell()
        {
            var player = Headless.Player(1, "Warrior");

            ViewPresenter.SpellToggle(player, new SpellToggleView { ObjectID = 5, Spell = Spell.Slaying, CanUse = true });

            var packet = Assert.Single(player.Packets.OfType<S.SpellToggle>());
            Assert.Equal(5u, packet.ObjectID);
            Assert.Equal(Spell.Slaying, packet.Spell);
            Assert.True(packet.CanUse);
        }

        /// <summary>
        /// A spawned hero, as its owner's window draws it. The packet owns copies of both grids, so the
        /// presenter copies — the hero's live arrays must not become the packet's.
        /// </summary>
        [Fact]
        public void TheSpawnedHeroIsCopiedIntoThePacket()
        {
            var player = Headless.Player(1, "Owner");
            var inventory = new UserItem[3];
            var equipment = new UserItem[2];
            var magics = new List<ClientMagic> { new ClientMagic() };

            inventory[2] = new UserItem(new ItemInfo { Name = "Potion", Type = ItemType.Potion });

            ViewPresenter.HeroInformation(player, new HeroInformationView
            {
                ObjectID = 5,
                Name = "Hero",
                Level = 30,
                HP = 70,
                MP = 20,
                Experience = 900,
                MaxExperience = 1_000,
                Inventory = inventory,
                Equipment = equipment,
                Magics = magics,
                AutoPot = true,
                AutoHPPercent = 40,
                HPItemIndex = 3
            });

            var packet = Assert.Single(player.Packets.OfType<S.HeroInformation>());

            Assert.Equal(5u, packet.ObjectID);
            Assert.Equal("Hero", packet.Name);
            Assert.Equal((ushort)30, packet.Level);
            Assert.Equal(70, packet.HP);
            Assert.True(packet.AutoPot);
            Assert.Equal((byte)40, packet.AutoHPPercent);
            Assert.Equal(3, packet.HPItemIndex);

            Assert.NotSame(inventory, packet.Inventory);
            Assert.NotSame(equipment, packet.Equipment);
            Assert.Same(inventory[2], packet.Inventory[2]);
            Assert.Same(magics[0], Assert.Single(packet.Magics));
        }

        /// <summary>
        /// Both item grids after a script moved something between them. The packet owns copies of the
        /// arrays, so the presenter copies — the script's live grids must not become the packet's.
        /// </summary>
        [Fact]
        public void TheUserSlotsAreCopiedIntoThePacket()
        {
            var player = Headless.Player(1, "Moved");
            var inventory = new UserItem[4];
            var equipment = new UserItem[2];

            inventory[1] = new UserItem(new ItemInfo { Name = "Sword", Type = ItemType.Weapon });

            ViewPresenter.UserSlots(player, new UserSlotsView { Inventory = inventory, Equipment = equipment });

            var packet = Assert.Single(player.Packets.OfType<S.UserSlotsRefresh>());

            Assert.NotSame(inventory, packet.Inventory);
            Assert.NotSame(equipment, packet.Equipment);
            Assert.Same(inventory[1], packet.Inventory[1]);
            Assert.Equal(2, packet.Equipment.Length);
        }

        [Fact]
        public void AGroupMemberLocationIsTheNameAndTheCell()
        {
            var player = Headless.Player(1, "Member");

            ViewPresenter.GroupMemberLocation(player, new GroupMemberLocationView { MemberName = "Other", MemberLocation = new Point(3, 4) });

            var packet = Assert.Single(player.Packets.OfType<S.SendMemberLocation>());
            Assert.Equal("Other", packet.MemberName);
            Assert.Equal(new Point(3, 4), packet.MemberLocation);
        }

        /// <summary>
        /// The finished pick swing draws the body becoming a skeleton rather than swinging, so it is a
        /// sibling view of the swing and not a flag on it.
        /// </summary>
        [Fact]
        public void TheFinishedHarvestIsDrawnAsASkeleton()
        {
            var player = Headless.Player(1, "Miner");

            ViewPresenter.ObjectHarvested(player, new ObjectHarvestedView
            {
                ObjectID = 3,
                Location = new Point(4, 5),
                Direction = MirDirection.Right
            });

            var packet = Assert.Single(player.Packets.OfType<S.ObjectHarvested>());
            Assert.Equal(3u, packet.ObjectID);
            Assert.Equal(new Point(4, 5), packet.Location);
            Assert.Equal(MirDirection.Right, packet.Direction);
        }

        /// <summary>
        /// A pet's nudge names the body it is turning. The call site used to send a zero, and the
        /// client's ObjectTurn looks the id up — so the turn was drawn by nobody.
        /// </summary>
        [Fact]
        public void APetTurnNamesTheBody()
        {
            var player = Headless.Player(1, "Watcher");

            ViewPresenter.PetTurn(player, new PetTurnView { ObjectID = 17, Direction = MirDirection.Left, Location = new Point(2, 3) });

            var packet = Assert.Single(player.Packets.OfType<S.ObjectTurn>());
            Assert.Equal(17u, packet.ObjectID);
            Assert.Equal(MirDirection.Left, packet.Direction);
            Assert.Equal(new Point(2, 3), packet.Location);
        }

        /// <summary>
        /// A spell removal carries the place it held and whose book it came from: the connection owns
        /// the player's book and, at most, the hero's. See
        /// docs/adr/0017-the-spell-list-says-whose-book.md.
        /// </summary>
        [Fact]
        public void TheSpellRemovalCarriesTheBookItLeft()
        {
            var player = Headless.Player(1, "Caster");

            ViewPresenter.MagicRemoved(player, new MagicRemovedView { PlaceId = 3, Hero = true });

            var removal = Assert.Single(player.Packets.OfType<S.RemoveMagic>());
            Assert.Equal(3, removal.PlaceId);
            Assert.True(removal.Hero);
        }
    }
}
