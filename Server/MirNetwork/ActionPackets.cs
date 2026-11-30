using System.Drawing;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirNetwork
{
    /// <summary>
    /// Names the bytes for the four things an object announces about itself and that are drawn from
    /// its own position: a step, a run, a melee swing and a ranged attack. The object model decides
    /// when and, through <c>Broadcast</c>, who hears it (docs/adr/0010); this is the only place the
    /// four packet types are named (docs/adr/0015).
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
    }
}
