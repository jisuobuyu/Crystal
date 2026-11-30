using System.Drawing;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirNetwork
{
    /// <summary>
    /// Names the bytes for the things an object announces about itself and that are drawn from its
    /// own position: steps, runs, turns, shoves, hops, dashes and the two attacks. The object model
    /// decides when and, through <c>Broadcast</c>/<c>Enqueue</c>, who hears it (docs/adr/0010); this
    /// is the only place these packet types are named (docs/adr/0015). Each player-only echo
    /// (<c>User*</c>) has no object id because the client already knows which body it is.
    /// </summary>
    public static class ActionPackets
    {
        /// <summary>One step from <paramref name="mover"/>'s current cell, facing its current direction.</summary>
        public static Packet Walk(MapObject mover)
        {
            return new S.ObjectWalk
            {
                ObjectID = mover.ObjectID,
                Direction = mover.Direction,
                Location = mover.CurrentLocation,
            };
        }

        /// <summary>A run, drawn at the destination when it already differs from the current cell.</summary>
        public static Packet Run(MapObject mover, MirDirection? direction = null, Point? location = null)
        {
            return new S.ObjectRun
            {
                ObjectID = mover.ObjectID,
                Direction = direction ?? mover.Direction,
                Location = location ?? mover.CurrentLocation,
            };
        }

        /// <summary>
        /// A melee swing. The animation is what ADR-0007 named; the remaining fields are for the few
        /// attacker types that swing a spell, swing for several loops, or swing somewhere other than
        /// their own cell.
        /// </summary>
        public static Packet Melee(
            MapObject attacker,
            AttackAnimation animation = AttackAnimation.Attack1,
            Spell spell = Spell.None,
            byte level = 0,
            MirDirection? direction = null,
            Point? location = null)
        {
            return new S.ObjectAttack
            {
                ObjectID = attacker.ObjectID,
                Direction = direction ?? attacker.Direction,
                Location = location ?? attacker.CurrentLocation,
                Animation = animation,
                Spell = spell,
                Level = level,
            };
        }

        /// <summary>A ranged attack. <paramref name="targetId"/> 0 means "animation only".</summary>
        public static Packet Ranged(
            MapObject attacker,
            uint targetId = 0,
            RangeAttackAnimation animation = RangeAttackAnimation.AttackRange1,
            Spell spell = Spell.None,
            byte level = 0,
            Point? target = null)
        {
            return new S.ObjectRangeAttack
            {
                ObjectID = attacker.ObjectID,
                Direction = attacker.Direction,
                Location = attacker.CurrentLocation,
                TargetID = targetId,
                Target = target ?? default,
                Animation = animation,
                Spell = spell,
                Level = level,
            };
        }

        /// <summary>This object turning on the spot.</summary>
        public static Packet Turn(MapObject ob)
        {
            return Turn(ob.ObjectID, ob.Direction, ob.CurrentLocation);
        }

        /// <summary>This object turning, by identity, for a caller that holds the pieces rather than the object.</summary>
        public static Packet Turn(uint objectId, MirDirection direction, Point location)
        {
            return new S.ObjectTurn { ObjectID = objectId, Direction = direction, Location = location };
        }

        /// <summary>This object shoved one cell.</summary>
        public static Packet Pushed(MapObject ob)
        {
            return new S.ObjectPushed { ObjectID = ob.ObjectID, Direction = ob.Direction, Location = ob.CurrentLocation };
        }

        /// <summary>This object hopping to <paramref name="location"/>, <paramref name="distance"/> cells from where it stood.</summary>
        public static Packet BackStep(MapObject ob, Point location, int distance)
        {
            return new S.ObjectBackStep { ObjectID = ob.ObjectID, Direction = ob.Direction, Location = location, Distance = distance };
        }

        /// <summary>The same hop as the player's own client draws it; the client knows which body it is.</summary>
        public static Packet UserBackStep(MirDirection direction, Point location)
        {
            return new S.UserBackStep { Direction = direction, Location = location };
        }

        /// <summary>This object dashing to <paramref name="location"/>.</summary>
        public static Packet Dash(MapObject ob, Point location)
        {
            return new S.ObjectDash { ObjectID = ob.ObjectID, Direction = ob.Direction, Location = location };
        }

        /// <summary>The same dash as the player's own client draws it.</summary>
        public static Packet UserDash(MirDirection direction, Point location)
        {
            return new S.UserDash { Direction = direction, Location = location };
        }

        /// <summary>This object's dash failing: it stays where it was.</summary>
        public static Packet DashFail(MapObject ob)
        {
            return new S.ObjectDashFail { ObjectID = ob.ObjectID, Direction = ob.Direction, Location = ob.CurrentLocation };
        }

        /// <summary>The same failed dash as the player's own client draws it.</summary>
        public static Packet UserDashFail(MirDirection direction, Point location)
        {
            return new S.UserDashFail { Direction = direction, Location = location };
        }

        /// <summary>This object dashing into an attack at <paramref name="location"/>.</summary>
        public static Packet DashAttack(MapObject ob, Point location, int distance)
        {
            return new S.ObjectDashAttack { ObjectID = ob.ObjectID, Direction = ob.Direction, Location = location, Distance = distance };
        }

        /// <summary>The same dash attack as the player's own client draws it.</summary>
        public static Packet UserDashAttack(MirDirection direction, Point location)
        {
            return new S.UserDashAttack { Direction = direction, Location = location };
        }
    }
}
