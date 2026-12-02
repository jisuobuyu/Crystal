using System.Drawing;
using S = ServerPackets;

namespace Server.MirNetwork
{
    /// <summary>
    /// Names the bytes for a change in how an object is labelled: the colour its name is drawn in —
    /// the body's own copy and an observer's copy are two different packets — the name itself, and the
    /// guild line beside it. The object model decides when and, through <c>Enqueue</c>/<c>Broadcast</c>,
    /// who hears it (docs/adr/0010); this is the only place these packet types are named (docs/adr/0015).
    /// </summary>
    public static class AppearancePackets
    {
        /// <summary>
        /// The body's own client: the colour its name is drawn in. It has no object id because the
        /// client already knows which body it is.
        /// </summary>
        public static Packet ColourChanged(Color nameColour)
        {
            return new S.ColourChanged { NameColour = nameColour };
        }

        /// <summary>
        /// An observer's copy of the same figure. It carries the object because the observer is not the
        /// body, and the colour itself can differ per observer — a war enemy is drawn differently.
        /// </summary>
        public static Packet ObjectColourChanged(uint objectId, Color nameColour)
        {
            return new S.ObjectColourChanged { ObjectID = objectId, NameColour = nameColour };
        }

        /// <summary>The name drawn over the body changed — a pet tamed or released, a mob renamed.</summary>
        public static Packet ObjectName(uint objectId, string name)
        {
            return new S.ObjectName { ObjectID = objectId, Name = name ?? string.Empty };
        }

        /// <summary>The guild line beside that name changed.</summary>
        public static Packet ObjectGuildNameChanged(uint objectId, string guildName)
        {
            return new S.ObjectGuildNameChanged { ObjectID = objectId, GuildName = guildName ?? string.Empty };
        }

        /// <summary>The level effect drawn around a body — wings, an aura, a rebirth mark.</summary>
        public static Packet ObjectLevelEffects(uint objectId, LevelEffects levelEffects)
        {
            return new S.ObjectLevelEffects { ObjectID = objectId, LevelEffects = levelEffects };
        }

        /// <summary>The mount a body is riding, or that it dismounted.</summary>
        public static Packet MountUpdate(uint objectId, short mountType, bool ridingMount)
        {
            return new S.MountUpdate { ObjectID = objectId, MountType = mountType, RidingMount = ridingMount };
        }

        /// <summary>What a body is drawn wearing: weapon, armour, light and wing effect.</summary>
        public static Packet PlayerUpdate(uint objectId, short weapon, short weaponEffect, short armour, byte light, byte wingEffect)
        {
            return new S.PlayerUpdate
            {
                ObjectID = objectId,
                Weapon = weapon,
                WeaponEffect = weaponEffect,
                Armour = armour,
                Light = light,
                WingEffect = wingEffect
            };
        }
    }
}
