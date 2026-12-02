using System.Drawing;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirNetwork
{
    /// <summary>
    /// Names the packets an object uses to say where it is and whether it is there at all: its own
    /// location, its removal, being shown or hidden, dying and reviving, and the two teleport
    /// effects. The object model
    /// keeps every recipient decision — its own client, one connection, or the map broadcast with or
    /// without an excluded player — and calls these to name the bytes. See
    /// docs/adr/0015-announcements-are-named-by-the-network-layer.md.
    /// </summary>
    public static class PresencePackets
    {
        /// <summary>Where this object is and which way it faces, for its own client.</summary>
        public static Packet Location(MirDirection direction, Point location)
        {
            return new S.UserLocation { Direction = direction, Location = location };
        }

        /// <summary>This object leaving its cell.</summary>
        public static Packet Remove(uint objectId)
        {
            return new S.ObjectRemove { ObjectID = objectId };
        }

        /// <summary>This object becoming visible again in its cell.</summary>
        public static Packet Show(uint objectId)
        {
            return new S.ObjectShow { ObjectID = objectId };
        }

        /// <summary>This object hiding in its cell without leaving it.</summary>
        public static Packet Hide(uint objectId)
        {
            return new S.ObjectHide { ObjectID = objectId };
        }

        /// <summary>This object leaving its cell through a teleport, with the effect the client plays.</summary>
        public static Packet TeleportOut(uint objectId, byte type)
        {
            return new S.ObjectTeleportOut { ObjectID = objectId, Type = type };
        }

        /// <summary>This object arriving in its cell through a teleport.</summary>
        public static Packet TeleportIn(uint objectId, byte type)
        {
            return new S.ObjectTeleportIn { ObjectID = objectId, Type = type };
        }
        /// <summary>This object dying where it stands. <paramref name="type"/> marks a pet or hero body.</summary>
        public static Packet Died(MapObject ob, byte type = 0)
        {
            return new S.ObjectDied { ObjectID = ob.ObjectID, Direction = ob.Direction, Location = ob.CurrentLocation, Type = type };
        }

        /// <summary>This object reviving, with the effect the client should play.</summary>
        public static Packet Revived(MapObject ob, bool effect)
        {
            return new S.ObjectRevived { ObjectID = ob.ObjectID, Effect = effect };
        }

        /// <summary>Whether an observer draws this body at all.</summary>
        public static Packet Hidden(uint objectId, bool hidden)
        {
            return new S.ObjectHidden { ObjectID = objectId, Hidden = hidden };
        }
    }
}
