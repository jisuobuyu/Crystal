using Server.MirNetwork;
using Server.MirObjects.Items;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// Accepting a trade invitation: the first two-sided flow through the recipient dimension. Both
    /// players are told the trade started, and each is told the name of the *other* — which is the
    /// packet that forced <c>ItemEffect.Counterpart</c> to exist.
    /// </summary>
    [Collection("Envir")]
    public class TradeReplyTests
    {
        private static (TestPlayer actor, TestPlayer invited) Invitation()
        {
            var actor = Headless.Player(1, "Inviter");
            var invited = Headless.Player(2, "Invited");

            actor.TradeInvitation = invited;

            return (actor, invited);
        }

        [Fact]
        public void AcceptingTellsBothSidesAndEachGetsTheOtherName()
        {
            var (actor, invited) = Invitation();

            var result = actor.TradeReply(true);

            Assert.True(result.Success);

            // Without the presenter nothing is sent: the domain reports, the adapter talks.
            Assert.Empty(actor.Packets);
            Assert.Empty(invited.Packets);

            ItemEffectPresenter.Apply(actor, result);

            var mine = Assert.IsType<S.TradeAccept>(Assert.Single(actor.Packets));
            var theirs = Assert.IsType<S.TradeAccept>(Assert.Single(invited.Packets));

            Assert.Equal("Invited", mine.Name);
            Assert.Equal("Inviter", theirs.Name);
        }

        [Fact]
        public void AcceptingPairsThemUpAndClearsTheInvitation()
        {
            var (actor, invited) = Invitation();

            var result = actor.TradeReply(true);
            ItemEffectPresenter.Apply(actor, result);

            Assert.Same(invited, actor.TradePartner);
            Assert.Same(actor, invited.TradePartner);
            Assert.Null(actor.TradeInvitation);
        }

        /// <summary>The refusal is a chat to the inviter, and it keeps the system chat type.</summary>
        [Fact]
        public void DecliningTellsTheInviterAndPairsNobody()
        {
            var (actor, invited) = Invitation();

            var result = actor.TradeReply(false);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.TradeDeclined, result.Reason);

            ItemEffectPresenter.Apply(actor, result);

            Assert.Single(invited.Chats);
            Assert.Empty(invited.Packets);
            Assert.Empty(actor.Chats);
            Assert.Null(actor.TradeInvitation);
            Assert.Null(actor.TradePartner);
        }

        [Fact]
        public void ThereIsNothingToAcceptWithoutAnInvitation()
        {
            var actor = Headless.Player(1, "Inviter");

            var result = actor.TradeReply(true);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.NoTradeInvitation, result.Reason);
            Assert.Empty(actor.Packets);
            Assert.Empty(actor.Chats);
        }

        [Fact]
        public void AnActorAlreadyTradingCannotAcceptAnother()
        {
            var (actor, invited) = Invitation();
            actor.TradePartner = Headless.Player(3, "SomeoneElse");

            var result = actor.TradeReply(true);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.AlreadyTrading, result.Reason);
            Assert.Single(actor.Chats);
            Assert.Empty(invited.Packets);
            Assert.Empty(invited.Chats);
        }

        [Fact]
        public void AnInvitationFromSomeoneAlreadyTradingIsRefused()
        {
            var (actor, invited) = Invitation();
            invited.TradePartner = Headless.Player(3, "SomeoneElse");

            var result = actor.TradeReply(true);

            Assert.False(result.Success);
            Assert.Equal(ItemActionReason.PartnerAlreadyTrading, result.Reason);
            // The chat names the invitee, but the text comes from the localization map, which is not
            // loaded here — so the assertion is that the actor is told, not what the sentence says.
            Assert.Single(actor.Chats);
            Assert.Empty(invited.Packets);
        }
    }
}
