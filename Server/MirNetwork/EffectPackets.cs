using System.Drawing;
using S = ServerPackets;

namespace Server.MirNetwork
{
    /// <summary>
    /// Names the bytes for an effect drawn somewhere in the world: on one body, over a cell of the map,
    /// a floating damage figure, or a projectile crossing between two objects. The object model decides
    /// where and, through <c>Broadcast</c>/<c>Enqueue</c>, who hears it (docs/adr/0010); this is the only
    /// place these packet types are named (docs/adr/0015). They are drawings rather than outcomes, so
    /// nothing here is returned from an operation.
    /// </summary>
    public static class EffectPackets
    {
        /// <summary>
        /// A spell effect anchored on one body. Kept as a value because ADR-0009 made it one: the
        /// caller chooses the recipient, and this only names the fields.
        /// </summary>
        public static Packet ObjectEffect(uint objectId, SpellEffect effect, uint effectType = 0, uint time = 0, uint delayTime = 0)
        {
            return new S.ObjectEffect
            {
                ObjectID = objectId,
                Effect = effect,
                EffectType = effectType,
                Time = time,
                DelayTime = delayTime
            };
        }

        /// <summary>An effect over a cell of the map, drawn for everyone standing there.</summary>
        public static Packet MapEffect(Point location, SpellEffect effect, byte value)
        {
            return new S.MapEffect { Location = location, Effect = effect, Value = value };
        }

        /// <summary>A damage figure over a body, and which kind of damage it is.</summary>
        public static Packet DamageIndicator(uint objectId, DamageType type, int damage = 0)
        {
            return new S.DamageIndicator { ObjectID = objectId, Damage = damage, Type = type };
        }

        /// <summary>A projectile crossing between two objects.</summary>
        public static Packet ObjectProjectile(Spell spell, uint sourceId, uint destinationId)
        {
            return new S.ObjectProjectile { Spell = spell, Source = sourceId, Destination = destinationId };
        }
    }
}
