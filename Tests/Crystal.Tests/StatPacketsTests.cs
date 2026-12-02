using Server.MirDatabase;
using Server.MirNetwork;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The body's numbers: the health and mana bars (the body's own copy and an observer's copy are
    /// different packets), the level-up effect, the experience a hero just earned, and the class stat
    /// table a client needs before any figure means anything. `StatPackets` names them (docs/adr/0015).
    /// </summary>
    [Collection("Envir")]
    public class StatPacketsTests
    {
        [Fact]
        public void TheBodysOwnBarsCarryBothFigures()
        {
            var packet = Assert.IsType<S.HealthChanged>(StatPackets.Health(120, 80));

            Assert.Equal(120, packet.HP);
            Assert.Equal(80, packet.MP);
        }

        /// <summary>
        /// The bar every observer draws carries the object, its percentage and the resurrection
        /// countdown — the countdown is why the packet has an expire byte rather than a flag.
        /// </summary>
        [Fact]
        public void AnObserversHealthBarNamesTheBodyAndTheCountdown()
        {
            var packet = Assert.IsType<S.ObjectHealth>(StatPackets.ObjectHealth(7, 55, 9));

            Assert.Equal(7u, packet.ObjectID);
            Assert.Equal((byte)55, packet.Percent);
            Assert.Equal((byte)9, packet.Expire);
        }

        [Fact]
        public void TheHerosBarsAndLevelAreItsOwnPackets()
        {
            var health = Assert.IsType<S.HeroHealthChanged>(StatPackets.HeroHealth(90, 40));
            Assert.Equal(90, health.HP);
            Assert.Equal(40, health.MP);

            var level = Assert.IsType<S.HeroLevelChanged>(StatPackets.HeroLevel(22, 1_000, 5_000));
            Assert.Equal((ushort)22, level.Level);
            Assert.Equal(1_000, level.Experience);
            Assert.Equal(5_000, level.MaxExperience);

            Assert.Equal(60u, Assert.IsType<S.GainHeroExperience>(StatPackets.HeroExperience(60)).Amount);
        }

        [Fact]
        public void TheManaBarAndTheLevelUpEffectNameTheBody()
        {
            var mana = Assert.IsType<S.ObjectMana>(StatPackets.Mana(11, 70));
            Assert.Equal(11u, mana.ObjectID);
            Assert.Equal((byte)70, mana.Percent);

            Assert.Equal(11u, Assert.IsType<S.ObjectLeveled>(StatPackets.Leveled(11)).ObjectID);
        }

        /// <summary>Both stat tables are handed over by reference: the client keeps the table it was given.</summary>
        [Fact]
        public void TheBaseStatTablesTravelByReference()
        {
            var classStats = new BaseStats(MirClass.Warrior);
            var heroStats = new BaseStats(MirClass.Taoist);

            Assert.Same(classStats, Assert.IsType<S.BaseStatsInfo>(StatPackets.BaseStats(classStats)).Stats);
            Assert.Same(heroStats, Assert.IsType<S.HeroBaseStatsInfo>(StatPackets.HeroBaseStats(heroStats)).Stats);
        }
    }
}
