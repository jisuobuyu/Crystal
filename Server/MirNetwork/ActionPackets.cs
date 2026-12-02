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
        /// <summary>This object being hit, as everyone in range draws it. A zero attacker means a trap.</summary>
        public static Packet Struck(MapObject ob, uint attackerId)
        {
            return new S.ObjectStruck { ObjectID = ob.ObjectID, AttackerID = attackerId, Direction = ob.Direction, Location = ob.CurrentLocation };
        }

        /// <summary>This object being hit, as its own client is told. A zero attacker means a trap.</summary>
        public static Packet Struck(uint attackerId)
        {
            return new S.Struck { AttackerID = attackerId };
        }

        /// <summary>
        /// A spell this object is casting. <paramref name="targetId"/>/<paramref name="target"/> 0/null
        /// means the spell has no aimed target; <paramref name="cast"/> distinguishes a wind-up from an
        /// instant effect; <paramref name="selfBroadcast"/> is the caster's own copy; and
        /// <paramref name="secondaryTargetIds"/> is for the spells that hit a list as well.
        /// </summary>
        public static Packet Magic(
            MapObject caster,
            Spell spell,
            uint targetId = 0,
            Point? target = null,
            bool cast = false,
            byte level = 0,
            bool selfBroadcast = false,
            List<uint> secondaryTargetIds = null)
        {
            return new S.ObjectMagic
            {
                ObjectID = caster.ObjectID,
                Direction = caster.Direction,
                Location = caster.CurrentLocation,
                Spell = spell,
                TargetID = targetId,
                Target = target ?? default,
                Cast = cast,
                Level = level,
                SelfBroadcast = selfBroadcast,
                SecondaryTargetIDs = secondaryTargetIds ?? new List<uint>(),
            };
        }

        /// <summary>The caster's own client being told a spell started.</summary>
        public static Packet MagicCast(Spell spell)
        {
            return new S.MagicCast { Spell = spell };
        }
        /// <summary>The caster's own client being told about a spell, with the target it should draw.</summary>
        public static Packet MagicSelf(
            Spell spell,
            uint targetId = 0,
            Point? target = null,
            bool cast = false,
            byte level = 0,
            List<uint> secondaryTargetIds = null)
        {
            return new S.Magic
            {
                Spell = spell,
                TargetID = targetId,
                Target = target ?? default,
                Cast = cast,
                Level = level,
                SecondaryTargetIDs = secondaryTargetIds ?? new List<uint>(),
            };
        }

        /// <summary>The pushed player's own client, which has no object id to go on.</summary>
        public static Packet PushedSelf(Point location, MirDirection direction)
        {
            return new S.Pushed { Location = location, Direction = direction };
        }

        /// <summary>The attacker's own client being told a ranged attack went out.</summary>
        public static Packet RangedSelf(uint targetId, Point target, Spell spell)
        {
            return new S.RangeAttack { TargetID = targetId, Target = target, Spell = spell };
        }

        /// <summary>A body sitting down, or standing back up.</summary>
        public static Packet SitDown(uint objectId, Point location, MirDirection direction, bool sitting)
        {
            return new S.ObjectSitDown { ObjectID = objectId, Location = location, Direction = direction, Sitting = sitting };
        }

        /// <summary>The target of a reincarnation is asked to accept it.</summary>
        public static Packet ReincarnationRequested()
        {
            return new S.RequestReincarnation();
        }

        /// <summary>The reincarnation spell ended without the target accepting.</summary>
        public static Packet ReincarnationCancelled()
        {
            return new S.CancelReincarnation();
        }

        /// <summary>A summoned creature picked something up, drawn on its body.</summary>
        public static Packet CreaturePickup(uint objectId)
        {
            return new S.IntelligentCreaturePickup { ObjectID = objectId };
        }
    }
}
