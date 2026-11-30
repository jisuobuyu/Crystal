using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects.Items;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The routing half of the packet seam: an effect goes to the player who asked for the operation
    /// unless it names someone else. That is the behaviour a two-sided flow can get wrong, and the
    /// reason ADR-0010 exists.
    /// </summary>
    [Collection("Envir")]
    public class ItemEffectPresenterTests
    {
        private static UserItem Item() => new(new ItemInfo { Name = "Test", StackSize = 1, Type = ItemType.Weapon });

        private static ItemEffect For(TestPlayer recipient)
        {
            return new ItemEffect { Kind = ItemEffectKind.Refreshed, Item = Item(), Recipient = recipient };
        }

        [Fact]
        public void AnEffectWithNoRecipientGoesToTheActor()
        {
            var actor = Headless.Player();
            var other = Headless.Player(2, "Other");

            ItemEffectPresenter.Apply(actor, OperationResult.Ok(ItemEffect.Refreshed(Item())));

            Assert.Single(actor.Packets);
            Assert.IsType<S.RefreshItem>(actor.Packets[0]);
            Assert.Empty(other.Packets);
        }

        [Fact]
        public void AnEffectThatNamesSomeoneElseGoesToThemAndNotToTheActor()
        {
            var actor = Headless.Player();
            var other = Headless.Player(2, "Other");

            ItemEffectPresenter.Apply(actor, OperationResult.Ok(For(other)));

            Assert.Empty(actor.Packets);
            Assert.Single(other.Packets);
            Assert.IsType<S.RefreshItem>(other.Packets[0]);
        }

        [Fact]
        public void AHintThatNamesSomeoneElseIsSaidToThemAndNotToTheActor()
        {
            var actor = Headless.Player();
            var other = Headless.Player(2, "Other");

            ItemEffectPresenter.Apply(actor,
                OperationResult.Fail(ItemActionReason.NoTradePartner,
                    ItemEffect.HintTo(other, ServerTextKeys.PlayerRefusedTrade, "Someone")));

            Assert.Empty(actor.Chats);
            Assert.Single(other.Chats);
        }

        /// <summary>One result can tell both sides, and each side hears only its own part.</summary>
        [Fact]
        public void OneResultCanAddressBothSidesSeparately()
        {
            var actor = Headless.Player();
            var other = Headless.Player(2, "Other");

            ItemEffectPresenter.Apply(actor, OperationResult.Ok(
                ItemEffect.Refreshed(Item()),
                For(other)));

            Assert.Single(actor.Packets);
            Assert.Single(other.Packets);
        }

        [Fact]
        public void AnEmptyResultSendsNothing()
        {
            var actor = Headless.Player();

            ItemEffectPresenter.Apply(actor, OperationResult.Ok());

            Assert.Empty(actor.Packets);
            Assert.Empty(actor.Chats);
        }

        /// <summary>
        /// Credit moves on its own line, both ways: the game shop spends it and the game shop pays it.
        /// The two are separate kinds so a caller cannot confuse a gain with a loss.
        /// </summary>
        [Fact]
        public void CreditMovingEitherWayIsItsOwnPacket()
        {
            var actor = Headless.Player();

            ItemEffectPresenter.Apply(actor, OperationResult.Ok(
                ItemEffect.CreditSpent(actor, 40),
                ItemEffect.CreditGained(actor, 25)));

            Assert.Equal(40u, Assert.Single(actor.Packets.OfType<S.LoseCredit>()).Credit);
            Assert.Equal(25u, Assert.Single(actor.Packets.OfType<S.GainedCredit>()).Credit);
        }
    }
}
