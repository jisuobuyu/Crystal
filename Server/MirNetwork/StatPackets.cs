using Server.MirDatabase;
using S = ServerPackets;

namespace Server.MirNetwork
{
    /// <summary>
    /// Names the bytes for a body's numbers: the health and mana bars (the body's own copy and the
    /// observers' copies are different packets), its level, the experience a hero just earned, and the
    /// class stat table a client needs to draw them. The object model decides when and, through
    /// <c>Enqueue</c>/<c>Broadcast</c>, who hears it (docs/adr/0010); this is the only place these
    /// packet types are named (docs/adr/0015). The one that carries a whole hero — grids, magics and
    /// auto-potion settings — is a view instead, because it is a drawing of state (docs/adr/0013).
    /// </summary>
    public static class StatPackets
    {
        /// <summary>The body's own health and mana. There is no object id: the client knows itself.</summary>
        public static Packet Health(int hp, int mp)
        {
            return new S.HealthChanged { HP = hp, MP = mp };
        }

        /// <summary>
        /// The bar every observer draws for this body. <paramref name="expire"/> is the resurrection
        /// countdown, which is why it is a byte on the wire and not a flag.
        /// </summary>
        public static Packet ObjectHealth(uint objectId, byte percent, byte expire)
        {
            return new S.ObjectHealth { ObjectID = objectId, Percent = percent, Expire = expire };
        }

        /// <summary>The hero's own health and mana, drawn in its owner's window.</summary>
        public static Packet HeroHealth(int hp, int mp)
        {
            return new S.HeroHealthChanged { HP = hp, MP = mp };
        }

        /// <summary>The hero's level, and the experience it is drawn against.</summary>
        public static Packet HeroLevel(ushort level, long experience, long maxExperience)
        {
            return new S.HeroLevelChanged { Level = level, Experience = experience, MaxExperience = maxExperience };
        }

        /// <summary>The mana bar an observer draws for this body.</summary>
        public static Packet Mana(uint objectId, byte percent)
        {
            return new S.ObjectMana { ObjectID = objectId, Percent = percent };
        }

        /// <summary>This body went up a level, which observers draw as an effect.</summary>
        public static Packet Leveled(uint objectId)
        {
            return new S.ObjectLeveled { ObjectID = objectId };
        }

        /// <summary>The class's base stat table, which the client needs before any figure makes sense.</summary>
        public static Packet BaseStats(BaseStats stats)
        {
            return new S.BaseStatsInfo { Stats = stats };
        }

        /// <inheritdoc cref="BaseStats"/>
        public static Packet HeroBaseStats(BaseStats stats)
        {
            return new S.HeroBaseStatsInfo { Stats = stats };
        }

        /// <summary>Experience the hero just earned, drawn as a figure over its owner's panel.</summary>
        public static Packet HeroExperience(uint amount)
        {
            return new S.GainHeroExperience { Amount = amount };
        }
    }
}
