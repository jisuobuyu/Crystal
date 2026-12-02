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

        /// <summary>
        /// The cell an item left and the cell one arrived in are two packets, not one "bag changed"
        /// event: the client drops by id and draws by value. The gained item is the copy taken before
        /// the real one is merged, so the cell draws the figure the item arrived with.
        /// </summary>
        [Fact]
        public void AnItemLeavingAndAnItemArrivingAreDifferentPackets()
        {
            var actor = Headless.Player();

            var left = Item();
            left.UniqueID = 11;
            left.Count = 3;

            var arrived = Item();
            arrived.UniqueID = 12;

            ItemEffectPresenter.Apply(ItemEffect.ItemDeleted(actor, left, 1));
            ItemEffectPresenter.Apply(ItemEffect.Gained(actor, arrived));

            var deleted = Assert.Single(actor.Packets.OfType<S.DeleteItem>());
            Assert.Equal(11ul, deleted.UniqueID);
            Assert.Equal((ushort)1, deleted.Count);

            Assert.Equal(12ul, Assert.Single(actor.Packets.OfType<S.GainedItem>()).Item.UniqueID);
        }

        /// <summary>
        /// A durability put back is the repair packet without the sentence <c>Repaired</c> says: the
        /// object model said nothing at these sites, and a packet move must not add a chat line.
        /// </summary>
        [Fact]
        public void ARestoredDurabilityIsTheRepairPacketWithoutASentence()
        {
            var actor = Headless.Player();

            var item = Item();
            item.UniqueID = 21;
            item.MaxDura = 5000;
            item.CurrentDura = 2500;

            ItemEffectPresenter.Apply(ItemEffect.DurabilityRestored(actor, item));

            var repaired = Assert.Single(actor.Packets.OfType<S.ItemRepaired>());
            Assert.Equal(21ul, repaired.UniqueID);
            Assert.Equal((ushort)5000, repaired.MaxDura);
            Assert.Equal((ushort)2500, repaired.CurrentDura);

            Assert.Empty(actor.Chats);
        }
        /// <summary>Gold leaving or entering the purse is its own line, on the same seam as items.</summary>
        [Fact]
        public void GoldLeavingThePurseIsItsOwnPacket()
        {
            var actor = Headless.Player();

            ItemEffectPresenter.Apply(ItemEffect.GoldSpent(actor, 40));

            Assert.Equal(40u, Assert.Single(actor.Packets.OfType<S.LoseGold>()).Gold);
        }

        /// <summary>The hero's spawn state is an effect rather than a window: it says what happened.</summary>
        [Fact]
        public void AHeroSpawnStateChangeCarriesTheState()
        {
            var actor = Headless.Player();

            ItemEffectPresenter.Apply(ItemEffect.HeroSpawnState(actor, HeroSpawnState.Dead));

            Assert.Equal(HeroSpawnState.Dead, Assert.Single(actor.Packets.OfType<S.UpdateHeroSpawnState>()).State);
        }

        /// <summary>
        /// The durability figure the tick sends: the item's current value only. It is not the shop's
        /// repair echo, which also carries the maximum.
        /// </summary>
        [Fact]
        public void OneDurabilityFigureIsItsOwnPacket()
        {
            var actor = Headless.Player();
            var item = Item();
            item.UniqueID = 31;
            item.CurrentDura = 900;
            item.MaxDura = 5_000;

            ItemEffectPresenter.Apply(ItemEffect.DurabilityChanged(actor, item));

            var packet = Assert.Single(actor.Packets.OfType<S.DuraChanged>());
            Assert.Equal(31ul, packet.UniqueID);
            Assert.Equal((ushort)900, packet.CurrentDura);
        }

        /// <summary>
        /// The receipt of a use request: the client unlocks the cell it locked and draws the item one
        /// shorter. The hero path asks the presenter for the value because it has an internal caller.
        /// </summary>
        [Fact]
        public void AUseReceiptCarriesTheRequestAndTheVerdict()
        {
            var ok = Assert.IsType<S.UseItem>(ItemEffectPresenter.ItemUsed(40, MirGridType.HeroInventory, true));
            Assert.Equal(40ul, ok.UniqueID);
            Assert.Equal(MirGridType.HeroInventory, ok.Grid);
            Assert.True(ok.Success);

            Assert.False(Assert.IsType<S.UseItem>(ItemEffectPresenter.ItemUsed(40, MirGridType.HeroInventory, false)).Success);
        }

    }
}
