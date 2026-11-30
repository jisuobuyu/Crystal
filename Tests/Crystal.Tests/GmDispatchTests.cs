using Server;
using Server.MirEnvir;
using Server.MirObjects;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The <c>@</c> commands a player can type in chat. They used to be the last place
    /// <c>PlayerObject</c> built packets; each answer now goes through the seams it belongs to, so
    /// these tests read the same wire packets the client would have drawn, from the command entry
    /// point rather than from the seam.
    /// </summary>
    [Collection("Envir")]
    public class GmDispatchTests
    {
        [Fact]
        public void BuyingAnInventoryExpansionChargesGoldAndWidensTheBag()
        {
            var player = Headless.Player(1, "Buyer");
            player.Account.Gold = 2_000_000;

            var before = player.Info.Inventory.Length;

            player.Chat("@ADDINVENTORY");

            var spent = Assert.Single(player.Packets.OfType<S.LoseGold>());
            Assert.Equal(1_000_000u, spent.Gold);

            var resized = Assert.Single(player.Packets.OfType<S.ResizeInventory>());
            Assert.Equal(player.Info.Inventory.Length, resized.Size);
            Assert.True(resized.Size > before, "the bag did not get wider");

            Assert.Equal(1_000_000u, player.Account.Gold);
            Assert.Contains(player.Chats, line => line.Contains("Inventory"));
        }

        [Fact]
        public void BuyingAStorageExpansionChargesGoldAndSaysWhenItRunsOut()
        {
            var player = Headless.Player(1, "Buyer");
            player.Account.Gold = 2_000_000;

            player.Chat("@ADDSTORAGE");

            Assert.Equal(1_000_000u, Assert.Single(player.Packets.OfType<S.LoseGold>()).Gold);

            var resized = Assert.Single(player.Packets.OfType<S.ResizeStorage>());
            Assert.Equal(player.Account.Storage.Length, resized.Size);
            Assert.True(resized.HasExpandedStorage);
            Assert.True(resized.ExpiryTime > Envir.Main.Now, "the expansion expired before it was bought");

            Assert.Equal(1_000_000u, player.Account.Gold);
        }

        /// <summary>
        /// An announcement is a line of chat that goes to everybody online, which is the one view in
        /// the game whose recipient set is the whole world.
        /// </summary>
        [Fact]
        public void AnAnnouncementReachesEverybodyOnline()
        {
            var speaker = Headless.Player(1, "Speaker");
            var listener = Headless.Player(2, "Listener");

            using (Headless.Arena(speaker, listener))
            {
                speaker.IsGM = true;
                speaker.Chat("@!maintenance in five minutes");

                var heardBySpeaker = Assert.Single(speaker.Packets.OfType<S.Chat>());
                var heardByListener = Assert.Single(listener.Packets.OfType<S.Chat>());

                Assert.Equal(ChatType.Announcement, heardBySpeaker.Type);
                Assert.Equal(heardBySpeaker.Message, heardByListener.Message);
                Assert.Contains("maintenance in five minutes", heardByListener.Message);
            }
        }

        /// <summary>Somebody who is not a GM cannot announce, and nobody hears anything.</summary>
        [Fact]
        public void AnAnnouncementFromSomebodyWithoutTheMarkIsIgnored()
        {
            var speaker = Headless.Player(1, "Speaker");
            var listener = Headless.Player(2, "Listener");

            using (Headless.Arena(speaker, listener))
            {
                speaker.Chat("@!maintenance in five minutes");

                Assert.Empty(listener.Packets.OfType<S.Chat>());
            }
        }
    }
}
