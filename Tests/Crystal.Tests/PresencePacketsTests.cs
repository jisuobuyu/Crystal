using System.Drawing;
using Server.MirNetwork;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// docs/adr/0015: where an object is and whether it is there are named by presence packets, not by
    /// the object model. The recipient is still the caller's choice — its own client, one connection,
    /// or the map broadcast — which is why these return packets instead of sending.
    /// </summary>
    public class PresencePacketsTests
    {
        [Fact]
        public void Location_CarriesDirectionAndCell()
        {
            var packet = Assert.IsType<ServerPackets.UserLocation>(PresencePackets.Location(MirDirection.UpRight, new Point(4, 5)));

            Assert.Equal(MirDirection.UpRight, packet.Direction);
            Assert.Equal(new Point(4, 5), packet.Location);
        }

        [Fact]
        public void RemoveShowAndHide_CarryTheObjectId()
        {
            Assert.Equal(9u, Assert.IsType<ServerPackets.ObjectRemove>(PresencePackets.Remove(9)).ObjectID);
            Assert.Equal(9u, Assert.IsType<ServerPackets.ObjectShow>(PresencePackets.Show(9)).ObjectID);
            Assert.Equal(9u, Assert.IsType<ServerPackets.ObjectHide>(PresencePackets.Hide(9)).ObjectID);
        }

        [Fact]
        public void Teleports_CarryTheObjectIdAndTheEffect()
        {
            var gone = Assert.IsType<ServerPackets.ObjectTeleportOut>(PresencePackets.TeleportOut(3, 7));
            Assert.Equal(3u, gone.ObjectID);
            Assert.Equal(7, gone.Type);

            var arrived = Assert.IsType<ServerPackets.ObjectTeleportIn>(PresencePackets.TeleportIn(3, 7));
            Assert.Equal(3u, arrived.ObjectID);
            Assert.Equal(7, arrived.Type);
        }

        [Fact]
        public void Died_CarriesTheBodyAndThePetMarker()
        {
            var body = new TestMapObject(new FakeWorldContext());
            body.Direction = MirDirection.Left;
            body.CurrentLocation = new Point(9, 1);

            var plain = Assert.IsType<ServerPackets.ObjectDied>(PresencePackets.Died(body));
            Assert.Equal(body.ObjectID, plain.ObjectID);
            Assert.Equal(new Point(9, 1), plain.Location);
            Assert.Equal(MirDirection.Left, plain.Direction);
            Assert.Equal(0, plain.Type);

            Assert.Equal(2, Assert.IsType<ServerPackets.ObjectDied>(PresencePackets.Died(body, 2)).Type);
        }

        [Fact]
        public void Revived_CarriesTheEffect()
        {
            var body = new TestMapObject(new FakeWorldContext());

            Assert.True(Assert.IsType<ServerPackets.ObjectRevived>(PresencePackets.Revived(body, true)).Effect);
            Assert.False(Assert.IsType<ServerPackets.ObjectRevived>(PresencePackets.Revived(body, false)).Effect);
        }

        /// <summary>Hiding is a flag on the observer's copy: the object stays in the world, it is just not drawn.</summary>
        [Fact]
        public void HidingIsAFlagOnTheObserversCopy()
        {
            var hidden = Assert.IsType<S.ObjectHidden>(PresencePackets.Hidden(6, true));
            Assert.Equal(6u, hidden.ObjectID);
            Assert.True(hidden.Hidden);

            Assert.False(Assert.IsType<S.ObjectHidden>(PresencePackets.Hidden(6, false)).Hidden);
        }

    }
}
