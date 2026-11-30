using System.Drawing;
using System.Runtime.CompilerServices;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// <c>GetInfo()</c> is the one description the object model hands over as a value instead of
    /// pushing, so its seam is a factory rather than a presenter: the object publishes a
    /// <see cref="PlayerInfoView"/> and <see cref="ObjectInfoPackets"/> names the bytes. See
    /// docs/adr/0014-getinfo-stays-a-value.md.
    /// </summary>
    [Collection("Envir")]
    public class ObjectInfoPacketTests
    {
        /// <summary>
        /// Every field of the record, with a value of its own, so that a field mapped to the wrong
        /// packet field — or forgotten — shows up here rather than in a client that draws a blank.
        /// </summary>
        [Fact]
        public void EveryFieldOfTheViewReachesThePacket()
        {
            var view = new PlayerInfoView
            {
                ObjectID = 42u,
                Name = "Nobody",
                GuildName = "Dragons[Sabuk]",
                GuildRankName = "Leader",
                NameColour = Color.Red,
                Class = MirClass.Taoist,
                Gender = MirGender.Female,
                Level = 33,
                Location = new Point(3, 4),
                Direction = MirDirection.UpLeft,
                Hair = 5,
                Light = 6,
                Weapon = 26,
                WeaponEffect = 7,
                Armour = 8,
                Poison = PoisonType.Green,
                Dead = true,
                Hidden = true,
                Effect = SpellEffect.MagicShieldUp,
                WingEffect = 2,
                MountType = 3,
                RidingMount = true,
                Fishing = true,
                TransformType = 4,
                ElementOrbEffect = 9u,
                ElementOrbLvl = 2u,
                ElementOrbMax = 15u,
                LevelEffects = LevelEffects.RedDragon,
                Buffs = new List<BuffType> { BuffType.MagicShield, BuffType.ElementalBarrier },
            };

            var packet = ObjectInfoPackets.Player(view);

            Assert.Equal(42u, packet.ObjectID);
            Assert.Equal("Nobody", packet.Name);
            Assert.Equal("Dragons[Sabuk]", packet.GuildName);
            Assert.Equal("Leader", packet.GuildRankName);
            Assert.Equal(Color.Red, packet.NameColour);
            Assert.Equal(MirClass.Taoist, packet.Class);
            Assert.Equal(MirGender.Female, packet.Gender);
            Assert.Equal(33, packet.Level);
            Assert.Equal(new Point(3, 4), packet.Location);
            Assert.Equal(MirDirection.UpLeft, packet.Direction);
            Assert.Equal(5, packet.Hair);
            Assert.Equal(6, packet.Light);
            Assert.Equal(26, packet.Weapon);
            Assert.Equal(7, packet.WeaponEffect);
            Assert.Equal(8, packet.Armour);
            Assert.Equal(PoisonType.Green, packet.Poison);
            Assert.True(packet.Dead);
            Assert.True(packet.Hidden);
            Assert.Equal(SpellEffect.MagicShieldUp, packet.Effect);
            Assert.Equal(2, packet.WingEffect);
            Assert.Equal(3, packet.MountType);
            Assert.True(packet.RidingMount);
            Assert.True(packet.Fishing);
            Assert.Equal(4, packet.TransformType);
            Assert.Equal(9u, packet.ElementOrbEffect);
            Assert.Equal(2u, packet.ElementOrbLvl);
            Assert.Equal(15u, packet.ElementOrbMax);
            Assert.Equal(LevelEffects.RedDragon, packet.LevelEffects);
            Assert.Equal(new[] { BuffType.MagicShield, BuffType.ElementalBarrier }, packet.Buffs);

            // Never set by the old construction either; kept so that a field's default does not
            // start meaning something.
            Assert.False(packet.Extra);
        }

        /// <summary>
        /// A map may hide who is standing on it, and the rule covers all three lines, not just the
        /// name — that is the part a field-for-field copy would have lost.
        /// </summary>
        [Fact]
        public void AMapThatHidesNamesHidesTheGuildLineToo()
        {
            using (Orbs())
            {
                var player = Headless.Player(1, "Nobody");
                Headless.Facing(player, Headless.Player(2, "Other"));

                player.CurrentMap.Info.NoNames = false;
                var visible = (S.ObjectPlayer)player.GetInfo();

                Assert.Equal("Nobody", visible.Name);
                Assert.Equal("", visible.GuildName);
                Assert.Equal("", visible.GuildRankName);

                player.CurrentMap.Info.NoNames = true;
                var hidden = (S.ObjectPlayer)player.GetInfo();

                Assert.Equal("?????", hidden.Name);
                Assert.Equal("?????", hidden.GuildName);
                Assert.Equal("?????", hidden.GuildRankName);
            }
        }

        /// <summary>The guild line carries the conquest tag, which the client draws after the name.</summary>
        [Fact]
        public void TheGuildLineCarriesTheConquestTheGuildHolds()
        {
            using (Orbs())
            {
                var player = Headless.Player(1, "Nobody");
                Headless.Facing(player, Headless.Player(2, "Other"));

                player.MyGuild = Guild("Dragons");
                player.MyGuildRank = new GuildRank { Name = "Leader" };

                Assert.Equal("Dragons", ((S.ObjectPlayer)player.GetInfo()).GuildName);

                player.MyGuild.Conquest = Conquest("Sabuk");
                var packet = (S.ObjectPlayer)player.GetInfo();

                Assert.Equal("Dragons[Sabuk]", packet.GuildName);
                Assert.Equal("Leader", packet.GuildRankName);
            }
        }

        private static GuildObject Guild(string name)
        {
            var guild = (GuildObject)RuntimeHelpers.GetUninitializedObject(typeof(GuildObject));
            var info = (GuildInfo)RuntimeHelpers.GetUninitializedObject(typeof(GuildInfo));

            info.Name = name;
            guild.Info = info;

            return guild;
        }

        private static ConquestObject Conquest(string name)
        {
            var conquest = (ConquestObject)RuntimeHelpers.GetUninitializedObject(typeof(ConquestObject));
            var guildInfo = (ConquestGuildInfo)RuntimeHelpers.GetUninitializedObject(typeof(ConquestGuildInfo));

            guildInfo.Info = new ConquestInfo { Name = name };
            conquest.GuildInfo = guildInfo;

            return conquest;
        }

        /// <summary>
        /// The packet quotes the last entry of the orb experience table, which is loaded from a config
        /// file — a test server never reads one.
        /// </summary>
        private static IDisposable Orbs()
        {
            const long last = 1000;

            Settings.OrbsExpList.Add(last);

            return new Registration(() => Settings.OrbsExpList.Remove(last));
        }

        private sealed class Registration : IDisposable
        {
            private readonly Action _undo;

            public Registration(Action undo)
            {
                _undo = undo;
            }

            public void Dispose()
            {
                _undo();
            }
        }
    }
}
