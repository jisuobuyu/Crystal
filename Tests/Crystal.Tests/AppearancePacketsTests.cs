using System.Drawing;
using Server.MirNetwork;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// How an object is labelled: the colour its name is drawn in (the body's own copy and an
    /// observer's copy are two different packets), the name itself, and the guild line beside it.
    /// <c>AppearancePackets</c> is the only place they are named (docs/adr/0015).
    /// </summary>
    [Collection("Envir")]
    public class AppearancePacketsTests
    {
        [Fact]
        public void TheBodysOwnColourIsAPacketWithoutAnObjectId()
        {
            var packet = Assert.IsType<S.ColourChanged>(AppearancePackets.ColourChanged(Color.Red));

            Assert.Equal(Color.Red, packet.NameColour);
        }

        [Fact]
        public void AnObserversCopyNamesTheBodyAndItsColour()
        {
            var packet = Assert.IsType<S.ObjectColourChanged>(AppearancePackets.ObjectColourChanged(7, Color.MediumOrchid));

            Assert.Equal(7u, packet.ObjectID);
            Assert.Equal(Color.MediumOrchid, packet.NameColour);
        }

        [Fact]
        public void ARenamedBodyIsDrawnWithItsNewName()
        {
            var packet = Assert.IsType<S.ObjectName>(AppearancePackets.ObjectName(9, "Wolf"));

            Assert.Equal(9u, packet.ObjectID);
            Assert.Equal("Wolf", packet.Name);
        }

        [Fact]
        public void TheGuildLineBesideTheNameChanges()
        {
            var packet = Assert.IsType<S.ObjectGuildNameChanged>(AppearancePackets.ObjectGuildNameChanged(11, "Warriors"));

            Assert.Equal(11u, packet.ObjectID);
            Assert.Equal("Warriors", packet.GuildName);
        }

        /// <summary>
        /// Both names are written length-prefixed, and a null would travel as the null-string encoding
        /// instead of the empty one; the presenter keeps the packet's own default instead of passing
        /// null through, the same way the guild gold view does.
        /// </summary>
        [Fact]
        public void AMissingNameIsSentAsAnEmptyOne()
        {
            Assert.Equal(string.Empty, Assert.IsType<S.ObjectName>(AppearancePackets.ObjectName(1, null)).Name);
            Assert.Equal(string.Empty, Assert.IsType<S.ObjectGuildNameChanged>(AppearancePackets.ObjectGuildNameChanged(1, null)).GuildName);
        }

        /// <summary>The level effect is drawn around a body, so it names one.</summary>
        [Fact]
        public void TheLevelEffectNamesTheBody()
        {
            var packet = Assert.IsType<S.ObjectLevelEffects>(AppearancePackets.ObjectLevelEffects(8, LevelEffects.Mist));

            Assert.Equal(8u, packet.ObjectID);
            Assert.Equal(LevelEffects.Mist, packet.LevelEffects);
        }


        /// <summary>The mount and the worn-gear update are the two figures an observer redraws a body with.</summary>
        [Fact]
        public void TheMountUpdateNamesTheBodyAndTheMount()
        {
            var packet = Assert.IsType<S.MountUpdate>(AppearancePackets.MountUpdate(3, 5, true));

            Assert.Equal(3u, packet.ObjectID);
            Assert.Equal((short)5, packet.MountType);
            Assert.True(packet.RidingMount);
        }

        [Fact]
        public void TheWornGearUpdateNamesTheBodyAndWhatItWears()
        {
            var packet = Assert.IsType<S.PlayerUpdate>(AppearancePackets.PlayerUpdate(3, 10, 2, 4, 7, 1));

            Assert.Equal(3u, packet.ObjectID);
            Assert.Equal((short)10, packet.Weapon);
            Assert.Equal((short)2, packet.WeaponEffect);
            Assert.Equal((short)4, packet.Armour);
            Assert.Equal((byte)7, packet.Light);
            Assert.Equal((byte)1, packet.WingEffect);
        }

    }
}
