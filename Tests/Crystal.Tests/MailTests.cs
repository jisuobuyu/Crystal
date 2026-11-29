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
    /// Posting a parcel: the stamp is spent, the items leave the bag, the fee and the gift are paid,
    /// and the mail lands in the recipient's box. The sender is told which of those happened.
    /// </summary>
    [Collection("Envir")]
    public class MailTests
    {
        private static UserItem Item(ulong id)
        {
            return new UserItem(new ItemInfo { Name = "Test", StackSize = 100, Type = ItemType.Potion, Weight = 1 })
            { UniqueID = id, Count = 1 };
        }

        private static UserItem Stamp(ulong id, ushort count = 1)
        {
            return new UserItem(new ItemInfo { Name = "Stamp", StackSize = 10, Type = ItemType.Nothing, Shape = 1, Weight = 0 })
            { UniqueID = id, Count = count };
        }

        private static TestPlayer SenderAtPostbox(out TestPlayer recipient)
        {
            var sender = Headless.Player(1, "Sender");
            recipient = Headless.Player(2, "Recipient");

            sender.Account.Gold = 5_000;

            return sender;
        }

        private static ulong[] Parcel(UserItem item)
        {
            return new ulong[] { item.UniqueID, 0, 0, 0, 0 };
        }

        /// <summary>
        /// The connection's handler, minus the socket: apply the effects, then answer the sender with
        /// the one reply this flow has. A silent refusal answers nothing at all.
        /// </summary>
        private static OperationResult Post(TestPlayer sender, string name, string message, uint gold, ulong[] items, bool stamped)
        {
            var result = sender.SendMail(name, message, gold, items, stamped);

            ItemEffectPresenter.Apply(sender, result);

            if (!result.Silent)
                sender.Enqueue(new S.MailSent { Result = (sbyte)(result.Success ? 1 : -1) });

            return result;
        }

        [Fact]
        public void APostedParcelTakesTheStampAndTheItemAndLandsInTheBox()
        {
            var sender = SenderAtPostbox(out var recipient);
            var stamp = Stamp(10, 3);
            var gift = Item(7);
            sender.Info.Inventory[0] = stamp;
            sender.Info.Inventory[1] = gift;

            using var known = Headless.Known(recipient.Info);

            var result = Post(sender, "Recipient", "hello", 0, Parcel(gift), true);
            Assert.True(result.Success);

            // One stamp comes off a stack of three, and the screen is told about one, not three.
            Assert.Equal((ushort)2, sender.Info.Inventory[0].Count);
            Assert.Null(sender.Info.Inventory[1]);

            // A stamp pays for the postage.
            Assert.Equal(5_000u, sender.Account.Gold);

            Assert.Equal(1, Assert.Single(sender.Packets.OfType<S.MailSent>()).Result);

            var deleted = sender.Packets.OfType<S.DeleteItem>().ToList();
            Assert.Equal(2, deleted.Count);
            Assert.Contains(deleted, echo => echo.UniqueID == stamp.UniqueID && echo.Count == 1);
            Assert.Contains(deleted, echo => echo.UniqueID == gift.UniqueID && echo.Count == 1);

            var mail = Assert.Single(recipient.Info.Mail);
            Assert.Same(gift, Assert.Single(mail.Items));
            Assert.Equal("Sender", mail.Sender);
        }

        [Fact]
        public void PostedGoldIsPaidForByTheSenderAlongWithTheFee()
        {
            var sender = SenderAtPostbox(out var recipient);
            var gift = Item(7);
            sender.Info.Inventory[0] = gift;

            using var known = Headless.Known(recipient.Info);

            var result = Post(sender, "Recipient", "hello", 1_000, Parcel(gift), false);

            Assert.True(result.Success);

            // 1000 gifted plus 100 for the first thousand (the item's price is zero, so no insurance).
            Assert.Equal(5_000u - 1_100u, sender.Account.Gold);
            Assert.Equal(1_100u, Assert.Single(sender.Packets.OfType<S.LoseGold>()).Gold);

            var mail = Assert.Single(recipient.Info.Mail);
            Assert.Equal(1_000u, mail.Gold);
        }

        [Fact]
        public void AParcelWithTheWrongNumberOfSlotsIsRefused()
        {
            var sender = SenderAtPostbox(out var recipient);
            var gift = Item(7);
            sender.Info.Inventory[0] = gift;

            using var known = Headless.Known(recipient.Info);

            var result = Post(sender, "Recipient", "hello", 0, new ulong[] { gift.UniqueID, 0, 0, 0 }, false);
            Assert.Equal(ItemActionReason.InvalidParcel, result.Reason);

            Assert.Equal(-1, Assert.Single(sender.Packets.OfType<S.MailSent>()).Result);
            Assert.Same(gift, sender.Info.Inventory[0]);
            Assert.Empty(recipient.Info.Mail);
        }

        [Fact]
        public void AnItemThatCannotBePostedIsRefusedAndSaysWhy()
        {
            var sender = SenderAtPostbox(out var recipient);
            var gift = Item(7);
            gift.Info.Bind = BindMode.NoMail;
            sender.Info.Inventory[0] = gift;

            using var known = Headless.Known(recipient.Info);

            var result = Post(sender, "Recipient", "hello", 0, Parcel(gift), false);
            Assert.Equal(ItemActionReason.MailRestricted, result.Reason);


            Assert.Equal(-1, Assert.Single(sender.Packets.OfType<S.MailSent>()).Result);
            Assert.Same(gift, sender.Info.Inventory[0]);
            Assert.Single(sender.Chats);
            Assert.Empty(recipient.Info.Mail);
        }

        [Fact]
        public void PostingMoreGoldThanTheSenderHasIsRefused()
        {
            var sender = SenderAtPostbox(out var recipient);
            sender.Account.Gold = 500;
            var gift = Item(7);
            sender.Info.Inventory[0] = gift;

            using var known = Headless.Known(recipient.Info);

            var result = Post(sender, "Recipient", "hello", 1_000, Parcel(gift), false);

            Assert.Equal(ItemActionReason.NotEnoughGold, result.Reason);
            Assert.Equal(-1, Assert.Single(sender.Packets.OfType<S.MailSent>()).Result);
            Assert.Same(gift, sender.Info.Inventory[0]);
            Assert.Equal(500u, sender.Account.Gold);
        }

        [Fact]
        public void StampingAParcelWithoutAStampIsRefused()
        {
            var sender = SenderAtPostbox(out var recipient);
            var gift = Item(7);
            sender.Info.Inventory[0] = gift;

            using var known = Headless.Known(recipient.Info);

            var result = Post(sender, "Recipient", "hello", 0, Parcel(gift), true);

            Assert.Equal(ItemActionReason.NoMailStamp, result.Reason);
            Assert.Equal(-1, Assert.Single(sender.Packets.OfType<S.MailSent>()).Result);
            Assert.Same(gift, sender.Info.Inventory[0]);
        }

        /// <summary>An unknown recipient is answered by chat alone; nothing is sent back.</summary>
        [Fact]
        public void PostingToANameNobodyHasSaysNothingButTheChat()        {
            var sender = SenderAtPostbox(out var recipient);
            var gift = Item(7);
            sender.Info.Inventory[0] = gift;

            using var known = Headless.Known(recipient.Info);

            var result = Post(sender, "Nobody", "hello", 0, Parcel(gift), false);

            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.NoSuchRecipient, result.Reason);

            Assert.Empty(sender.Packets);
            Assert.Single(sender.Chats);
            Assert.Same(gift, sender.Info.Inventory[0]);
        }

        private static MailInfo ParcelInBox(TestPlayer player, ulong mailID, uint gold = 0, UserItem item = null)
        {
            var mail = new MailInfo(player.Info.Index)
            {
                MailID = mailID,
                Sender = "Sender",
                Message = "hello",
                Collected = true,
                Gold = gold,
                Items = item == null ? new List<UserItem>() : new List<UserItem> { item }
            };

            player.Info.Mail.Add(mail);

            return mail;
        }

        /// <summary>The connection's handler for a collection, minus the socket.</summary>
        private static OperationResult Collect(TestPlayer player, ulong mailID)
        {
            var result = player.CollectMail(mailID);

            if (!result.Silent)
                player.Enqueue(new S.ParcelCollected { Result = (sbyte)(result.Success ? 1 : -1) });

            return result;
        }

        [Fact]
        public void CollectingAParcelTakesTheGoldAndTheItems()
        {
            var player = Headless.Player(1, "Recipient");
            player.Account.Gold = 0;

            var gift = Item(7);
            var mail = ParcelInBox(player, 1, gold: 250, item: gift);

            var result = Collect(player, mail.MailID);

            Assert.True(result.Success);
            Assert.Equal(250u, player.Account.Gold);
            Assert.Contains(gift, player.Info.Inventory);
            Assert.Empty(mail.Items);
            Assert.Equal(0u, mail.Gold);
            Assert.Equal(1, Assert.Single(player.Packets.OfType<S.ParcelCollected>()).Result);
        }

        /// <summary>Mail that is still with the post office is not collectable, and says so by chat.</summary>
        [Fact]
        public void CollectingMailStillAtThePostOfficeIsRefused()
        {
            var player = Headless.Player(1, "Recipient");
            var mail = ParcelInBox(player, 1, gold: 250);
            mail.Collected = false;

            var result = Collect(player, mail.MailID);

            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.MailNotCollected, result.Reason);
            Assert.Equal(250u, mail.Gold);
            Assert.Empty(player.Packets.OfType<S.ParcelCollected>());
            Assert.Single(player.Chats);
        }

        [Fact]
        public void CollectingIntoAFullBagIsRefused()
        {
            var player = Headless.Player(1, "Recipient");
            var mail = ParcelInBox(player, 1, item: Item(7));

            for (int i = 0; i < player.Info.Inventory.Length; i++)
                player.Info.Inventory[i] = Item((ulong)i + 100);

            var result = Collect(player, mail.MailID);

            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.NoBagSpace, result.Reason);
            Assert.Single(mail.Items);
            Assert.Empty(player.Packets.OfType<S.ParcelCollected>());
        }

        [Fact]
        public void CollectingAMailThatIsNotThereSaysNothing()
        {
            var player = Headless.Player(1, "Recipient");

            var result = Collect(player, 99);

            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.ItemNotFound, result.Reason);
            Assert.Empty(player.Packets);
            Assert.Empty(player.Chats);
        }
    }
}
