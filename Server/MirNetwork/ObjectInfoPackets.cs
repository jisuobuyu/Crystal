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
            return new S.ObjectPlayer
            {
                ObjectID = view.ObjectID,
                Name = view.Name,
                GuildName = view.GuildName,
                GuildRankName = view.GuildRankName,
                NameColour = view.NameColour,
                Class = view.Class,
                Gender = view.Gender,
                Level = view.Level,
                Location = view.Location,
                Direction = view.Direction,
                Hair = view.Hair,
                Light = view.Light,
                Weapon = view.Weapon,
                WeaponEffect = view.WeaponEffect,
                Armour = view.Armour,
                Poison = view.Poison,
                Dead = view.Dead,
                Hidden = view.Hidden,
                Effect = view.Effect,
                WingEffect = view.WingEffect,
                MountType = view.MountType,
                RidingMount = view.RidingMount,
                Fishing = view.Fishing,
                TransformType = view.TransformType,
                ElementOrbEffect = view.ElementOrbEffect,
                ElementOrbLvl = view.ElementOrbLvl,
                ElementOrbMax = view.ElementOrbMax,
                LevelEffects = view.LevelEffects,
                Buffs = view.Buffs ?? new System.Collections.Generic.List<BuffType>(),
            };
        }
    }
}
