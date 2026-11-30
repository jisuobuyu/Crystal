using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirNetwork
{
    /// <summary>
    /// The other half of the packet seam. A view is pushed — the object model says what changed and
    /// <see cref="ViewPresenter"/> sends it. But <c>MapObject.GetInfo()</c> is different: it hands the
    /// caller a value, because one object description goes to a set of onlookers, to a single
    /// connection, or into an object list, and only the caller knows which (docs/adr/0009). So the
    /// object model publishes a record and this names the packet that carries it, without deciding
    /// who receives it.
    ///
    /// <para>See docs/adr/0014-getinfo-stays-a-value.md. Everything here is still the network layer
    /// naming bytes: nothing below <c>Server/MirObjects</c> may say <c>S.ObjectPlayer</c>.</para>
    /// </summary>
    public static class ObjectInfoPackets
    {
        /// <summary>One player, as everybody else draws them.</summary>
        public static S.ObjectPlayer Player(PlayerInfoView view)
        {
            return Fill(new S.ObjectPlayer(), view);
        }

        /// <summary>
        /// One hero, which is a player plus the name of the player who owns it. It carries the same
        /// record because it is drawn from the same appearance; only the owner line is extra.
        /// </summary>
        public static S.ObjectHero Hero(PlayerInfoView view, string ownerName)
        {
            return Fill(new S.ObjectHero { OwnerName = ownerName }, view);
        }

        /// <summary>
        /// The fields both packets carry, written once so a field added to the record cannot reach one
        /// carrier and miss the other.
        /// </summary>
        private static T Fill<T>(T packet, PlayerInfoView view) where T : S.ObjectPlayer
        {
            packet.ObjectID = view.ObjectID;
            packet.Name = view.Name;
            packet.GuildName = view.GuildName ?? string.Empty;
            packet.GuildRankName = view.GuildRankName ?? string.Empty;
            packet.NameColour = view.NameColour;
            packet.Class = view.Class;
            packet.Gender = view.Gender;
            packet.Level = view.Level;
            packet.Location = view.Location;
            packet.Direction = view.Direction;
            packet.Hair = view.Hair;
            packet.Light = view.Light;
            packet.Weapon = view.Weapon;
            packet.WeaponEffect = view.WeaponEffect;
            packet.Armour = view.Armour;
            packet.Poison = view.Poison;
            packet.Dead = view.Dead;
            packet.Hidden = view.Hidden;
            packet.Effect = view.Effect;
            packet.WingEffect = view.WingEffect;
            packet.Extra = view.Summoned;
            packet.MountType = view.MountType;
            packet.RidingMount = view.RidingMount;
            packet.Fishing = view.Fishing;
            packet.TransformType = view.TransformType;
            packet.ElementOrbEffect = view.ElementOrbEffect;
            packet.ElementOrbLvl = view.ElementOrbLvl;
            packet.ElementOrbMax = view.ElementOrbMax;
            packet.LevelEffects = view.LevelEffects;
            packet.Buffs = view.Buffs ?? new System.Collections.Generic.List<BuffType>();

            return packet;
        }
    }
}
