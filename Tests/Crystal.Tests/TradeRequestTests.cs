using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using Server.MirObjects.Items;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// Asking somebody to trade: nine refusals that used to be a bare chat and a return, and one
    /// packet that goes to the other player. These cases pin the chat, the packet and the invitation
    /// before the method starts returning an outcome — then name the reason each refusal reports.
    /// </summary>
    [Collection("Envir")]
    public class TradeRequestTests
    {
        private static (TestPlayer asker, TestPlayer asked) Pair(bool allowsTrade = true)
        {
            var asker = Headless.Player(1, "Asker");
            var asked = Headless.Player(2, "Asked");

            asked.Info.AllowTrade = allowsTrade;

            return (asker, asked);
        }

        [Fact]
        public void AskingTellsTheOtherPlayerWhoIsAsking()
        {
            var (asker, asked) = Pair();

            using var world = Headless.Arena(asker, asked);

            var result = asker.TradeRequest();
            ItemEffectPresenter.Apply(asker, result);

            Assert.True(result.Success);
            Assert.Equal("Asker", Assert.Single(asked.Packets.OfType<S.TradeRequest>()).Name);
            Assert.Same(asker, asked.TradeInvitation);
            Assert.Empty(asker.Packets);
            Assert.Empty(asker.Chats);
        }

        [Fact]
        public void AskingSomebodyWhoTurnedTradingOffIsRefusedByChatAlone()
        {
            var (asker, asked) = Pair(allowsTrade: false);

            using var world = Headless.Arena(asker, asked);

            var result = asker.TradeRequest();
            ItemEffectPresenter.Apply(asker, result);

            Assert.Equal(ItemActionReason.TradeNotAllowed, result.Reason);
            Assert.Single(asker.Chats);
            Assert.Empty(asked.Packets);
            Assert.Null(asked.TradeInvitation);
            Assert.Empty(asked.Chats);
        }

        [Fact]
        public void AskingWhileAlreadyTradingIsRefusedBeforeLookingAround()
        {
            var (asker, asked) = Pair();
            asker.TradePartner = asked;

            using var world = Headless.Arena(asker, asked);

            var result = asker.TradeRequest();
            ItemEffectPresenter.Apply(asker, result);

            Assert.Equal(ItemActionReason.AlreadyTrading, result.Reason);
            Assert.Single(asker.Chats);
            Assert.Empty(asked.Packets);
            Assert.Null(asked.TradeInvitation);
        }

        [Fact]
        public void AskingSomebodyAlreadyTradingIsRefused()
        {
            var (asker, asked) = Pair();
            var third = Headless.Player(3, "Third");
            asked.TradePartner = third;

            using var world = Headless.Arena(asker, asked);

            var result = asker.TradeRequest();
            ItemEffectPresenter.Apply(asker, result);

            Assert.Equal(ItemActionReason.PartnerAlreadyTrading, result.Reason);
            Assert.Single(asker.Chats);
            Assert.Empty(asked.Packets);
            Assert.Null(asked.TradeInvitation);
        }

        [Fact]
        public void AskingSomebodyWhoIsAlreadyInvitedIsRefused()
        {
            var (asker, asked) = Pair();
            asked.TradeInvitation = Headless.Player(3, "Third");

            using var world = Headless.Arena(asker, asked);

            var result = asker.TradeRequest();
            ItemEffectPresenter.Apply(asker, result);

            Assert.Equal(ItemActionReason.TargetHasTradeInvitation, result.Reason);
            Assert.Single(asker.Chats);
            Assert.Empty(asked.Packets);
        }

        /// <summary>The delay is silent: no chat, no packet. Asking again too soon says nothing at all.</summary>
        [Fact]
        public void AskingTwiceInARowSaysNothingTheSecondTime()
        {
            var (asker, asked) = Pair();

            using var world = Headless.Arena(asker, asked);

            ItemEffectPresenter.Apply(asker, asker.TradeRequest());

            asker.Packets.Clear();
            asker.Chats.Clear();
            asked.Packets.Clear();

            var result = asker.TradeRequest();
            ItemEffectPresenter.Apply(asker, result);

            Assert.Equal(ItemActionReason.TradeCooldown, result.Reason);
            Assert.True(result.Silent);
            Assert.Empty(asked.Packets);
            Assert.Empty(asker.Packets);
            Assert.Empty(asker.Chats);
        }

        [Fact]
        public void AskingIntoAnEmptyCellIsToldToFaceSomebody()
        {
            var asker = Headless.Player(1, "Asker");

            using var world = Headless.Arena(asker);

            asker.Info.CurrentLocation = new(1, 1);
            asker.Info.Direction = MirDirection.Down;

            var result = asker.TradeRequest();
            ItemEffectPresenter.Apply(asker, result);

            Assert.Equal(ItemActionReason.NotFacingTradeTarget, result.Reason);
            Assert.Single(asker.Chats);
            Assert.Empty(asker.Packets);
        }
    }
}
