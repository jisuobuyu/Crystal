using System.Drawing;
using System.Runtime.CompilerServices;
using Server;
using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The four families left after the humanoid and monster records: an NPC, an item on the ground, a
    /// pile of gold, a spell effect and a piece of scenery. Each is one record and one factory, and the
    /// projections that are more than a copy — the stack count in a name, which location a spell is
    /// drawn at — stay on the object. See docs/adr/0014-getinfo-stays-a-value.md.
    /// </summary>
    [Collection("Envir")]
    public class WorldObjectInfoPacketTests
    {
        [Fact]
        public void EveryFieldOfTheNPCViewReachesThePacket()
        {
            var view = new NPCInfoView
            {
                ObjectID = 1u,
                Name = "Merchant",
                NameColour = Color.Cyan,
                Image = 5,
                Colour = Color.Red,
                Location = new Point(2, 3),
                Direction = MirDirection.Left,
                QuestIDs = new List<int> { 7, 9 },
            };

            var packet = ObjectInfoPackets.NPC(view);

            Assert.Equal(1u, packet.ObjectID);
            Assert.Equal("Merchant", packet.Name);
            Assert.Equal(Color.Cyan, packet.NameColour);
            Assert.Equal((ushort)5, packet.Image);
            Assert.Equal(Color.Red, packet.Colour);
            Assert.Equal(new Point(2, 3), packet.Location);
            Assert.Equal(MirDirection.Left, packet.Direction);
            Assert.Equal(new[] { 7, 9 }, packet.QuestIDs);
            Assert.NotEmpty(packet.GetPacketBytes());
        }

        [Fact]
        public void EveryFieldOfTheItemViewReachesThePacket()
        {
            var view = new GroundItemInfoView
            {
                ObjectID = 2u,
                Name = "Potion (3)",
                NameColour = Color.Lime,
                Location = new Point(4, 5),
                Image = 6,
            };

            var packet = ObjectInfoPackets.Item(view);

            Assert.Equal(2u, packet.ObjectID);
            Assert.Equal("Potion (3)", packet.Name);
            Assert.Equal(Color.Lime, packet.NameColour);
            Assert.Equal(new Point(4, 5), packet.Location);
            Assert.Equal((ushort)6, packet.Image);
            Assert.NotEmpty(packet.GetPacketBytes());
        }

        [Fact]
        public void EveryFieldOfTheGoldViewReachesThePacket()
        {
            var view = new GroundGoldInfoView
            {
                ObjectID = 3u,
                Gold = 250u,
                Location = new Point(6, 7),
            };

            var packet = ObjectInfoPackets.Gold(view);

            Assert.Equal(3u, packet.ObjectID);
            Assert.Equal(250u, packet.Gold);
            Assert.Equal(new Point(6, 7), packet.Location);
            Assert.NotEmpty(packet.GetPacketBytes());
        }

        [Fact]
        public void EveryFieldOfTheSpellViewReachesThePacket()
        {
            var view = new SpellInfoView
            {
                ObjectID = 4u,
                Location = new Point(8, 9),
                Spell = Spell.Blizzard,
                Direction = MirDirection.Down,
                Param = true,
            };

            var packet = ObjectInfoPackets.Spell(view);

            Assert.Equal(4u, packet.ObjectID);
            Assert.Equal(new Point(8, 9), packet.Location);
            Assert.Equal(Spell.Blizzard, packet.Spell);
            Assert.Equal(MirDirection.Down, packet.Direction);
            Assert.True(packet.Param);
            Assert.NotEmpty(packet.GetPacketBytes());
        }

        [Fact]
        public void EveryFieldOfTheDecoViewReachesThePacket()
        {
            var view = new DecoInfoView
            {
                ObjectID = 5u,
                Location = new Point(10, 11),
                Image = 12,
            };

            var packet = ObjectInfoPackets.Deco(view);

            Assert.Equal(5u, packet.ObjectID);
            Assert.Equal(new Point(10, 11), packet.Location);
            Assert.Equal(12, packet.Image);
            Assert.NotEmpty(packet.GetPacketBytes());
        }

        /// <summary>The client draws the stack count from the name, so the object formats it once.</summary>
        [Fact]
        public void AGroundItemCarriesTheStackCountInItsName()
        {
            var drop = GroundItem(new UserItem(new ItemInfo { Name = "Potion", Image = 7 }) { Count = 3 });

            var packet = (S.ObjectItem)drop.GetInfo();

            Assert.Equal("Potion (3)", packet.Name);
            Assert.Equal((ushort)7, packet.Image);
            Assert.Equal(new Point(3, 4), packet.Location);
        }

        [Fact]
        public void AnItemOfOneDoesNotShowACount()
        {
            var drop = GroundItem(new UserItem(new ItemInfo { Name = "Sword", Image = 8 }));

            Assert.Equal("Sword", ((S.ObjectItem)drop.GetInfo()).Name);
        }

        /// <summary>An itemless object is gold, and it is a different packet rather than a field.</summary>
        [Fact]
        public void AGoldPileIsDescribedByItsAmount()
        {
            var pile = (ItemObject)RuntimeHelpers.GetUninitializedObject(typeof(ItemObject));
            pile.Gold = 250u;
            pile.CurrentLocation = new Point(1, 1);

            var packet = (S.ObjectGold)pile.GetInfo();

            Assert.Equal(250u, packet.Gold);
            Assert.Equal(new Point(1, 1), packet.Location);
        }

        /// <summary>
        /// A ground-targeted spell is drawn where it was cast, not where its object happens to be; that
        /// is the object's decision and the reason the record arrives already positioned.
        /// </summary>
        [Fact]
        public void AGroundSpellIsDrawnWhereItWasCast()
        {
            var spell = GroundSpell(Spell.Blizzard);
            spell.CastLocation = new Point(4, 5);
            spell.CurrentLocation = new Point(1, 2);

            Assert.Equal(new Point(4, 5), ((S.ObjectSpell)spell.GetInfo()).Location);
        }

        [Fact]
        public void AHiddenGroundSpellPublishesNothing()
        {
            Assert.Null(GroundSpell(Spell.Blizzard, show: false).GetInfo());
            Assert.Null(GroundSpell(Spell.Healing).GetInfo());
        }

        /// <summary>The trap's one boolean is the only difference in its packet, and it still sits where it is.</summary>
        [Fact]
        public void AnExplosiveTrapIsDrawnWhereItSitsAndCarriesItsParam()
        {
            var trap = GroundSpell(Spell.ExplosiveTrap);
            trap.CurrentLocation = new Point(7, 8);
            trap.DetonatedTrap = true;

            var packet = (S.ObjectSpell)trap.GetInfo();

            Assert.Equal(new Point(7, 8), packet.Location);
            Assert.True(packet.Param);
        }

        /// <summary>
        /// None of these objects runs its constructor here: every field the projection reads is set by
        /// hand, which is what the old packet-building code read too.
        /// </summary>
        private static ItemObject GroundItem(UserItem item)
        {
            var drop = (ItemObject)RuntimeHelpers.GetUninitializedObject(typeof(ItemObject));
            drop.Item = item;
            drop.CurrentLocation = new Point(3, 4);

            return drop;
        }

        private static SpellObject GroundSpell(Spell spell, bool show = true)
        {
            var effect = (SpellObject)RuntimeHelpers.GetUninitializedObject(typeof(SpellObject));
            effect.Spell = spell;
            effect.Show = show;
            effect.Direction = MirDirection.Up;
            effect.CurrentLocation = new Point(1, 2);

            return effect;
        }
    }
}
