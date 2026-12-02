using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Server.MirObjects.Items;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// ADR-0013 recorded one thing it did not test: the *projection* — how a window turns the
    /// player's state into the record it draws. The seam was tested, but the builders were called
    /// hard to reach because they need a search with listings, a mailbox with letters, and a partner
    /// who is online. They are not hard to reach: these tests run against the server's own world
    /// context, so auctions, letters, characters and players can be put in it. These cases pin what
    /// the builders make of that state. See docs/adr/0013-views-are-pushed.md.
    /// </summary>
    [Collection("Envir")]
    public class ViewProjectionTests
    {
        private static UserItem Item(string name, ItemType type)
        {
            return new UserItem(new ItemInfo { Name = name, Type = type, Weight = 1 });
        }

        private static AuctionInfo Listed(TestPlayer seller, UserItem item, uint price)
        {
            var auction = new AuctionInfo(seller.Info, item, price, MarketItemType.Consign);

            Envir.Main.AddAuction(auction);

            return auction;
        }

        private static TestPlayer BuyerAtMerchant()
        {
            var buyer = Headless.Player(1, "Buyer");

            Headless.AtNPC(buyer, NPCScript.MarketKey);

            return buyer;
        }

        private static void DropAll(List<AuctionInfo> listings)
        {
            foreach (var listing in listings) Envir.Main.RemoveAuction(listing);
        }

        [Fact]
        public void TheMarketWindowIsTheFirstPageAndCountsThePages()
        {
            var buyer = BuyerAtMerchant();
            var seller = Headless.Player(2, "Seller");
            var listings = new List<AuctionInfo>();

            try
            {
                for (var i = 0; i < 25; i++)
                    listings.Add(Listed(seller, Item("Potion", ItemType.Potion), 1_000));

                buyer.GetMarket("", ItemType.Nothing);

                var window = Assert.Single(buyer.Packets.OfType<S.NPCMarket>());

                // One page of ten, however many matched; the count of pages is for the client to page with.
                Assert.Equal(10, window.Listings.Count);
                Assert.Equal((buyer.Search.Count - 1) / 10 + 1, window.Pages);
                Assert.False(window.UserMode);

                // The window lists the search in the search's own order, first page only.
                Assert.Equal(
                    buyer.Search.Take(10).Select(listing => listing.AuctionID),
                    window.Listings.Select(listing => listing.AuctionID));

                Assert.All(window.Listings, listing => Assert.Equal("Seller", listing.Seller));
                Assert.All(window.Listings, listing => Assert.Equal(1_000u, listing.Price));
            }
            finally
            {
                DropAll(listings);
            }
        }

        [Fact]
        public void TheNextMarketPageStartsWhereTheFirstOneEnded()
        {
            var buyer = BuyerAtMerchant();
            var seller = Headless.Player(2, "Seller");
            var listings = new List<AuctionInfo>();

            try
            {
                for (var i = 0; i < 12; i++)
                    listings.Add(Listed(seller, Item("Potion", ItemType.Potion), 1_000));

                buyer.GetMarket("", ItemType.Nothing);
                buyer.MarketPage(1);

                var page = Assert.Single(buyer.Packets.OfType<S.NPCMarketPage>());

                Assert.Equal(
                    buyer.Search.Skip(10).Take(2).Select(listing => listing.AuctionID),
                    page.Listings.Select(listing => listing.AuctionID));
            }
            finally
            {
                DropAll(listings);
            }
        }

        [Fact]
        public void ASearchKeepsOnlyWhatTheFilterAskedFor()
        {
            var buyer = BuyerAtMerchant();
            var seller = Headless.Player(2, "Seller");
            var listings = new List<AuctionInfo>();

            try
            {
                var potion = Listed(seller, Item("Potion", ItemType.Potion), 500);
                Listed(seller, Item("Sword", ItemType.Weapon), 700);

                buyer.GetMarket("Potion", ItemType.Potion);

                var window = Assert.Single(buyer.Packets.OfType<S.NPCMarket>());
                var listing = Assert.Single(window.Listings);

                Assert.Equal(potion.AuctionID, listing.AuctionID);
                Assert.Same(potion.Item, listing.Item);
            }
            finally
            {
                DropAll(listings);
            }
        }

        private static MailInfo Letter(string sender, string message, uint gold = 0, params UserItem[] items)
        {
            var letter = new MailInfo(0)
            {
                Sender = sender,
                Message = message,
                Gold = gold,
                DateSent = Envir.Main.Now
            };

            letter.Items.AddRange(items);

            return letter;
        }

        [Fact]
        public void TheMailboxIsTheNewestLettersThatFit()
        {
            var player = Headless.Player(1, "Reader");
            var item = Item("Sword", ItemType.Weapon);

            var oldest = Letter("A", "oldest");
            var middle = Letter("B", "middle", 100, item);
            var newest = Letter("C", "newest");
            newest.Collected = true;
            newest.DateOpened = Envir.Main.Now;

            player.Info.Mail = new List<MailInfo> { oldest, middle, newest };
            player.NewMail = true;

            var capacity = Settings.MailCapacity;
            Settings.MailCapacity = 2;

            try
            {
                player.GetMail();
            }
            finally
            {
                Settings.MailCapacity = capacity;
            }

            var mailbox = Assert.Single(player.Packets.OfType<S.ReceiveMail>());

            // The window is the tail of the box, in the box's order: the oldest letter no longer fits.
            Assert.Equal(new[] { middle.MailID, newest.MailID }, mailbox.Mail.Select(mail => mail.MailID));

            var carried = mailbox.Mail[0];
            Assert.Equal("B", carried.SenderName);
            Assert.Equal(100u, carried.Gold);
            Assert.Same(item, Assert.Single(carried.Items));
            Assert.False(carried.Opened);

            var collected = mailbox.Mail[1];
            Assert.Equal("C", collected.SenderName);
            Assert.True(collected.Opened);
            Assert.True(collected.Collected);

            // The screen has the box now, so the flag that asks for it is cleared.
            Assert.False(player.NewMail);
        }

        [Fact]
        public void TheLoverLineSaysNobodyWithTheStringsEmpty()
        {
            var player = Headless.Player(1, "Single");
            var date = new DateTime(2026, 1, 2, 3, 4, 5);

            player.Info.Married = 0;
            player.Info.MarriedDate = date;

            player.GetRelationship(false);

            var line = Assert.Single(player.Packets.OfType<S.LoverUpdate>());

            // Empty name and map are the client's word for "nobody", not a sentinel value.
            Assert.Equal("", line.Name);
            Assert.Equal("", line.MapName);
            Assert.Equal(date, line.Date);
            Assert.Equal((short)0, line.MarriedDays);
        }

        [Fact]
        public void TheLoverLineNamesTheMapOnlyWhileTheLoverIsOnline()
        {
            var player = Headless.Player(1, "Married");
            var spouse = Headless.Player(7, "Spouse");
            var marriedDate = Envir.Main.Now.AddDays(-5).AddHours(-1);

            using var known = Headless.Known(spouse.Info);

            player.Info.Married = spouse.Info.Index;
            player.Info.MarriedDate = marriedDate;

            player.GetRelationship(false);

            using var arena = Headless.Arena(player, spouse);

            spouse.CurrentMap.Info.Title = "Bichon";

            player.GetRelationship(false);

            var updates = player.Packets.OfType<S.LoverUpdate>().ToList();

            Assert.Equal(2, updates.Count);

            // Offline: the name is known but the map is not.
            Assert.Equal("Spouse", updates[0].Name);
            Assert.Equal("", updates[0].MapName);
            Assert.Equal((short)5, updates[0].MarriedDays);

            // Online: the map title is the third shape of the same record.
            Assert.Equal("Spouse", updates[1].Name);
            Assert.Equal("Bichon", updates[1].MapName);
            Assert.Equal((short)5, updates[1].MarriedDays);
        }

        [Fact]
        public void TheMentorLineReportsWhetherTheMentorIsOnline()
        {
            var player = Headless.Player(1, "Student");
            var mentor = Headless.Player(9, "Mentor");

            player.Info.Mentor = mentor.Info.Index;
            player.Info.MentorExp = 456;

            using var known = Headless.Known(mentor.Info);

            player.GetMentor(false);

            using var arena = Headless.Arena(player, mentor);

            player.GetMentor(false);

            var updates = player.Packets.OfType<S.MentorUpdate>().ToList();

            Assert.Equal(2, updates.Count);

            Assert.Equal("Mentor", updates[0].Name);
            Assert.Equal((ushort)50, updates[0].Level);
            Assert.False(updates[0].Online);
            Assert.Equal(456, updates[0].MenteeEXP);

            Assert.True(updates[1].Online);
        }
    }
}
