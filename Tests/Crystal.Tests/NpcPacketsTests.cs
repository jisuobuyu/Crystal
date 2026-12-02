using System.Drawing;
using Server.MirNetwork;
using Server.MirObjects;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The packets an NPC script uses to talk to one client: its panels, the input box, a page of
    /// dialogue, the two commands it can issue and the NPC's own portrait update. `NpcPackets` is the
    /// only place they are named (docs/adr/0015).
    /// </summary>
    [Collection("Envir")]
    public class NpcPacketsTests
    {
        [Fact]
        public void APanelWithNoFiguresIsJustItself()
        {
            Assert.IsType<S.NPCSell>(NpcPackets.Sell());
            Assert.IsType<S.NPCStorage>(NpcPackets.Storage());
            Assert.IsType<S.NPCConsign>(NpcPackets.Consign());
            Assert.IsType<S.NPCAwakening>(NpcPackets.Awakening());
            Assert.IsType<S.NPCDisassemble>(NpcPackets.Disassemble());
            Assert.IsType<S.NPCDowngrade>(NpcPackets.Downgrade());
            Assert.IsType<S.NPCReset>(NpcPackets.Reset());
            Assert.IsType<S.NPCCheckRefine>(NpcPackets.CheckRefine());
            Assert.IsType<S.GuildNameRequest>(NpcPackets.GuildNameRequest());
            Assert.IsType<S.GuildRequestWar>(NpcPackets.GuildRequestWar());
            Assert.IsType<S.MailSendRequest>(NpcPackets.MailSendRequest());
        }

        /// <summary>The refine panel's two figures: the charge and whether a job is already on the table.</summary>
        [Fact]
        public void TheRefinePanelCarriesItsChargeAndWhetherItIsBusy()
        {
            var busy = Assert.IsType<S.NPCRefine>(NpcPackets.Refine(0.5f, true));
            Assert.Equal(0.5f, busy.Rate);
            Assert.True(busy.Refining);

            Assert.False(Assert.IsType<S.NPCRefine>(NpcPackets.Refine(0.25f, false)).Refining);

            Assert.Equal(0.75f, Assert.IsType<S.NPCRepair>(NpcPackets.Repair(0.75f)).Rate);
            Assert.Equal(0.125f, Assert.IsType<S.NPCSRepair>(NpcPackets.SRepair(0.125f)).Rate);
            Assert.Equal(0.5f, Assert.IsType<S.NPCReplaceWedRing>(NpcPackets.ReplaceWeddingRing(0.5f)).Rate);
        }

        /// <summary>The pearl merchant's panel is the one that carries a stock list.</summary>
        [Fact]
        public void ThePearlShopCarriesItsStock()
        {
            var stock = new List<UserItem>();

            var packet = Assert.IsType<S.NPCPearlGoods>(NpcPackets.PearlGoods(stock, 0.8f, PanelType.Buy));

            Assert.Same(stock, packet.List);
            Assert.Equal(0.8f, packet.Rate);
            Assert.Equal(PanelType.Buy, packet.Type);
        }

        [Fact]
        public void TheInputBoxAndThePageCarryTheirText()
        {
            var input = Assert.IsType<S.NPCRequestInput>(NpcPackets.RequestInput(7, "[@@main]"));
            Assert.Equal(7u, input.NPCID);
            Assert.Equal("[@@main]", input.PageName);

            var page = new List<string> { "one", "two" };
            Assert.Same(page, Assert.IsType<S.NPCResponse>(NpcPackets.Response(page)).Page);
        }

        [Fact]
        public void TheTwoClientCommandsCarryTheirTarget()
        {
            Assert.Equal("https://example.test/", Assert.IsType<S.OpenBrowser>(NpcPackets.OpenBrowser("https://example.test/")).Url);
            Assert.Equal(42, Assert.IsType<S.PlaySound>(NpcPackets.PlaySound(42)).Sound);
        }

        [Fact]
        public void TheAnswersCarryTheirFigures()
        {
            Assert.True(Assert.IsType<S.CraftItem>(NpcPackets.CraftItem(true)).Success);
            Assert.False(Assert.IsType<S.CraftItem>(NpcPackets.CraftItem(false)).Success);
            Assert.Equal((sbyte)-1, Assert.IsType<S.ParcelCollected>(NpcPackets.ParcelCollected(-1)).Result);

            var classes = new[] { true, false, true };
            Assert.Same(classes, Assert.IsType<S.HeroCreateRequest>(NpcPackets.HeroCreateRequest(classes)).CanCreateClass);
        }

        [Fact]
        public void TheNpcPortraitUpdateNamesTheBodyAndItsImage()
        {
            var packet = Assert.IsType<S.NPCImageUpdate>(NpcPackets.ImageUpdate(9, 12, Color.Gold));

            Assert.Equal(9u, packet.ObjectID);
            Assert.Equal((ushort)12, packet.Image);
            Assert.Equal(Color.Gold, packet.Colour);
        }

        /// <summary>The dice dialog says which roll, where to continue, and what came up.</summary>
        [Fact]
        public void TheDiceRollCarriesItsPageAndNumber()
        {
            var packet = Assert.IsType<S.Roll>(NpcPackets.Roll(1, "[@@yut]", 5, true));

            Assert.Equal(1, packet.Type);
            Assert.Equal("[@@yut]", packet.Page);
            Assert.Equal(5, packet.Result);
            Assert.True(packet.AutoRoll);
        }

    }
}
