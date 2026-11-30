using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using Server.MirObjects.Monsters;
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
                Summoned = true,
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

            // The wire calls this Extra; only a summoned minion sets it.
            Assert.True(packet.Extra);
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

        /// <summary>
        /// A hero is drawn from the same record as a player; only the owner line is extra. The two
        /// carriers share one field mapping, so this asserts the hero gets the whole record and that a
        /// guild line it never sets still reaches the wire as an empty string rather than a null.
        /// </summary>
        [Fact]
        public void AHeroCarriesThePlayersRecordAndItsOwnersName()
        {
            var view = new PlayerInfoView
            {
                ObjectID = 7u,
                Name = "Sidekick",
                Class = MirClass.Warrior,
                Gender = MirGender.Male,
                Level = 21,
                Location = new Point(1, 2),
                Direction = MirDirection.Right,
                Hair = 2,
                Weapon = 5,
                Armour = 6,
                WingEffect = 1,
                TransformType = -1,
            };

            var packet = ObjectInfoPackets.Hero(view, "Owner");

            Assert.Equal(7u, packet.ObjectID);
            Assert.Equal("Sidekick", packet.Name);
            Assert.Equal(MirClass.Warrior, packet.Class);
            Assert.Equal(21, packet.Level);
            Assert.Equal(new Point(1, 2), packet.Location);
            Assert.Equal(MirDirection.Right, packet.Direction);
            Assert.Equal(2, packet.Hair);
            Assert.Equal(5, packet.Weapon);
            Assert.Equal(6, packet.Armour);
            Assert.Equal(1, packet.WingEffect);
            Assert.Equal(-1, packet.TransformType);
            Assert.Equal("Owner", packet.OwnerName);

            // A null guild line would throw when the packet is written.
            Assert.Equal("", packet.GuildName);
            Assert.Equal("", packet.GuildRankName);
            Assert.NotEmpty(packet.GetPacketBytes());
        }

        /// <summary>
        /// The Sep warriors are monsters the client draws with the player packet: their class and kit
        /// are fixed, and the summon flag reaches the wire. That last field is the one a real player
        /// never sets.
        /// </summary>
        [Fact]
        public void ASummonedHumanoidPublishesItsOwnAppearance()
        {
            var warrior = BuildMonster<SepWarrior>(new MonsterInfo { Name = "SepWarrior" });
            warrior.Summoned = true;
            warrior.CurrentLocation = new Point(5, 6);
            warrior.Direction = MirDirection.Left;

            var packet = (S.ObjectPlayer)warrior.GetInfo();

            Assert.Equal("SepWarrior", packet.Name);
            Assert.Equal(MirClass.Warrior, packet.Class);
            Assert.Equal(29, packet.Weapon);
            Assert.Equal(6, packet.Armour);
            Assert.Equal(new Point(5, 6), packet.Location);
            Assert.Equal(MirDirection.Left, packet.Direction);
            Assert.Equal(-1, packet.TransformType);
            Assert.True(packet.Extra);
            Assert.InRange(packet.Hair, 0, 4);
            Assert.Contains(packet.Gender, new[] { MirGender.Male, MirGender.Female });
        }

        /// <summary>
        /// A charmed humanoid is drawn as the player who owns it — name, class, gender, hair, light and
        /// all three look shapes. That rule used to be copied into twelve files.
        /// </summary>
        [Fact]
        public void ACharmedHumanoidBorrowsItsOwnersLooks()
        {
            var master = Headless.Player(1, "Owner");
            master.Info.Class = MirClass.Taoist;
            master.Info.Gender = MirGender.Female;
            master.Info.Hair = 7;
            master.Light = 3;
            master.Looks_Weapon = 12;
            master.Looks_Armour = 13;
            master.Looks_Wings = 4;

            var wizard = BuildMonster<HumanWizard>(new MonsterInfo { Name = "HumanWizard" });
            wizard.Summoned = true;
            wizard.Master = master;

            var packet = (S.ObjectPlayer)wizard.GetInfo();

            Assert.Equal("Owner", packet.Name);
            Assert.Equal(MirClass.Taoist, packet.Class);
            Assert.Equal(MirGender.Female, packet.Gender);
            Assert.Equal(7, packet.Hair);
            Assert.Equal(3, packet.Light);
            Assert.Equal(12, packet.Weapon);
            Assert.Equal(13, packet.Armour);
            Assert.Equal(4, packet.WingEffect);
            Assert.True(packet.Extra);
        }

        /// <summary>
        /// The monster record's carrier, field for field. The subclasses that change one flag copy the
        /// record, so a field missed here is a field missed for every monster.
        /// </summary>
        [Fact]
        public void EveryFieldOfTheMonsterViewReachesThePacket()
        {
            var view = new MonsterInfoView
            {
                ObjectID = 42u,
                Name = "Hen",
                NameColour = Color.Green,
                Location = new Point(9, 10),
                Image = (Monster)77,
                Direction = MirDirection.DownLeft,
                Effect = 2,
                AI = 3,
                Light = 4,
                Dead = true,
                Skeleton = true,
                Poison = PoisonType.Red,
                Hidden = true,
                ShockTime = 1234,
                BindingShotCenter = true,
                Extra = true,
                ExtraByte = 5,
                MasterObjectId = 6u,
                Rarity = MonsterType.Elite,
                Buffs = new List<BuffType> { BuffType.MagicShield },
            };

            var packet = ObjectInfoPackets.Monster(view);

            Assert.Equal(42u, packet.ObjectID);
            Assert.Equal("Hen", packet.Name);
            Assert.Equal(Color.Green, packet.NameColour);
            Assert.Equal(new Point(9, 10), packet.Location);
            Assert.Equal((Monster)77, packet.Image);
            Assert.Equal(MirDirection.DownLeft, packet.Direction);
            Assert.Equal(2, packet.Effect);
            Assert.Equal(3, packet.AI);
            Assert.Equal(4, packet.Light);
            Assert.True(packet.Dead);
            Assert.True(packet.Skeleton);
            Assert.Equal(PoisonType.Red, packet.Poison);
            Assert.True(packet.Hidden);
            Assert.Equal(1234, packet.ShockTime);
            Assert.True(packet.BindingShotCenter);
            Assert.True(packet.Extra);
            Assert.Equal(5, packet.ExtraByte);
            Assert.Equal(6u, packet.MasterObjectId);
            Assert.Equal(MonsterType.Elite, packet.Rarity);
            Assert.Equal(new[] { BuffType.MagicShield }, packet.Buffs);
            Assert.NotEmpty(packet.GetPacketBytes());
        }

        /// <summary>
        /// A snake charmed from a monster keeps its own image but is drawn as summoned. That copy of the
        /// base record used to be a cast back out of <c>base.GetInfo()</c>.
        /// </summary>
        [Fact]
        public void ACharmedSnakeKeepsItsImageAndIsDrawnAsSummoned()
        {
            var snake = BuildMonster<CharmedSnake>(new MonsterInfo { Name = "Snake" });
            snake.Summoned = true;

            var packet = (S.ObjectMonster)snake.GetInfo();

            Assert.Equal(Monster.CharmedSnake, packet.Image);
            Assert.True(packet.Extra);
            Assert.Equal("Snake", packet.Name);
        }

        /// <summary>
        /// The guard the visibility overrides keep: a buried zombie is not described at all, because the
        /// base packet would put it on screen.
        /// </summary>
        [Fact]
        public void ABuriedMonsterPublishesNothing()
        {
            var zombie = BuildMonster<DigOutZombie>(new MonsterInfo { Name = "Zombie" });

            zombie.Visible = false;
            Assert.Null(zombie.GetInfo());

            zombie.Visible = true;
            Assert.NotNull(zombie.GetInfo());
        }

        /// <summary>
        /// A monster is built through its real constructor, which is <c>protected internal</c> — the
        /// test assembly is not a friend. Skipping the constructor is not an option: the appearance
        /// rules read the world context it injects.
        /// </summary>
        private static T BuildMonster<T>(MonsterInfo info) where T : MonsterObject
        {
            return (T)Activator.CreateInstance(typeof(T),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { info }, null);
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
