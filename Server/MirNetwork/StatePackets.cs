using Server.MirDatabase;
using S = ServerPackets;

namespace Server.MirNetwork
{
    /// <summary>
    /// Names the bytes for a change in a body's own state: the buffs on it, its concentration, its
    /// elemental orbs, a transform, the binding-shot marker, a magic's cooldown, and a delayed
    /// explosion that was defused. The object model decides when and, through <c>Enqueue</c> and
    /// <c>Broadcast</c>, who hears it (docs/adr/0010); this is the only place these packet types are
    /// named (docs/adr/0015). Several of them travel twice from one site — the body's own copy and a
    /// range broadcast — which is why they are built as a value the caller sends twice rather than
    /// sent from here. See docs/adr/0016-a-bag-has-one-client.md for the body's own copy.
    /// </summary>
    public static class StatePackets
    {
        /// <summary>A buff appearing on the body, as the client draws it.</summary>
        public static Packet AddBuff(Buff buff)
        {
            return new S.AddBuff { Buff = buff.ToClientBuff() };
        }

        /// <summary>A buff leaving it.</summary>
        public static Packet RemoveBuff(BuffType type, uint objectId)
        {
            return new S.RemoveBuff { Type = type, ObjectID = objectId };
        }

        /// <summary>A buff pausing (the client greys it) or resuming.</summary>
        public static Packet PauseBuff(BuffType type, uint objectId, bool paused)
        {
            return new S.PauseBuff { Type = type, ObjectID = objectId, Paused = paused };
        }

        /// <summary>Channeling starting, ending, or being broken by a hit.</summary>
        public static Packet Concentration(uint objectId, bool enabled, bool interrupted)
        {
            return new S.SetConcentration { ObjectID = objectId, Enabled = enabled, Interrupted = interrupted };
        }

        /// <summary>
        /// The elemental orbs a taoist carries. <paramref name="casted"/> is only set on the copy the
        /// people around see: the caster's own client already knows it cast the spell.
        /// </summary>
        public static Packet Elemental(uint objectId, bool enabled, bool casted, uint value, uint elementType, uint expLast)
        {
            return new S.SetElemental
            {
                ObjectID = objectId,
                Enabled = enabled,
                Casted = casted,
                Value = value,
                ElementType = elementType,
                ExpLast = expLast,
            };
        }

        /// <summary>The body wearing a different form, by the client's own transform number.</summary>
        public static Packet Transformation(uint objectId, short transformType)
        {
            return new S.TransformUpdate { ObjectID = objectId, TransformType = transformType };
        }

        /// <summary>The centre of a binding shot, and how long it holds.</summary>
        public static Packet BindingShot(uint objectId, bool enabled, long value)
        {
            return new S.SetBindingShot { ObjectID = objectId, Enabled = enabled, Value = value };
        }

        /// <summary>A delayed explosion that was defused instead of firing.</summary>
        public static Packet DelayedExplosionRemoved(uint objectId)
        {
            return new S.RemoveDelayedExplosion { ObjectID = objectId };
        }

        /// <summary>The wait before this body's spell can be cast again.</summary>
        public static Packet MagicDelay(uint objectId, Spell spell, long delay)
        {
            return new S.MagicDelay { ObjectID = objectId, Spell = spell, Delay = delay };
        }

        /// <summary>This body's own client being told which poisons are on it.</summary>
        public static Packet Poisoned(PoisonType poison)
        {
            return new S.Poisoned { Poison = poison };
        }

        /// <summary>The observer's copy of the same figure.</summary>
        public static Packet ObjectPoisoned(uint objectId, PoisonType poison)
        {
            return new S.ObjectPoisoned { ObjectID = objectId, Poison = poison };
        }

        /// <summary>Whether the player is sealed inside trap rock, which the client draws around them.</summary>
        public static Packet InTrapRock(bool trapped)
        {
            return new S.InTrapRock { Trapped = trapped };
        }
    }
}
