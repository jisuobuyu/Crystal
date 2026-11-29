using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using Server.MirObjects.Items;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// A wedding ring is re-sent to its owner the moment the marriage ends, because the binding mark
    /// on it changed. The two divorce routes each refresh both rings, and the item has to be drawn
    /// again on the screen it is worn on — not on the screen of whoever filed the divorce.
    /// </summary>
    [Collection("Envir")]
    public class WeddingRingRefreshTests
    {
        private static UserItem Ring(ulong id)
        {
            return new UserItem(new ItemInfo { Name = "Ring", Type = ItemType.Ring, Weight = 1 })
            { UniqueID = id };
        }

        private static void Wearing(TestPlayer player, UserItem ring)
        {
            player.Info.Equipment[(int)EquipmentSlot.RingL] = ring;
        }

        [Fact]
        public void AnNpcDivorceRefreshesBothRingsOnTheirOwnScreens()
        {
            var holder = Headless.Player(1, "Holder");
            var lover = Headless.Player(2, "Lover");

            Headless.Facing(holder, lover);

            var mine = Ring(7);
            var theirs = Ring(8);
            Wearing(holder, mine);
            Wearing(lover, theirs);
            mine.WeddingRing = 2;
            theirs.WeddingRing = 1;

            holder.Info.Married = lover.Info.Index;

            using var world = Headless.Arena(holder, lover);
            using var known = Headless.Known(holder.Info, lover.Info);

            holder.NPCDivorce();

            Assert.Equal(-1, mine.WeddingRing);
            Assert.Equal(-1, theirs.WeddingRing);
            Assert.Equal(0, holder.Info.Married);

            Assert.Same(mine, Assert.Single(holder.Packets.OfType<S.RefreshItem>()).Item);
            Assert.Same(theirs, Assert.Single(lover.Packets.OfType<S.RefreshItem>()).Item);
            Assert.Single(lover.Chats);
        }

        [Fact]
        public void AcceptingADivorceRefreshesBothRingsOnTheirOwnScreens()
        {
            var holder = Headless.Player(1, "Holder");
            var other = Headless.Player(2, "Other");

            Headless.Facing(holder, other);

            var mine = Ring(7);
            var theirs = Ring(8);
            Wearing(holder, mine);
            Wearing(other, theirs);
            mine.WeddingRing = 2;
            theirs.WeddingRing = 1;

            holder.Info.Married = other.Info.Index;
            other.Info.Married = holder.Info.Index;
            holder.DivorceProposal = other;

            using var known = Headless.Known(holder.Info, other.Info);

            holder.DivorceReply(true);

            Assert.Equal(-1, mine.WeddingRing);
            Assert.Equal(-1, theirs.WeddingRing);
            Assert.Null(holder.DivorceProposal);

            Assert.Same(mine, Assert.Single(holder.Packets.OfType<S.RefreshItem>()).Item);
            Assert.Same(theirs, Assert.Single(other.Packets.OfType<S.RefreshItem>()).Item);
            Assert.Single(holder.Chats);
            Assert.Single(other.Chats);
        }

        /// <summary>
        /// The death curse is the third one, and it cannot be driven from here: landing it needs a
        /// four-sided die and a full death. The arm it goes through is the same resend, so this
        /// covers the routing directly.
        /// </summary>
        [Fact]
        public void ARefreshSentToSomebodyElseReachesThem()
        {
            var victim = Headless.Player(1, "Victim");
            var killer = Headless.Player(2, "Killer");
            var weapon = Ring(9);

            ItemEffectPresenter.Apply(ItemEffect.RefreshedTo(killer, weapon));

            Assert.Same(weapon, Assert.Single(killer.Packets.OfType<S.RefreshItem>()).Item);
            Assert.Empty(victim.Packets);
        }
    }
}
